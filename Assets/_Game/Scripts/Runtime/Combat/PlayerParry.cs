using System;
using AlicesLastHope.GameFlow;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Combat
{
    /// <summary>패링 입력을 받지 않은 이유(개발 표시용).</summary>
    public enum ParryReject { None, Waiting, Busy, Invulnerable, Blocked }

    /// <summary>
    /// 앨리스 패링(시험 기능). 이 컴포넌트가 붙어 있고 켜진 앨리스만 패링한다. Player 프리팹에는 넣지 않고 시험 씬의 앨리스에만 붙인다.
    /// <list type="bullet">
    /// <item>마우스 우클릭. 공격·회피·경직·회복 등 다른 행동 중이거나 맞은 뒤 무적인 동안에는 받지 않는다.</item>
    /// <item>누른 뒤 일찍 닿은 타격은 퍼펙트 패링(피해 없음), 조금 늦게 닿은 타격은 일반 패링(피해 감소)이다. 적은 피해를 주기 직전에 <see cref="Judge"/>를 부른다.</item>
    /// <item>시간 정지 능력의 쿨타임 감소는 나중에 <see cref="Parried"/>(퍼펙트에만 발생)를 구독해 잇는다. 시계 해금 확인은 그쪽에서 한다.</item>
    /// <item>실행 순서 −70: PlayerCombat(−80) 다음이라 같은 프레임에 공격이 시작되면 공격이 우선한다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-70)]
    [RequireComponent(typeof(PlayerCombat), typeof(PlayerHealth))]
    public sealed class PlayerParry : MonoBehaviour
    {
        [SerializeField] ParryTuning tuning;

        readonly ParryTiming timing = new();
        PlayerCombat combat;
        PlayerHealth health;
        bool cursorReadyPrev;
        int flashIndex = -1, slowIndex = -1, windowIndex = -1, reductionIndex = -1, colorIndex = -1;

        public ParryTuning Tuning => tuning;
        public bool CanParry => tuning != null && isActiveAndEnabled;
        public float GuardBreakDuration => tuning != null ? tuning.guardBreak : 0f;
        /// <summary>퍼펙트 패링 횟수.</summary>
        public int SuccessCount { get; private set; }
        /// <summary>일반 패링 횟수.</summary>
        public int GuardCount { get; private set; }

        /// <summary>지금 고른 후보. 실행 중에 바꿔도 조정 데이터 에셋은 바뀌지 않는다.</summary>
        public int FlashIndex { get => Wrap(flashIndex < 0 ? tuning.defaultFlash : flashIndex, tuning.flashPresets.Length); set => flashIndex = Wrap(value, tuning.flashPresets.Length); }
        public int SlowIndex { get => Wrap(slowIndex < 0 ? tuning.defaultSlow : slowIndex, tuning.slowPresets.Length); set => slowIndex = Wrap(value, tuning.slowPresets.Length); }
        public int WindowIndex { get => Wrap(windowIndex < 0 ? tuning.defaultWindow : windowIndex, tuning.windows.Length); set => windowIndex = Wrap(value, tuning.windows.Length); }
        public int ReductionIndex { get => Wrap(reductionIndex < 0 ? tuning.defaultReduction : reductionIndex, tuning.reductions.Length); set => reductionIndex = Wrap(value, tuning.reductions.Length); }
        public int ColorIndex { get => Wrap(colorIndex < 0 ? tuning.defaultColor : colorIndex, tuning.colors.Length); set => colorIndex = Wrap(value, tuning.colors.Length); }
        public ParryWindowPreset Window => tuning != null && tuning.windows.Length > 0 ? tuning.windows[WindowIndex] : default;
        public float Reduction => tuning != null && tuning.reductions.Length > 0 ? tuning.reductions[ReductionIndex] : 0f;
        public ParryColorPreset Colors => tuning != null && tuning.colors.Length > 0 ? tuning.colors[ColorIndex] : default;
        public ParryFlashPreset Flash => tuning != null && tuning.flashPresets.Length > 0 ? tuning.flashPresets[FlashIndex] : default;
        public ParrySlowPreset Slow => tuning != null && tuning.slowPresets.Length > 0 ? tuning.slowPresets[SlowIndex] : new ParrySlowPreset("-", 1f, 0f, 1f);

        /// <summary>우클릭했다. 받지 않았으면 이유를 준다.</summary>
        public event Action<ParryReject> Pressed;
        /// <summary>퍼펙트 패링에 성공했다(공격한 적). 시간 정지 쿨타임 감소처럼 퍼펙트에만 주는 보상은 여기에 잇는다.</summary>
        public event Action<GameObject> Parried;
        /// <summary>일반 패링으로 막았다(공격한 적). 줄어든 피해가 들어가기 직전에 발생한다.</summary>
        public event Action<GameObject> Guarded;

        public void Configure(ParryTuning value) => tuning = value;

        void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            health = GetComponent<PlayerHealth>();
        }

        void OnDisable() => timing.Clear();

        void Update()
        {
            bool ready = cursorReadyPrev;
            cursorReadyPrev = Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
            var mouse = Mouse.current;
            if (tuning == null || mouse == null || !ready || !cursorReadyPrev || !mouse.rightButton.wasPressedThisFrame) return;
            Press();
        }

        /// <summary>우클릭 한 번과 같다(입력 장치 검사는 하지 않음).</summary>
        public ParryReject Press()
        {
            var reject = CheckState();
            if (reject == ParryReject.None && !timing.TryPress(Time.time, tuning.retryDelay)) reject = ParryReject.Waiting;
            Raise(Pressed, reject);
            return reject;
        }

        /// <summary>
        /// 근접 타격이 닿기 직전에 적이 부른다. 퍼펙트면 적은 피해를 주지 않고 공격을 끊어야 한다.
        /// 일반이면 <see cref="Reduce"/>로 줄인 피해를 guarded로 준다.
        /// </summary>
        public ParryTier Judge(GameObject attacker)
        {
            if (!CanParry || CheckState() != ParryReject.None) return ParryTier.None;
            var window = Window;
            var tier = timing.Judge(Time.time, window.perfect, window.normal);
            if (tier == ParryTier.None) return tier;
            timing.Consume();
            if (tier == ParryTier.Perfect)
            {
                SuccessCount++;
                Raise(Parried, attacker);
            }
            else
            {
                GuardCount++;
                Raise(Guarded, attacker);
            }
            return tier;
        }

        /// <summary>일반 패링으로 막았을 때 받을 피해.</summary>
        public int Reduce(int damage) => ParryTiming.Reduce(damage, Reduction);

        ParryReject CheckState()
        {
            GameplayInputGate gate = combat.Gate;
            if (!health.IsAlive || !combat.isActiveAndEnabled || !combat.CombatAllowed || (gate != null && gate.IsBlocked)) return ParryReject.Blocked;
            // 맞은 직후는 경직과 무적이 겹친다. 이유는 무적으로 알린다.
            if (health.IsHitInvulnerable || health.IsDamageSuppressed) return ParryReject.Invulnerable;
            return combat.State != CombatAction.None ? ParryReject.Busy : ParryReject.None;
        }

        /// <summary>연출 쪽 예외가 전투 판정을 중간에 멈추지 않게 한다.</summary>
        void Raise<T>(Action<T> handler, T value)
        {
            try { handler?.Invoke(value); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
