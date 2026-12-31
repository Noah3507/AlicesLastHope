using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 피해 요청 결과(Step 9 공통 피해 계약, Docs/Systems/PlayerCombat.md "피해 계약").
    /// Applied와 Killed만 HP를 바꾼다. 나머지는 아무 상태도 바꾸지 않는다(무적 시간·경직·넉백 시작 없음).
    /// </summary>
    public enum DamageResult
    {
        /// <summary>피해를 적용했고 대상이 살아 있다.</summary>
        Applied,
        /// <summary>피해를 적용했고 이번 피해로 대상이 사망했다.</summary>
        Killed,
        /// <summary>대상이 무적(피격 무적·회피 무적 등)이라 무시했다.</summary>
        IgnoredInvulnerable,
        /// <summary>대상이 이미 사망해 무시했다.</summary>
        IgnoredDead,
        /// <summary>대상 컴포넌트가 꺼져 있거나 피해를 받지 않는 상태(정책상 억제)라 무시했다.</summary>
        IgnoredDisabled,
        /// <summary>같은 공격자의 같은 공격 회차가 이미 처리돼 무시했다.</summary>
        IgnoredDuplicate,
        /// <summary>피해량이 0 이하 등 잘못된 입력이라 무시했다.</summary>
        Invalid,
    }

    /// <summary>
    /// 피해 한 건. 값 형식이며 수신자가 복사해 쓴다.
    /// <list type="bullet">
    /// <item><see cref="amount"/>: 양의 정수 피해량. 0 이하는 <see cref="DamageResult.Invalid"/>.</item>
    /// <item><see cref="source"/>: 공격자(없으면 null). 중복 판정 키의 한쪽이다.</item>
    /// <item><see cref="origin"/>: 넉백 방향 기준점(공격자 발 위치 등, 월드). 수신자에서 수평으로 멀어지는 방향이 넉백 방향이다.</item>
    /// <item><see cref="attackId"/>: 공격 회차 식별자. 휘두르기·브레스 한 번마다 <see cref="AttackIds.Next"/>로 새로 받는다. 0은 "회차 없음"(중복 판정 안 함).</item>
    /// <item><see cref="knockbackDistance"/>: 넉백 거리 m. 음수면 수신자 기본값, 0이면 넉백 없음. 적은 자기 배율을 곱하고, 음수면 밀리지 않는다.</item>
    /// <item><see cref="knockbackDuration"/>: 적 넉백 시간 s. 플레이어는 자기 조정 데이터의 시간을 쓴다.</item>
    /// <item><see cref="guarded"/>: 막아 낸 피해. 참이면 HP만 줄고 플레이어의 경직·넉백·행동 취소가 없다. 기본은 거짓이다.</item>
    /// </list>
    /// </summary>
    public readonly struct DamageInfo
    {
        public readonly int amount;
        public readonly GameObject source;
        public readonly Vector3 origin;
        public readonly int attackId;
        public readonly float knockbackDistance;
        public readonly float knockbackDuration;
        public readonly bool guarded;

        public DamageInfo(int amount, GameObject source, Vector3 origin, int attackId, float knockbackDistance = -1f, float knockbackDuration = 0.15f, bool guarded = false)
        {
            this.amount = amount;
            this.source = source;
            this.origin = origin;
            this.attackId = attackId;
            this.knockbackDistance = knockbackDistance;
            this.knockbackDuration = knockbackDuration;
            this.guarded = guarded;
        }

        public override string ToString() => $"damage {amount} from {(source != null ? source.name : "none")} attack #{attackId}";
    }

    /// <summary>피해를 받을 수 있는 대상. 콜라이더가 여러 개여도 소유자 하나가 한 번만 맞는다(공격자는 소유자 단위로 묶는다).</summary>
    public interface IDamageable
    {
        DamageResult TryApplyDamage(in DamageInfo info);
        bool IsAlive { get; }
        /// <summary>조준·디버그 표시 기준점(월드). 판정 자체는 콜라이더 가장 가까운 점을 쓴다.</summary>
        Vector3 AimPoint { get; }
    }

    /// <summary>공격 회차 식별자 발급. 실행 중 전역으로 증가하므로 공격자·회차가 달라도 겹치지 않는다(int 범위를 넘기 전에 1로 돌아간다).</summary>
    public static class AttackIds
    {
        static int last;

        public static int Next()
        {
            last = last == int.MaxValue ? 1 : last + 1;
            return last;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch() => last = 0;
    }

    /// <summary>
    /// 수신자 쪽 중복 판정: (공격자, 공격 회차) 쌍을 최근 몇 개만 기억한다. 같은 회차는 한 번만 처리된다.
    /// 다른 공격자의 같은 번호, 같은 공격자의 다른 회차는 서로 다른 공격이다. 순수 C#, GC 할당 없음(용량 고정).
    /// </summary>
    public sealed class RecentAttackSet
    {
        readonly int[] sources;
        readonly int[] ids;
        int next;

        public RecentAttackSet(int capacity = 16)
        {
            sources = new int[Mathf.Max(1, capacity)];
            ids = new int[sources.Length];
        }

        /// <summary>아직 처리하지 않은 회차인지(기록하지 않는다). attackId 0은 항상 true.</summary>
        public bool CanRegister(GameObject source, int attackId)
        {
            if (attackId == 0) return true;
            int sourceId = source != null ? source.GetInstanceID() : 0;
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == attackId && sources[i] == sourceId) return false;
            return true;
        }

        /// <summary>처음 보는 회차면 기록하고 true. 이미 처리한 회차면 false. attackId 0은 항상 true(기록 안 함).</summary>
        public bool TryRegister(GameObject source, int attackId)
        {
            if (attackId == 0) return true;
            if (!CanRegister(source, attackId)) return false;
            int sourceId = source != null ? source.GetInstanceID() : 0;
            sources[next] = sourceId;
            ids[next] = attackId;
            next = (next + 1) % ids.Length;
            return true;
        }

        public void Clear()
        {
            System.Array.Clear(sources, 0, sources.Length);
            System.Array.Clear(ids, 0, ids.Length);
            next = 0;
        }
    }

    /// <summary>콜라이더에서 피해 수신자(소유자)를 찾는다.</summary>
    public static class DamageTargets
    {
        public static IDamageable Find(Collider c) => c != null ? c.GetComponentInParent<IDamageable>() : null;

    }
}
