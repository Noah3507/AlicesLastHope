using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.LockOn
{
    /// <summary>락온이 풀린 이유.</summary>
    public enum LockOnReleaseReason
    {
        None,
        /// <summary>가운데 버튼 또는 코드에서 해제.</summary>
        Manual,
        /// <summary>해제 거리 이상이 해제 시간을 넘게 이어짐.</summary>
        Distance,
        /// <summary>장애물에 가림 해제 시간 동안 가려짐.</summary>
        Occluded,
        TargetDefeated,
        /// <summary>대상 비활성화 또는 파괴.</summary>
        TargetUnavailable,
        TargetUntargetable,
        /// <summary>컷씬 등 외부 차단 요청.</summary>
        Blocked,
        /// <summary>플레이어 락온 컴포넌트가 꺼짐.</summary>
        PlayerDisabled,
    }

    /// <summary>
    /// 플레이어 락온 상태. 후보 탐색은 최초 락온과 휠 전환 때만 하고, 현재 대상의 거리·가시성은 매 프레임 확인한다(DD-022).
    /// 실행 순서: 이 컴포넌트(-110)가 이전 프레임 결과로 자동 해제를 판단 → PlayerInputReader(-100)가 <see cref="HandleInput"/>을 호출하고
    /// 이동 명령에 대상 기준점을 넣음 → PlayerController(-50) 이동 → PlayerCameraController(-40) 락온 카메라.
    /// </summary>
    [DefaultExecutionOrder(-110)]
    public sealed class PlayerLockOn : MonoBehaviour
    {
        [SerializeField] LockOnTuning tuning;
        [Tooltip("화면 판정 카메라. 비우면 Camera.main.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("켜면 Update에서 Tick하지 않는다. 테스트가 직접 Tick(dt)을 호출할 때 사용한다.")]
        [SerializeField] bool manualTick;
        [SerializeField] bool lockOnBlocked;

        LockOnTarget current;
        LockOnTuning runtimeTuning;
        LockOnTargetProfile fallbackProfile;
        readonly List<LockOnCandidate> candidates = new();
        readonly List<LockOnTarget> candidateTargets = new();
        RaycastHit[] hits = new RaycastHit[16];
        const int MaxHitBuffer = 1024;

        /// <summary>새로 락온한 순간(대상).</summary>
        public event Action<LockOnTarget> LockAcquired;
        /// <summary>휠로 대상을 바꾼 순간(이전 대상, 새 대상).</summary>
        public event Action<LockOnTarget, LockOnTarget> TargetChanged;
        /// <summary>락온이 풀린 순간(풀린 대상, 이유). 대상이 파괴된 경우 대상은 Unity null일 수 있다.</summary>
        public event Action<LockOnTarget, LockOnReleaseReason> LockReleased;

        public LockOnTuning Tuning => tuning != null ? tuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = CreateDefaultTuning());
        public LockOnTarget CurrentTarget => current != null ? current : null;
        public bool IsLocked => current != null;
        public bool IsBlocked => lockOnBlocked;
        public bool ManualTick { get => manualTick; set => manualTick = value; }
        public LockOnReleaseReason LastReleaseReason { get; private set; }
        /// <summary>락온 획득·전환마다 증가한다. 카메라가 전환 보간을 시작하는 데 쓴다.</summary>
        public int TargetSerial { get; private set; }

        // 진단·디버그 표시용(마지막 Tick 결과)
        public float DistanceTimer => distanceTimer;
        public float OcclusionTimer => occlusionTimer;
        public bool CurrentTargetVisible { get; private set; }
        public bool CurrentTargetOnScreen { get; private set; }
        public float CurrentDistance { get; private set; }
        public float CurrentHorizontalDistance { get; private set; }

        float distanceTimer, occlusionTimer;

        /// <summary>가시성 Raycast와 거리 측정 기준점: 루트(발) + eyeHeight. 계단 보정의 영향을 받지 않는다(임시 Q-028).</summary>
        public Vector3 EyePosition => transform.position + Vector3.up * Tuning.eyeHeight;

        public Camera ViewCamera
        {
            get => viewCamera != null ? viewCamera : Camera.main;
            set => viewCamera = value;
        }

        public void SetTuning(LockOnTuning newTuning) => tuning = newTuning;

        static LockOnTuning CreateDefaultTuning()
        {
            var t = ScriptableObject.CreateInstance<LockOnTuning>();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        void OnEnable() => LockOnTarget.BecameUnavailable += OnTargetUnavailable;

        void OnDisable()
        {
            LockOnTarget.BecameUnavailable -= OnTargetUnavailable;
            ReleaseLock(LockOnReleaseReason.PlayerDisabled);
        }

        void OnDestroy()
        {
            if (runtimeTuning != null) Destroy(runtimeTuning);
            if (fallbackProfile != null) Destroy(fallbackProfile);
        }

        void Update()
        {
            if (!manualTick) Tick(Time.deltaTime);
        }

        /// <summary>현재 대상 기준점. 락온 중이 아니면 false.</summary>
        public bool TryGetTargetPoint(out Vector3 point)
        {
            if (current != null) { point = current.TargetPosition; return true; }
            point = default;
            return false;
        }

        LockOnTargetProfile ProfileOf(LockOnTarget target)
        {
            if (target.Profile != null) return target.Profile;
            if (fallbackProfile == null)
            {
                fallbackProfile = ScriptableObject.CreateInstance<LockOnTargetProfile>();
                fallbackProfile.hideFlags = HideFlags.HideAndDontSave;
            }
            return fallbackProfile; // 프로필이 없으면 일반 적 기본 규칙
        }

        public LockOnTargetProfile CurrentProfile => current != null ? ProfileOf(current) : null;

        /// <summary>
        /// 락온 입력 처리. 가운데 버튼이 휠보다 먼저이고 한 프레임에 동작은 하나만 실행한다.
        /// 가운데 버튼: 락온 중이면 해제, 아니면 대상이 있을 때 락온. 버튼을 이 메서드가 썼으면 true(시점 정리를 하지 않는다).
        /// inputAllowed가 false(커서 해제·포커스 없음)면 락온 상태는 유지하고 새 락온 조작은 막는다. 이때 락온 중의 가운데 버튼은 무시하되 소비한다.
        /// </summary>
        public bool HandleInput(bool lockPressed, int switchDirection, bool inputAllowed)
        {
            if (!inputAllowed) return lockPressed && IsLocked;
            if (lockPressed)
            {
                if (IsLocked) { ReleaseLock(LockOnReleaseReason.Manual); return true; }
                return TryAcquire();
            }
            if (switchDirection != 0 && IsLocked) TrySwitch(switchDirection);
            return false;
        }

        /// <summary>최초 락온. 후보가 없거나 차단 중이면 false.</summary>
        public bool TryAcquire()
        {
            if (lockOnBlocked || !isActiveAndEnabled) return false;
            var cam = ViewCamera;
            if (cam == null) return false;
            CollectCandidates(cam, null);
            int index = LockOnMath.SelectInitial(candidates, cam.aspect);
            if (index < 0) return false;
            var previous = current;
            SetCurrent(candidateTargets[index]);
            if (previous != null) TargetChanged?.Invoke(previous, current);
            else LockAcquired?.Invoke(current);
            return true;
        }

        /// <summary>휠 전환. direction &gt; 0 = 오른쪽, &lt; 0 = 왼쪽. 해당 방향에 후보가 없으면 현재 대상을 유지하고 false.</summary>
        public bool TrySwitch(int direction)
        {
            if (!IsLocked || direction == 0 || lockOnBlocked) return false;
            var cam = ViewCamera;
            if (cam == null) return false;
            var currentCandidate = MakeCandidate(cam, current, EyePosition);
            CollectCandidates(cam, current);
            int index = LockOnMath.SelectSwitch(candidates, currentCandidate, direction);
            if (index < 0) return false;
            var previous = current;
            SetCurrent(candidateTargets[index]);
            TargetChanged?.Invoke(previous, current);
            return true;
        }

        void SetCurrent(LockOnTarget target)
        {
            current = target;
            distanceTimer = 0f; // 대상 전환 시 이전 대상의 타이머를 초기화한다.
            occlusionTimer = 0f;
            CurrentTargetVisible = true;
            TargetSerial++;
            UpdateDiagnostics();
        }

        /// <summary>락온을 해제한다. 락온 중이 아니면 아무것도 하지 않는다(이벤트 중복 없음).</summary>
        public void ReleaseLock(LockOnReleaseReason reason)
        {
            if (ReferenceEquals(current, null)) return;
            var released = current;
            current = null;
            distanceTimer = 0f;
            occlusionTimer = 0f;
            LastReleaseReason = reason;
            LockReleased?.Invoke(released, reason);
        }

        /// <summary>컷씬 등에서 락온을 막는다. 막으면 즉시 해제하고, 풀어도 이전 대상을 복구하지 않는다.</summary>
        public void SetLockOnBlocked(bool blocked)
        {
            lockOnBlocked = blocked;
            if (blocked) ReleaseLock(LockOnReleaseReason.Blocked);
        }

        void OnTargetUnavailable(LockOnTarget target, LockOnUnavailableReason reason)
        {
            if (!ReferenceEquals(target, current)) return;
            ReleaseLock(reason switch
            {
                LockOnUnavailableReason.Defeated => LockOnReleaseReason.TargetDefeated,
                LockOnUnavailableReason.Untargetable => LockOnReleaseReason.TargetUntargetable,
                _ => LockOnReleaseReason.TargetUnavailable,
            });
        }

        /// <summary>현재 대상의 유효성·거리·가림을 확인하고 자동 해제한다.</summary>
        public void Tick(float dt)
        {
            if (ReferenceEquals(current, null)) return;
            if (current == null || !current.isActiveAndEnabled) { ReleaseLock(LockOnReleaseReason.TargetUnavailable); return; }
            if (current.IsDefeated) { ReleaseLock(LockOnReleaseReason.TargetDefeated); return; }
            if (!current.IsTargetable) { ReleaseLock(LockOnReleaseReason.TargetUntargetable); return; }
            if (lockOnBlocked) { ReleaseLock(LockOnReleaseReason.Blocked); return; }

            UpdateDiagnostics();
            var profile = ProfileOf(current);
            if (profile.useDistanceRelease &&
                LockOnMath.StepDistanceTimer(ref distanceTimer, CurrentDistance >= profile.releaseDistance, dt, profile.releaseTime))
            {
                ReleaseLock(LockOnReleaseReason.Distance);
                return;
            }
            if (!profile.useDistanceRelease) distanceTimer = 0f;
            if (LockOnMath.StepOcclusionTimer(ref occlusionTimer, !CurrentTargetVisible, dt, profile.occlusionReleaseTime))
                ReleaseLock(LockOnReleaseReason.Occluded);
        }

        void UpdateDiagnostics()
        {
            if (current == null) return;
            Vector3 eye = EyePosition, point = current.TargetPosition;
            CurrentDistance = Vector3.Distance(eye, point);
            Vector3 h = point - eye; h.y = 0f;
            CurrentHorizontalDistance = h.magnitude;
            CurrentTargetVisible = IsVisible(eye, current);
            var cam = ViewCamera;
            CurrentTargetOnScreen = cam != null && LockOnMath.IsOnScreen(cam.WorldToViewportPoint(point), cam.nearClipPlane);
        }

        void CollectCandidates(Camera cam, LockOnTarget exclude)
        {
            candidates.Clear();
            candidateTargets.Clear();
            Vector3 eye = EyePosition;
            var list = LockOnTarget.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var target = list[i];
                if (target == null || target == exclude || !target.IsTargetable) continue;
                var profile = ProfileOf(target);
                var c = MakeCandidate(cam, target, eye);
                if (profile.useInitialDistanceLimit && c.distance > profile.initialLockDistance) continue;
                if (!c.onScreen && profile.requireOnScreenForInitialLock) continue;
                if (!IsVisible(eye, target)) continue;
                candidates.Add(c);
                candidateTargets.Add(target);
            }
        }

        static LockOnCandidate MakeCandidate(Camera cam, LockOnTarget target, Vector3 eye)
        {
            Vector3 point = target.TargetPosition;
            Vector3 vp = cam.WorldToViewportPoint(point);
            bool inFront = vp.z > cam.nearClipPlane;
            return new LockOnCandidate
            {
                id = target.GetInstanceID(),
                viewport = vp,
                distance = Vector3.Distance(eye, point),
                inFront = inFront,
                onScreen = LockOnMath.IsOnScreen(vp, cam.nearClipPlane),
                offAxisAngle = Vector3.Angle(cam.transform.forward, point - cam.transform.position),
            };
        }

        /// <summary>
        /// eye에서 대상 기준점까지 장애물이 없는지. 트리거, 플레이어 자신, 대상 자신, 다른 락온 대상의 콜라이더는 장애물로 보지 않는다(임시 Q-028).
        /// 모든 충돌을 확인하며(결과가 거리순이라고 가정하지 않음), 버퍼가 가득 차면 키워서 다시 확인한다.
        /// </summary>
        public bool IsVisible(Vector3 eye, LockOnTarget target)
        {
            Vector3 delta = target.TargetPosition - eye;
            float distance = delta.magnitude;
            if (distance < 1e-4f) return true;
            Vector3 dir = delta / distance;
            int count;
            while (true)
            {
                count = Physics.RaycastNonAlloc(eye, dir, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < hits.Length || hits.Length >= MaxHitBuffer) break;
                hits = new RaycastHit[hits.Length * 2];
            }
            Transform self = transform, targetRoot = target.transform;
            for (int i = 0; i < count; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                Transform t = col.transform;
                if (t.IsChildOf(self) || t.IsChildOf(targetRoot)) continue;
                if (col.GetComponentInParent<LockOnTarget>() != null) continue; // 다른 적은 벽으로 보지 않는다(임시)
                return false;
            }
            return true;
        }

        /// <summary>현재 프레임 기준 후보 수(디버그용, 후보 탐색을 새로 한다).</summary>
        public int CountCandidates()
        {
            var cam = ViewCamera;
            if (cam == null) return 0;
            CollectCandidates(cam, null);
            return candidates.Count;
        }
    }
}
