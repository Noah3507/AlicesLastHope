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

        bool recentering;
        float recenterElapsed;
        float recenterStartYaw, recenterDeltaYaw, recenterStartPitch, recenterEndPitch;

        public PlayerCameraTuning Tuning => tuning;
        public PlayerController Target => target;
        public Transform Pivot => pivot;
        public float Yaw => orbital != null ? orbital.HorizontalAxis.Value : 0f;
        public float Pitch => orbital != null ? orbital.VerticalAxis.Value : 0f;
        public bool IsRecentering => recentering;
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

        void SetAxes(float yaw, float pitch)
        {
            orbital.HorizontalAxis.Value = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            orbital.VerticalAxis.Value = tuning.ClampPitch(pitch);
        }
    }
}
