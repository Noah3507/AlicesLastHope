using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace AlicesLastHope.PlayerCamera
{
    /// <summary>
    /// Cinemachine Orbital Follow의 수평·수직 축을 마우스 입력으로 직접 조작한다.
    /// 자동 recentering은 끄고, 캐릭터가 회전해도 카메라가 따라 돌지 않도록 WorldSpace 바인딩을 쓴다.
    /// 충돌은 같은 오브젝트의 CinemachineDeoccluder가 처리한다.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    [RequireComponent(typeof(CinemachineCamera))]
    public sealed class PlayerCameraController : MonoBehaviour
    {
        [SerializeField] PlayerCameraTuning tuning;
        [Tooltip("비우면 씬에서 PlayerController를 찾는다.")]
        [SerializeField] PlayerController target;
        [Tooltip("비우면 target의 자식 CameraPivot을 쓴다.")]
        [SerializeField] Transform pivot;
        [Tooltip("마우스 감도 배율. 튜닝 에셋의 기본 감도(mouseSensitivity)에 곱한다. 향후 설정 메뉴와 연결할 값이다(임시 비교 1.5배, Q-021).")]
        [Min(0.01f)] [SerializeField] float sensitivityScale = 1f;

        CinemachineCamera cinemachineCamera;
        CinemachineOrbitalFollow orbital;
        CinemachineDeoccluder deoccluder;
        PlayerInputReader input;
        PlayerLockOn lockOn;

        // 락온 카메라 상태(DD-024)
        LockOnTarget lockTarget;
        int lockSerial;
        bool lockTransition;
        float lockTransitionElapsed, lockTransitionDuration;
        float lockStartYaw, lockStartPitch;
        float lockYawVelocity, lockPitchVelocity, radiusVelocity;
        float lastLockYaw, lockDesiredYaw, lockDesiredPitch = float.NaN;
        float lockYawRate, lockPrevDesiredYaw;
        /// <summary>한 프레임 목표 yaw 변화가 이보다 크면 연속 이동이 아닌 불연속(순간 이동, 머리 위 통과)으로 보고 선행 보정 속도에 넣지 않는다.</summary>
        const float YawRateDiscontinuity = 20f;
        /// <summary>선행 보정 속도 상한 deg/s.</summary>
        const float MaxLeadYawRate = 540f;
        bool lockFramingFeasible = true;
        bool lockTargetInView = true;
        // 구도 계산용 시야 확인(카메라 → 대상 기준점). 할당을 피하려고 대리자와 버퍼를 재사용한다.
        LockOnMath.FramingLineOfSight framingLineOfSight;
        RaycastHit[] framingHits = new RaycastHit[16];
        const int MaxFramingHits = 1024;
        Vector3 framingTargetPoint;
        CharacterController playerBody;

        bool recentering;
        float recenterElapsed;
        float recenterStartYaw, recenterDeltaYaw, recenterStartPitch, recenterEndPitch;

        public PlayerCameraTuning Tuning => tuning;
        public PlayerController Target => target;
        public Transform Pivot => pivot;
        public float Yaw => orbital != null ? orbital.HorizontalAxis.Value : 0f;
        public float Pitch => orbital != null ? orbital.VerticalAxis.Value : 0f;
        public bool IsRecentering => recentering;
        public PlayerLockOn LockOn => lockOn;
        /// <summary>락온 카메라가 대상을 따라가는 중.</summary>
        public bool IsLockTracking => lockTarget != null;
        /// <summary>락온 진입·전환 보간 중.</summary>
        public bool IsLockTransitioning => lockTarget != null && lockTransition;
        /// <summary>락온 목표 yaw·상하 각도 deg(디버그용).</summary>
        public float LockDesiredYaw => lockDesiredYaw;
        public float LockDesiredPitch => lockDesiredPitch;
        /// <summary>선행 보정에 쓰는 목표 yaw 변화 속도 deg/s(디버그용).</summary>
        public float LockYawRate => lockYawRate;
        /// <summary>마지막 상하 각도 계산에서 대상 세로 범위를 안전 영역에 담을 수 있었는지.</summary>
        public bool LockFramingFeasible => lockFramingFeasible;
        /// <summary>마지막 구도 계산에서 고른 상하 각도의 카메라 위치에서 대상 기준점이 보였는지. 앨리스가 대상을 보지 못하면 확인하지 않고 false.</summary>
        public bool LockTargetInView => lockTargetInView;
        /// <summary>현재 궤도 반경 m.</summary>
        public float Radius => orbital != null ? orbital.Radius : 0f;
        /// <summary>목표 궤도 반경 m(락온 대상 프로필 또는 기본 거리).</summary>
        public float DesiredRadius
        {
            get
            {
                if (tuning == null) return 0f;
                var profile = lockTarget != null && lockOn != null ? lockOn.CurrentProfile : null;
                return profile != null && profile.cameraRadius > 0f ? profile.cameraRadius : DistanceOverride > 0f ? DistanceOverride : tuning.distance;
            }
        }
        /// <summary>개발 비교용 기본 거리 m. 0이면 조정 데이터 값을 쓴다(에셋은 바꾸지 않는다).</summary>
        public float DistanceOverride { get; set; }
        /// <summary>마우스 감도 배율(설정 메뉴 연결 지점). 수평·수직에 같은 배율을 적용한다.</summary>
        public float SensitivityScale { get => sensitivityScale; set => sensitivityScale = Mathf.Max(0.01f, value); }
        /// <summary>실제 적용 감도 deg/px.</summary>
        public float EffectiveSensitivity => tuning != null ? tuning.mouseSensitivity * sensitivityScale : 0f;

        void Awake()
        {
            cinemachineCamera = GetComponent<CinemachineCamera>();
            orbital = GetComponent<CinemachineOrbitalFollow>();
            deoccluder = GetComponent<CinemachineDeoccluder>();
            if (target == null) target = FindFirstObjectByType<PlayerController>();
            Bind(target);
        }

        void Start()
        {
            if (target != null) SnapBehind(target.FacingYaw);
        }

        /// <summary>카메라 대상 플레이어를 지정한다.</summary>
        public void Bind(PlayerController player)
        {
            target = player;
            if (target == null) return;
            if (pivot == null || !pivot.IsChildOf(target.transform))
                pivot = target.transform.Find("CameraPivot");
            if (pivot == null) pivot = target.transform;
            input = target.GetComponent<PlayerInputReader>();
            playerBody = target.GetComponent<CharacterController>();
            lockOn = target.GetComponent<PlayerLockOn>();
            lockTarget = null;
            cinemachineCamera.Follow = pivot;
            cinemachineCamera.LookAt = pivot;
            ApplyTuning();
        }

        /// <summary>튜닝 값을 Cinemachine 구성 요소에 반영한다.</summary>
        public void ApplyTuning()
        {
            if (tuning == null) return;
            if (pivot != null && target != null && pivot != target.transform)
                pivot.localPosition = new Vector3(0f, tuning.pivotHeight, 0f);

            var lens = cinemachineCamera.Lens;
            lens.FieldOfView = tuning.fieldOfView;
            lens.NearClipPlane = tuning.nearClipPlane;
            cinemachineCamera.Lens = lens;

            if (orbital != null)
            {
                orbital.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
                orbital.Radius = tuning.distance;
                orbital.TargetOffset = Vector3.zero;
                var tracker = orbital.TrackerSettings;
                tracker.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.WorldSpace;
                tracker.PositionDamping = Vector3.zero;
                orbital.TrackerSettings = tracker;

                orbital.HorizontalAxis.Range = new Vector2(-180f, 180f);
                orbital.HorizontalAxis.Wrap = true;
                orbital.HorizontalAxis.Recentering.Enabled = false;
                orbital.VerticalAxis.Range = new Vector2(tuning.minPitch, tuning.maxPitch);
                orbital.VerticalAxis.Wrap = false;
                orbital.VerticalAxis.Center = tuning.defaultPitch;
                orbital.VerticalAxis.Recentering.Enabled = false;
                orbital.RadialAxis.Value = 1f;
                orbital.RadialAxis.Recentering.Enabled = false;
            }

            if (deoccluder != null)
            {
                deoccluder.IgnoreTag = "Player";
                deoccluder.MinimumDistanceFromTarget = tuning.minDistance;
                var avoid = deoccluder.AvoidObstacles;
                avoid.Enabled = true;
                avoid.CameraRadius = tuning.collisionRadius;
                avoid.Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward;
                avoid.DistanceLimit = 0f;
                avoid.MinimumOcclusionTime = 0f;
                avoid.SmoothingTime = 0f;
                avoid.DampingWhenOccluded = tuning.collisionPullInTime;
                avoid.Damping = tuning.collisionReturnTime;
                deoccluder.AvoidObstacles = avoid;
            }
        }

        /// <summary>현재 벽 당김 감쇠 시간 s.</summary>
        public float CollisionPullInTime => deoccluder != null ? deoccluder.AvoidObstacles.DampingWhenOccluded : 0f;

        /// <summary>튜닝 에셋을 바꾸지 않고 벽 당김 감쇠 시간만 바꾼다(개발용 비교). 음수면 튜닝 값으로 되돌린다.</summary>
        public void SetCollisionPullInTime(float seconds)
        {
            if (deoccluder == null || tuning == null) return;
            var avoid = deoccluder.AvoidObstacles;
            avoid.DampingWhenOccluded = seconds < 0f ? tuning.collisionPullInTime : seconds;
            deoccluder.AvoidObstacles = avoid;
        }

        void Update()
        {
            if (orbital == null || tuning == null) return;

            UpdateRadius(Time.deltaTime);
            if (UpdateLockOn(Time.deltaTime)) return;

            if (input != null && input.RecenterPressed) BeginRecenter();

            if (recentering)
            {
                // 시점 정리 중에는 마우스 입력을 무시한다(임시 처리 Q-007).
                recenterElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(recenterElapsed / tuning.recenterTime);
                float s = t * t * (3f - 2f * t);
                SetAxes(recenterStartYaw + recenterDeltaYaw * s, Mathf.Lerp(recenterStartPitch, recenterEndPitch, s));
                if (t >= 1f) recentering = false;
                return;
            }

            if (input != null) AddLookInput(input.LookDelta);
        }

        /// <summary>마우스 이동량(픽셀)을 회전에 반영한다. 프레임 시간과 무관하게 이동량에 비례한다.</summary>
        public void AddLookInput(Vector2 pixelDelta)
        {
            if (orbital == null || tuning == null || pixelDelta == Vector2.zero) return;
            float sensitivity = EffectiveSensitivity;
            float yaw = orbital.HorizontalAxis.Value + pixelDelta.x * sensitivity;
            float dy = pixelDelta.y * sensitivity * (tuning.invertY ? -1f : 1f);
            // 마우스를 위로 올리면 시선이 위로 향한다 = 카메라가 아래로 내려간다.
            SetAxes(yaw, orbital.VerticalAxis.Value - dy);
        }

        /// <summary>캐릭터 등 뒤·기본 수직 각도로 0.2초 동안 부드럽게 돌린다. 최단 방향으로 회전한다.</summary>
        public void BeginRecenter()
        {
            if (orbital == null || tuning == null || target == null) return;
            recentering = true;
            recenterElapsed = 0f;
            recenterStartYaw = orbital.HorizontalAxis.Value;
            recenterDeltaYaw = Mathf.DeltaAngle(recenterStartYaw, target.FacingYaw);
            recenterStartPitch = orbital.VerticalAxis.Value;
            recenterEndPitch = tuning.defaultPitch;
        }

        /// <summary>지정 방향의 등 뒤·기본 수직 각도로 즉시 이동한다(씬 시작, 개발용 복귀, 구간 시작).</summary>
        public void SnapBehind(float yaw)
        {
            if (orbital == null || tuning == null) return;
            recentering = false;
            SetAxes(yaw, tuning.defaultPitch);
            cinemachineCamera.PreviousStateIsValid = false;
        }

        /// <summary>
        /// 락온 카메라 한 단계. 락온 중이면 true(마우스·시점 정리 무시). 카메라·앨리스·대상이 수평으로 일직선이 되도록 yaw를 맞추고,
        /// 진입·전환은 lockTuning의 시간 동안 실시간 목표로 보간한 뒤 SmoothDampAngle로 따라간다. 해제되면 그 순간 축 값을 그대로 두고
        /// 추적 속도를 버려 다음 마우스 입력부터 자유 조작으로 돌아간다.
        /// </summary>
        bool UpdateLockOn(float dt)
        {
            var currentTarget = lockOn != null && lockOn.isActiveAndEnabled ? lockOn.CurrentTarget : null;
            if (currentTarget == null)
            {
                if (lockTarget != null || lockTransition) ResetLockState();
                return false;
            }

            var lockTuning = lockOn.Tuning;
            recentering = false; // 락온 중에는 시점 정리를 하지 않는다(요청이 와도 버린다).
            if (currentTarget != lockTarget || lockOn.TargetSerial != lockSerial)
            {
                bool switching = lockTarget != null;
                lockTarget = currentTarget;
                lockSerial = lockOn.TargetSerial;
                lockTransition = true;
                lockTransitionElapsed = 0f;
                lockTransitionDuration = switching ? lockTuning.switchTime : lockTuning.enterTime;
                lockStartYaw = orbital.HorizontalAxis.Value;
                lockStartPitch = orbital.VerticalAxis.Value;
                lockYawVelocity = lockPitchVelocity = 0f;
                lockDesiredPitch = float.NaN;
                if (!switching) lastLockYaw = orbital.HorizontalAxis.Value;
                lockYawRate = 0f;
                lockPrevDesiredYaw = float.NaN;
            }

            Vector3 playerPosition = target.transform.position;
            Vector3 targetPoint = currentTarget.TargetPosition;
            if (LockOnMath.TryHorizontalYaw(playerPosition, targetPoint, lockTuning.cameraYawStabilizeDistance, out float yaw))
                lastLockYaw = yaw;
            lockDesiredYaw = lastLockYaw;
            if (dt > 0f)
            {
                float step = float.IsNaN(lockPrevDesiredYaw) ? 0f : Mathf.DeltaAngle(lockPrevDesiredYaw, lockDesiredYaw);
                float rawRate = Mathf.Abs(step) > YawRateDiscontinuity ? 0f : Mathf.Clamp(step / dt, -MaxLeadYawRate, MaxLeadYawRate);
                lockYawRate += (rawRate - lockYawRate) * (1f - Mathf.Exp(-dt / lockTuning.yawRateFilterTime));
                lockPrevDesiredYaw = lockDesiredYaw;
            }

            var profile = lockOn.CurrentProfile;
            var framing = new LockOnMath.FramingInput
            {
                pivot = playerPosition + Vector3.up * tuning.pivotHeight, // 계단 보정 오프셋은 넣지 않는다.
                target = targetPoint,
                targetHalfHeight = profile != null ? profile.framingHeight * 0.5f : 0.7f,
                yaw = lockDesiredYaw,
                radius = orbital.Radius,
                verticalFov = cinemachineCamera.Lens.FieldOfView,
                safeFraction = lockTuning.verticalSafeFraction,
                minPitch = tuning.minPitch,
                maxPitch = tuning.maxPitch,
                preferredPitch = lockTuning.preferredPitch,
                previousPitch = lockDesiredPitch,
                hysteresis = lockTuning.pitchHysteresis,
                playerSeparation = lockTuning.markerSize / 1080f, // 마커 반지름(1080p 기준 NDC)만큼 앨리스 몸과 떨어뜨린다
            };
            if (playerBody != null)
            {
                Vector3 center = playerPosition + playerBody.center;
                framing.playerBottom = center - Vector3.up * (playerBody.height * 0.5f);
                framing.playerTop = center + Vector3.up * (playerBody.height * 0.5f);
            }
            else
            {
                framing.playerBottom = playerPosition;
                framing.playerTop = framing.pivot;
            }
            // 앨리스는 대상을 보는데 카메라 화면에서 대상이 앨리스 몸 뒤에 겹치거나 지형에 가려지면, 화면 안전 영역 안에서 대상이 보이는 상하 각도를 고른다.
            // 앨리스도 보지 못하는 대상(벽 뒤 등)은 기존 규칙만 쓴다(가림 해제 타이머가 처리).
            framingTargetPoint = targetPoint;
            framingLineOfSight ??= CameraSeesTargetPoint;
            lockDesiredPitch = LockOnMath.SolveFramingPitch(framing, lockOn.CurrentTargetVisible ? framingLineOfSight : null,
                out lockFramingFeasible, out lockTargetInView);

            float currentYaw = orbital.HorizontalAxis.Value, currentPitch = orbital.VerticalAxis.Value;
            float newYaw, newPitch;
            if (lockTransition)
            {
                lockTransitionElapsed += dt;
                float t = Mathf.Clamp01(lockTransitionElapsed / lockTransitionDuration);
                float s = t * t * (3f - 2f * t);
                newYaw = lockStartYaw + Mathf.DeltaAngle(lockStartYaw, lockDesiredYaw) * s;
                newPitch = Mathf.Lerp(lockStartPitch, lockDesiredPitch, s);
                if (t >= 1f)
                {
                    lockTransition = false;
                    lockYawVelocity = lockYawRate * lockTuning.yawLeadFactor; // 움직이는 목표를 이어서 따라가도록 현재 속도로 시작한다
                    lockPitchVelocity = 0f;
                }
            }
            else if (dt > 0f)
            {
                // 선행 보정: SmoothDamp는 일정한 속도로 움직이는 목표를 속도 × smoothTime만큼 늦게 따라가므로 그만큼 앞선 값을 목표로 쓴다.
                float lead = lockYawRate * lockTuning.yawSmoothTime * lockTuning.yawLeadFactor;
                newYaw = Mathf.SmoothDampAngle(currentYaw, lockDesiredYaw + lead, ref lockYawVelocity, lockTuning.yawSmoothTime, lockTuning.yawMaxSpeed, dt);
                newPitch = Mathf.SmoothDamp(currentPitch, lockDesiredPitch, ref lockPitchVelocity, lockTuning.pitchSmoothTime, Mathf.Infinity, dt);
            }
            else { newYaw = currentYaw; newPitch = currentPitch; }
            SetAxes(newYaw, newPitch);
            return true;
        }

        /// <summary>
        /// cameraPosition에서 현재 대상 기준점까지 지형·벽 콜라이더가 없는지. 앨리스 몸은 화면 기준(LockOnMath.ClearOfPlayer)으로 따로 보므로 무시한다.
        /// 트리거와 락온 대상(현재 대상 포함)의 콜라이더도 무시한다(PlayerLockOn.IsVisible과 같은 임시 규칙, Q-028).
        /// </summary>
        bool CameraSeesTargetPoint(Vector3 cameraPosition)
        {
            Vector3 delta = framingTargetPoint - cameraPosition;
            float distance = delta.magnitude;
            if (distance < 1e-4f) return true;
            Vector3 dir = delta / distance;
            int count;
            while (true)
            {
                count = Physics.RaycastNonAlloc(cameraPosition, dir, framingHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < framingHits.Length || framingHits.Length >= MaxFramingHits) break;
                framingHits = new RaycastHit[framingHits.Length * 2];
            }
            for (int i = 0; i < count; i++)
            {
                var col = framingHits[i].collider;
                if (col == null || (target != null && col.transform.IsChildOf(target.transform))
                    || col.GetComponentInParent<LockOnTarget>() != null) continue;
                return false;
            }
            return true;
        }

        void ResetLockState()
        {
            lockTarget = null;
            lockTransition = false;
            lockYawVelocity = lockPitchVelocity = 0f;
            lockDesiredPitch = float.NaN;
            lockTargetInView = true;
            recentering = false;
        }

        /// <summary>궤도 반경을 목표(락온 대상 프로필 또는 기본 거리)로 부드럽게 바꾼다. ApplyTuning을 반복 호출하지 않는다.</summary>
        void UpdateRadius(float dt)
        {
            float desired = DesiredRadius;
            if (Mathf.Abs(orbital.Radius - desired) < 1e-4f) { orbital.Radius = desired; radiusVelocity = 0f; return; }
            if (dt <= 0f) return;
            float smooth = lockOn != null ? lockOn.Tuning.radiusSmoothTime : 0.3f;
            orbital.Radius = Mathf.SmoothDamp(orbital.Radius, desired, ref radiusVelocity, smooth, Mathf.Infinity, dt);
        }

        void SetAxes(float yaw, float pitch)
        {
            orbital.HorizontalAxis.Value = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            orbital.VerticalAxis.Value = tuning.ClampPitch(pitch);
        }
    }
}
