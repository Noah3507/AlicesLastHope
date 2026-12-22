using System;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 플레이어 HP의 단일 소유자(요청서 5·11장). 정수 0~최대, 피해·회복 시도, 생존/사망, 결과 이벤트.
    /// 피격 무적(1초)은 여기서 독립적으로 관리하고, 행동 무적(회피)은 <see cref="PlayerCombat"/>에 묻는다(둘은 OR).
    /// 피격 경직·넉백·행동 취소는 PlayerCombat이 <see cref="Damaged"/>를 받아 처리한다.
    /// <para>
    /// 결과 판정 순서: 0 이하 피해 Invalid → 사망 IgnoredDead → 꺼짐·피해 억제 IgnoredDisabled → 같은 공격 회차 IgnoredDuplicate → 같은 프레임 두 번째·무적 IgnoredInvulnerable.
    /// Applied/Killed만 상태를 바꾼다. 이벤트는 상태를 먼저 바꾼 뒤 보내므로, 처리기 안에서 다시 피해를 요청해도 무적·사망으로 거부된다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHealth : MonoBehaviour, IDamageable, IHealTarget
    {
        [SerializeField] PlayerCombatTuning tuning;

        HealthModel model;
        PlayerCombat combat;
        readonly OwnerSet suppressions = new();
        bool raising;

        /// <summary>유효 비치명 피해(Applied). 상태는 이미 바뀌어 있다.</summary>
        public event Action<DamageInfo> Damaged;
        /// <summary>이번 피해로 사망(Killed) 또는 개발용 즉사. 한 번만 발생한다(재시작으로 되살린 뒤 다시 가능).</summary>
        public event Action<DamageInfo> Died;
        /// <summary>실제 회복량(0이면 발생하지 않음).</summary>
        public event Action<int> Healed;
        /// <summary>HP가 바뀔 때(피해·회복·재설정).</summary>
        public event Action<int> HealthChanged;
        /// <summary><see cref="ResetFull"/>로 처음 상태가 됐을 때.</summary>
        public event Action Restored;

        public PlayerCombatTuning Tuning => tuning;
        public int Current => Model.Current;
        public int Max => Model.Max;
        public bool IsAlive => Model.IsAlive;
        public Vector3 AimPoint => transform.position + Vector3.up * 0.9f;
        public bool IsHitInvulnerable => Model.IsHitInvulnerable(Time.time);
        public float HitInvulnerableRemaining => Model.HitInvulnerableRemaining(Time.time);
        public bool IsDodgeInvulnerable => Combat != null && Combat.IsDodgeInvulnerable;
        /// <summary>지금 피해를 받지 않는지(피격 무적 OR 회피 무적).</summary>
        public bool IsInvulnerable => IsHitInvulnerable || IsDodgeInvulnerable;
        public bool IsDamageSuppressed
        {
            get
            {
                if (suppressions.Count == 0) return false;
                suppressions.PruneDestroyed();
                return suppressions.IsActive;
            }
        }
        public DamageResult LastResult { get; private set; } = DamageResult.Invalid;
        public int AppliedCount { get; private set; }

        HealthModel Model => model ??= new HealthModel(tuning != null ? tuning.maxHealth : 100);
        PlayerCombat Combat => combat != null ? combat : (combat = GetComponent<PlayerCombat>());

        void Awake() => model ??= new HealthModel(tuning != null ? tuning.maxHealth : 100);

        public void SetTuning(PlayerCombatTuning value)
        {
            tuning = value;
            Model.ResetFull(tuning != null ? tuning.maxHealth : 100);
        }

        /// <summary>
        /// owner 이름으로 피해를 받지 않게 한다(강제 컷씬·로딩 등 외부 연출이 필요할 때). 모든 UI 제한을 무적으로 보지 않도록 게이트와 분리했다(요청서 11.1).
        /// </summary>
        public bool SuppressDamage(object owner) => OwnerSet.IsAlive(owner) && suppressions.Add(owner);
        public bool ReleaseDamageSuppression(object owner) => suppressions.Remove(owner);

        public DamageResult TryApplyDamage(in DamageInfo info)
        {
            DamageResult result;
            if (info.amount <= 0) result = DamageResult.Invalid;
            else if (!Model.IsAlive) result = DamageResult.IgnoredDead;
            else if (!isActiveAndEnabled || IsDamageSuppressed) result = DamageResult.IgnoredDisabled;
            else
            {
                int before = Model.Current;
                result = Model.TryApplyDamage(info, Time.time, Time.frameCount, IsDodgeInvulnerable, tuning != null ? tuning.hitInvulnerability : 1f);
                if (result == DamageResult.Applied || result == DamageResult.Killed)
                {
                    AppliedCount++;
                    LastResult = result;
                    if (Model.Current != before) Raise(() => HealthChanged?.Invoke(Model.Current));
                    var copy = info;
                    if (result == DamageResult.Killed) Raise(() => Each(Died, copy, this));
                    else Raise(() => Each(Damaged, copy, this));
                    return result;
                }
            }
            LastResult = result;
            return result;
        }

        /// <summary>실제 회복량. 최대 초과·사망·0 이하·가득 참이면 0(후속 물약 사용 실패 시 수량을 줄이지 않는 데 쓴다).</summary>
        public int TryHeal(int amount)
        {
            if (!isActiveAndEnabled) return 0;
            int healed = Model.TryHeal(amount);
            if (healed > 0)
            {
                Raise(() => HealthChanged?.Invoke(Model.Current));
                Raise(() => Healed?.Invoke(healed));
            }
            return healed;
        }

        /// <summary>개발용 즉사. 무적과 무관하다. 이미 사망이면 false.</summary>
        public bool Kill(GameObject source = null)
        {
            if (!Model.Kill()) return false;
            LastResult = DamageResult.Killed;
            var info = new DamageInfo(Max, source, transform.position, 0, 0f);
            Raise(() => HealthChanged?.Invoke(0));
            Raise(() => Each(Died, info, this));
            return true;
        }

        /// <summary>최대 HP로 되살리고 피격 무적·공격 기록을 지운다(스테이지 재시작·개발 리셋).</summary>
        public void ResetFull()
        {
            Model.ResetFull(tuning != null ? tuning.maxHealth : 100);
            LastResult = DamageResult.Invalid;
            Raise(() => HealthChanged?.Invoke(Model.Current));
            Raise(() => Restored?.Invoke());
        }

        void Raise(Action a)
        {
            // 처리기 예외가 HP 상태나 다른 처리기를 망가뜨리지 않게 한다.
            bool outer = !raising;
            raising = true;
            try { a(); }
            catch (Exception e) { Debug.LogException(e, this); }
            finally { if (outer) raising = false; }
        }

        /// <summary>구독자마다 따로 호출해 한 처리기의 예외가 뒤의 처리기(예: PlayerCombat의 사망 처리)를 막지 않게 한다.</summary>
        static void Each<T>(Action<T> handlers, T arg, UnityEngine.Object context)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<T>)d)(arg); }
                catch (Exception e) { Debug.LogException(e, context); }
            }
        }
    }
}
