using System.Collections.Generic;
using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 씬별 전투 허용 정책(요청서 6.1). 이 컴포넌트가 없는 씬(초원·거인의 방·LockOnTest 등)은 전투 콘텐츠 비허용이다.
    /// 세션 해금 플래그(<see cref="GameSessionState.CombatUnlocked"/>)가 true여도 정책이 없으면 공격·회피는 시작되지 않는다.
    /// <para>
    /// <see cref="localUnlock"/>은 개발 씬(CombatTest)의 로컬 시험 권한이다. 세션 플래그를 바꾸지 않으므로 실제 게임으로 새지 않는다.
    /// <see cref="blockLockOn"/>이 켜져 있으면 씬에 있는 동안 플레이어 락온을 계속 막는다(DD-090, Q-060 단일 bool: 다른 코드가 풀면 다음 프레임 다시 막는다).
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-150)] // 락온 입력 처리(PlayerLockOn) 전에 차단을 걸어 같은 프레임 획득을 막는다
    public sealed class CombatScenePolicy : MonoBehaviour
    {
        static readonly List<CombatScenePolicy> active = new();

        [Tooltip("이 씬에서 전투 콘텐츠를 허용한다(세션 해금 또는 로컬 시험 권한이 함께 있어야 실제로 켜진다).")]
        [SerializeField] bool allowCombat = true;
        [Tooltip("개발 씬 전용 로컬 해금. 세션 해금 플래그와 무관하게 이 씬에서만 전투를 켠다.")]
        [SerializeField] bool localUnlock;
        [Tooltip("이 씬에 있는 동안 플레이어 락온을 막는다(DD-090).")]
        [SerializeField] bool blockLockOn = true;
        [Tooltip("락온을 막을 대상. 비우면 씬의 PlayerLockOn을 찾는다.")]
        [SerializeField] PlayerLockOn lockOn;

        /// <summary>현재 활성 정책(마지막으로 켜진 것). 없으면 null = 전투 비허용.</summary>
        public static CombatScenePolicy Current => active.Count > 0 ? active[active.Count - 1] : null;

        /// <summary>지금 이 씬에서 전투(공격·회피 시작)를 허용하는지.</summary>
        public static bool CombatAllowedNow
        {
            get
            {
                var p = Current;
                return p != null && p.AllowsCombat;
            }
        }

        public bool AllowCombat { get => allowCombat; set => allowCombat = value; }
        public bool LocalUnlock { get => localUnlock; set => localUnlock = value; }
        public bool BlockLockOn => blockLockOn;
        public bool AllowsCombat => isActiveAndEnabled && allowCombat && (GameSessionState.CombatUnlocked || localUnlock);

        public void Configure(bool allow, bool local, bool blockLock, PlayerLockOn target = null)
        {
            allowCombat = allow;
            localUnlock = local;
            blockLockOn = blockLock;
            if (target != null) lockOn = target;
            EnforceLockOnBlock();
        }

        void OnEnable()
        {
            active.Remove(this);
            active.Add(this);
            EnforceLockOnBlock();
        }

        void OnDisable()
        {
            active.Remove(this);
            // 이 정책이 건 차단만 푼다(씬 전환·비활성화 뒤 락온이 영구히 막히지 않게).
            if (blockedByMe && lockOn != null && lockOn.IsBlocked) lockOn.SetLockOnBlocked(false);
            blockedByMe = false;
        }

        void Update() => EnforceLockOnBlock();
        void LateUpdate() => EnforceLockOnBlock();
        bool blockedByMe;
        bool searched;

        void EnforceLockOnBlock()
        {
            if (!blockLockOn) return;
            if (lockOn == null && !searched) { lockOn = FindAnyObjectByType<PlayerLockOn>(); searched = true; } // 없으면 매 프레임 찾지 않는다
            if (lockOn != null && !lockOn.IsBlocked) { lockOn.SetLockOnBlocked(true); blockedByMe = true; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch() => active.Clear();
    }
}
