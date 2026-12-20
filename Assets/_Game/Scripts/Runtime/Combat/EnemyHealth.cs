using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 최소 적 HP(요청서 15.1): HP·피해 수신·생존/사망과 이벤트만. 적 AI·경직 행동·드롭은 후속 단계(Step 10/11)가 이벤트를 받아 처리한다.
    /// 콜라이더가 여러 개여도 이 컴포넌트(소유자) 하나가 한 번만 맞는다. 같은 공격 회차(공격자+ID)는 한 번만 처리한다.
    /// 피격 무적은 기본 0(1208 잡몹은 피격 경직만 있음). 리젠 없음(개발 더미의 시험용 복구는 <see cref="ResetFull"/>을 쓴다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyHealth : MonoBehaviour, IDamageable
    {
        [Tooltip("최대 HP. 1208 아기 인형·오뚝이 40.")]
        [SerializeField, Min(1)] int maxHealth = 40;
        [Tooltip("피격 뒤 무적 s(기본 0).")]
        [SerializeField, Min(0f)] float hitInvulnerability;
        [Tooltip("조준·디버그 기준점 높이 m(이 오브젝트 원점 기준).")]
        [SerializeField] float aimHeight = 0.6f;

        HealthModel model;

        public event Action<DamageInfo, DamageResult> Damaged;
        public event Action<DamageInfo> Died;
        public event Action Restored;

        HealthModel Model => model ??= new HealthModel(maxHealth);
        public int Current => Model.Current;
        public int Max => Model.Max;
        public bool IsAlive => Model.IsAlive;
        public Vector3 AimPoint => transform.position + Vector3.up * aimHeight;
        public DamageResult LastResult { get; private set; } = DamageResult.Invalid;
        public int AppliedCount { get; private set; }
        public DamageInfo LastInfo { get; private set; }

        public void Configure(int max, float invulnerability = 0f)
        {
            maxHealth = Mathf.Max(1, max);
            hitInvulnerability = Mathf.Max(0f, invulnerability);
            Model.ResetFull(maxHealth);
        }

        public DamageResult TryApplyDamage(in DamageInfo info)
        {
            DamageResult result;
            if (info.amount <= 0) result = DamageResult.Invalid;
            else if (!Model.IsAlive) result = DamageResult.IgnoredDead;
            else if (!isActiveAndEnabled) result = DamageResult.IgnoredDisabled;
            else result = Model.TryApplyDamage(info, Time.time, -1, false, hitInvulnerability);
            LastResult = result;
            if (result != DamageResult.Applied && result != DamageResult.Killed) return result;
            AppliedCount++;
            LastInfo = info;
            var copy = info;
            try { Damaged?.Invoke(copy, result); }
            catch (Exception e) { Debug.LogException(e, this); }
            if (result == DamageResult.Killed)
            {
                try { Died?.Invoke(copy); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
            return result;
        }

        public void ResetFull()
        {
            Model.ResetFull(maxHealth);
            LastResult = DamageResult.Invalid;
            Restored?.Invoke();
        }
    }
}
