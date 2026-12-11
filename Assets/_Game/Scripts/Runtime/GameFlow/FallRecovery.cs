using System;
using System.Collections;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 복구 순간 이동 앞뒤에 연출(2단계 ScreenFader 등)을 끼우는 연결 지점. 없으면 즉시 이동한다.
    /// BeforeTeleport가 끝나야 순간 이동하고, AfterTeleport가 끝나야 입력 제한 유지 시간을 센다.
    /// </summary>
    public interface IFallRecoveryTransition
    {
        IEnumerator BeforeTeleport(FallRecoveryReason reason);
        IEnumerator AfterTeleport();
    }

    /// <summary>
    /// 게임 씬 전용 비정상 낙하 복구(DD-038, Q-012 임시 T-11). 정상 점프·경사·뿌리 통과는 건드리지 않고,
    /// 맵 하한 이탈이나 긴 자유 낙하에서 마지막 안전 위치(없거나 막히면 스폰)로 되돌린다. 진행 상태는 바꾸지 않는다.
    /// 공용 Player.prefab에는 붙이지 않고 스테이지 씬 빌더가 배치한다. 수치는 <see cref="FallRecoverySettings"/>(스테이지별, 임시).
    /// 입력 제한(<see cref="GameplayInputGate"/>)과 자동 복구 중단(<see cref="Suspend"/>)은 서로 독립이다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FallRecovery : MonoBehaviour
    {
        [SerializeField] FallRecoverySettings settings;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [Tooltip("비우면 player의 PlayerLockOn. 복구 때 기존 락온을 해제한다.")]
        [SerializeField] PlayerLockOn lockOn;
        [Tooltip("비우면 player의 GameplayInputGate.")]
        [SerializeField] GameplayInputGate inputGate;
        [Tooltip("안전 위치가 없거나 쓸 수 없을 때의 복구 위치와 방향.")]
        [SerializeField] Transform spawnPoint;
        [Tooltip("안전 위치로 기록하지 않을 위험 영역 중심(토끼굴 등). 반경은 settings.hazardExcludeRadius.")]
        [SerializeField] Transform[] hazardCenters = Array.Empty<Transform>();

        static readonly Collider[] OverlapHits = new Collider[16];
        static readonly RaycastHit[] ProbeHits = new RaycastHit[8];

        readonly FallRecoveryMonitor monitor = new();
        readonly RecoveryHistory history = new();
        readonly OwnerSet suspensions = new();
        CharacterController body;
        FallRecoverySettings runtimeSettings;
        IFallRecoveryTransition transition;
        float sampleTimer;

        public FallRecoverySettings Settings => settings != null ? settings : runtimeSettings != null ? runtimeSettings : (runtimeSettings = FallRecoverySettings.CreateDefault());
        public FallRecoveryMonitor Monitor => monitor;
        public PlayerController Player => player;
        public bool HasSafePosition { get; private set; }
        public Vector3 SafePosition { get; private set; }
        public float SafeYaw { get; private set; }
        public bool IsRecovering { get; private set; }
        public bool IsSuspended => suspensions.Count > 0 && RefreshSuspensions();
        public int SuspensionCount => suspensions.Count;
        public int RecoveryCount { get; private set; }
        public FallRecoveryReason LastReason { get; private set; }
        /// <summary>마지막 복구 위치가 스폰이었는지(안전 위치가 없거나 막혔거나 반복됨).</summary>
        public bool LastUsedSpawn { get; private set; }
        /// <summary>마지막 복구에서 안전 위치를 버린 이유(진단용). 없으면 null.</summary>
        public string LastFallbackReason { get; private set; }
        /// <summary>안전 위치와 스폰을 모두 쓸 수 없어 자동 복구를 멈췄는지. 새 안전 위치가 기록되면 풀린다. 재시작으로도 풀린다.</summary>
        public bool HasFailed { get; private set; }
        public string LastFailure { get; private set; }

        /// <summary>복구를 시작할 때(입력 제한·락온 해제 직후, 순간 이동 전).</summary>
        public event Action<FallRecoveryReason> RecoveryStarted;
        /// <summary>순간 이동 직후.</summary>
        public event Action<Vector3> RecoveryTeleported;
        /// <summary>복구 입력 제한을 푼 뒤.</summary>
        public event Action RecoveryFinished;
        /// <summary>복구 위치를 찾지 못해 실패 상태가 됐을 때.</summary>
        public event Action<string> RecoveryFailed;

        public void Configure(PlayerController target, PlayerCameraController cameraController, Transform spawn, FallRecoverySettings stageSettings)
        {
            player = target;
            playerCamera = cameraController;
            spawnPoint = spawn;
            settings = stageSettings;
            ResolveReferences();
        }

        public void SetHazards(params Transform[] centers) => hazardCenters = centers ?? Array.Empty<Transform>();
        public void SetTransition(IFallRecoveryTransition value) => transition = value;

        void Awake() => ResolveReferences();

        void ResolveReferences()
        {
            if (player == null) return;
            body = player.GetComponent<CharacterController>();
            if (lockOn == null) lockOn = player.GetComponent<PlayerLockOn>();
            if (inputGate == null) inputGate = player.GetComponent<GameplayInputGate>();
        }

        // ------------------------------------------------------------------ 자동 복구 중단

        /// <summary>
        /// 의도된 낙하·컷씬 동안 자동 복구를 멈춘다(입력 제한과 별개). 여러 소유자가 걸 수 있고 마지막 소유자가 풀어야 재개된다.
        /// 중단 중에는 안전 위치도 기록하지 않는다. 재개하면 공중·지상 시간을 0부터 센다.
        /// </summary>
        public bool Suspend(object owner)
        {
            if (!suspensions.Add(owner)) return false;
            monitor.ResetTimers();
            return true;
        }

        public bool Resume(object owner)
        {
            if (!suspensions.Remove(owner)) return false;
            if (suspensions.Count == 0) monitor.ResetTimers();
            return true;
        }

        public bool IsSuspendedBy(object owner) => suspensions.Contains(owner);

        bool RefreshSuspensions()
        {
            if (suspensions.PruneDestroyed() > 0 && suspensions.Count == 0) monitor.ResetTimers();
            return suspensions.Count > 0;
        }

        // ------------------------------------------------------------------ 매 프레임 판정

        void Update()
        {
            if (player == null || IsRecovering) return;
            Tick(Time.deltaTime);
        }

        /// <summary>판정 한 단계. 테스트가 고정 dt로 직접 부를 수 있다(이때 이 컴포넌트를 비활성화해 Update와 겹치지 않게 한다).</summary>
        public void Tick(float dt)
        {
            if (player == null || IsRecovering) return;
            bool suspended = IsSuspended;
            bool contact = player.TimeWithoutContact <= 0f;
            var reason = monitor.Tick(Settings, dt, player.transform.position.y, player.IsGrounded, contact, suspended);
            if (suspended) return;

            if (monitor.IsStableGround(Settings))
            {
                sampleTimer -= dt;
                if (sampleTimer <= 0f)
                {
                    sampleTimer = Settings.safeSampleInterval;
                    TryRecordSafePosition(player.transform.position, player.FacingYaw);
                }
            }
            else sampleTimer = 0f;

            if (reason != FallRecoveryReason.None && !HasFailed) BeginRecovery(reason);
        }

        /// <summary>위치가 안전 위치 조건을 만족하면 기록한다. 기록했으면 true.</summary>
        public bool TryRecordSafePosition(Vector3 feet, float yaw)
        {
            if (InHazard(feet) || !IsPositionUsable(feet, out _)) return false;
            SafePosition = feet;
            SafeYaw = yaw;
            HasSafePosition = true;
            if (HasFailed) { HasFailed = false; LastFailure = null; }
            return true;
        }

        public void ClearSafePosition() => HasSafePosition = false;

        /// <summary>개발 도구·외부 요청으로 즉시 복구한다. 이미 복구 중이면 false.</summary>
        public bool RequestRecovery(FallRecoveryReason reason = FallRecoveryReason.Manual)
        {
            if (player == null || IsRecovering) return false;
            BeginRecovery(reason);
            return true;
        }

        void BeginRecovery(FallRecoveryReason reason)
        {
            IsRecovering = true;
            LastReason = reason;
            if (inputGate != null) inputGate.Block(this);
            if (lockOn != null && lockOn.IsLocked) lockOn.ReleaseLock(LockOnReleaseReason.Blocked);
            RecoveryStarted?.Invoke(reason);
            StartCoroutine(RecoveryRoutine(reason));
        }

        IEnumerator RecoveryRoutine(FallRecoveryReason reason)
        {
            if (transition != null) yield return transition.BeforeTeleport(reason);

            if (!ChooseTarget(out Vector3 target, out float yaw))
            {
                HasFailed = true;
                Debug.LogError("[FallRecovery] " + LastFailure, this);
                EndRecovery();
                RecoveryFailed?.Invoke(LastFailure);
                yield break;
            }

            player.Teleport(target + Vector3.up * Settings.teleportLift, yaw); // 속도·명령·접지 상태 초기화, GroundStepSmoother 보정 제거(Teleported)
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            history.Record(target, Time.time);
            monitor.ResetTimers();
            sampleTimer = 0f;
            RecoveryCount++;
            RecoveryTeleported?.Invoke(target);

            if (transition != null) yield return transition.AfterTeleport();
            float hold = Settings.postRecoveryInputHold;
            if (hold > 0f) yield return new WaitForSeconds(hold);
            EndRecovery();
            RecoveryFinished?.Invoke();
        }

        void EndRecovery()
        {
            IsRecovering = false;
            if (inputGate != null) inputGate.Unblock(this);
        }

        void OnDisable()
        {
            // 복구 대기 중 비활성화·파괴돼도 입력 제한을 남기지 않는다. 다른 시스템의 제한은 그대로 둔다.
            if (IsRecovering) EndRecovery();
        }

        /// <summary>안전 위치 → 스폰 순서로 쓸 수 있는 복구 위치를 고른다. 둘 다 안 되면 false와 LastFailure.</summary>
        bool ChooseTarget(out Vector3 target, out float yaw)
        {
            var s = Settings;
            LastUsedSpawn = false;
            LastFallbackReason = null;
            string safeProblem = null;
            if (!HasSafePosition) safeProblem = "no safe position";
            else if (history.CountRecent(SafePosition, Time.time, s.repeatWindow, s.samePointDistance) >= s.repeatLimit) safeProblem = "repeated recovery at safe position";
            else if (!IsPositionUsable(SafePosition, out string why)) safeProblem = "safe position " + why;

            if (safeProblem == null)
            {
                target = SafePosition;
                yaw = SafeYaw;
                return true;
            }

            LastFallbackReason = safeProblem;
            if (safeProblem != "no safe position") HasSafePosition = false; // 막힌·반복된 안전 위치는 버린다.

            if (spawnPoint != null)
            {
                Vector3 spawn = spawnPoint.position;
                string spawnProblem = null;
                if (history.CountRecent(spawn, Time.time, s.repeatWindow, s.samePointDistance) >= s.repeatLimit) spawnProblem = "repeated recovery at spawn";
                else if (!IsPositionUsable(spawn, out string why)) spawnProblem = "spawn " + why;
                if (spawnProblem == null)
                {
                    target = spawn;
                    yaw = spawnPoint.eulerAngles.y;
                    LastUsedSpawn = true;
                    return true;
                }
                LastFailure = $"No usable recovery position ({safeProblem}; {spawnProblem}). Auto recovery stopped; restart the stage.";
            }
            else LastFailure = $"No usable recovery position ({safeProblem}; no spawn point). Auto recovery stopped; restart the stage.";

            target = default;
            yaw = 0f;
            return false;
        }

        // ------------------------------------------------------------------ 위치 검증

        bool InHazard(Vector3 feet)
        {
            float r = Settings.hazardExcludeRadius;
            if (r <= 0f || hazardCenters == null) return false;
            for (int i = 0; i < hazardCenters.Length; i++)
            {
                var h = hazardCenters[i];
                if (h == null) continue;
                Vector3 d = feet - h.position;
                d.y = 0f;
                if (d.sqrMagnitude < r * r) return true;
            }
            return false;
        }

        /// <summary>
        /// 현재 플레이어 캡슐(CharacterController 실제 치수, 165cm 규격)이 feet에 설 수 있는지: 캡슐 공간이 비어 있고(트리거·자기 콜라이더 제외,
        /// 투명벽 레이어 포함) 중심 바로 아래에 걸을 수 있는 바닥이 있으며 위험 영역 밖이어야 한다.
        /// </summary>
        public bool IsPositionUsable(Vector3 feet, out string problem)
        {
            problem = null;
            if (body == null) ResolveReferences();
            if (body == null) { problem = "has no CharacterController"; return false; }
            if (!float.IsFinite(feet.x) || !float.IsFinite(feet.y) || !float.IsFinite(feet.z)) { problem = "is not finite"; return false; }
            if (InHazard(feet)) { problem = "is inside a hazard zone"; return false; }

            float scale = Mathf.Max(player.transform.lossyScale.x, player.transform.lossyScale.y);
            float radius = body.radius * scale;
            float height = Mathf.Max(body.height * scale, radius * 2f);
            Vector3 center = feet + body.center * scale + Vector3.up * Settings.teleportLift;
            float half = height * 0.5f - radius;
            const float skin = 0.03f; // 바닥·벽에 닿기만 한 것은 겹침으로 보지 않는다.
            Vector3 bottom = center + Vector3.down * (half - skin);
            Vector3 top = center + Vector3.up * half;
            int n = Physics.OverlapCapsuleNonAlloc(bottom, top, Mathf.Max(0.01f, radius - skin), OverlapHits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = OverlapHits[i];
                if (c == null || c == body || c.transform.IsChildOf(player.transform)) continue;
                problem = "is blocked by " + c.name;
                return false;
            }

            float up = 0.5f;
            int hits = Physics.RaycastNonAlloc(feet + Vector3.up * up, Vector3.down, ProbeHits, up + Settings.groundProbeDistance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < hits; i++)
            {
                var h = ProbeHits[i];
                if (h.collider == body || h.collider.transform.IsChildOf(player.transform)) continue;
                if (h.distance < best) { best = h.distance; normal = h.normal; }
            }
            if (best == float.MaxValue) { problem = "has no ground below"; return false; }
            float limit = player.Tuning != null ? player.Tuning.slopeLimit + 1f : body.slopeLimit;
            if (Vector3.Angle(normal, Vector3.up) > limit) { problem = "has no walkable ground below"; return false; }
            return true;
        }
    }
}
