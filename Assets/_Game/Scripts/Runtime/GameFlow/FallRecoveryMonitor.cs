using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    public enum FallRecoveryReason
    {
        None,
        /// <summary>발 높이가 killHeight 아래.</summary>
        BelowKillHeight,
        /// <summary>어떤 면에도 닿지 않은 공중이 freeFallRecoveryTime 이상.</summary>
        FreeFallTimeout,
        /// <summary>개발 도구·외부 요청.</summary>
        Manual,
    }

    /// <summary>
    /// 낙하 복구 판정(순수 C#, 프레임률 무관: 누적 시간만 쓴다).
    /// - 안전 위치 기록 조건: 걸을 수 있는 지면(IsGrounded)에 연속 stableGroundTime 이상. HasSupport(뿌리 사이 받쳐짐)는 지면이 아니므로 세지 않는다.
    /// - 복구 조건: 발 높이 &lt; killHeight, 또는 자유 낙하(접촉 없음) 시간 ≥ freeFallRecoveryTime. 단순히 IsGrounded가 false라는 이유로는 세지 않는다.
    /// - 자동 복구 중단 중에는 판정·기록을 하지 않고 두 타이머를 0으로 둔다. 중단이 풀리면 0부터 다시 센다(쌓인 공중 시간으로 즉시 복구하지 않음).
    /// </summary>
    public sealed class FallRecoveryMonitor
    {
        public float StableGroundTimer { get; private set; }
        public float FreeFallTimer { get; private set; }

        /// <summary>한 프레임 판정. 복구가 필요하면 그 이유를 돌려준다.</summary>
        public FallRecoveryReason Tick(FallRecoverySettings settings, float dt, float feetY, bool isGrounded, bool hasContact, bool suspended)
        {
            if (suspended)
            {
                ResetTimers();
                return FallRecoveryReason.None;
            }
            if (dt < 0f) dt = 0f;
            StableGroundTimer = isGrounded ? StableGroundTimer + dt : 0f;
            FreeFallTimer = hasContact || isGrounded ? 0f : FreeFallTimer + dt;

            if (feetY < settings.killHeight) return FallRecoveryReason.BelowKillHeight;
            if (settings.useFreeFallRecovery && FreeFallTimer >= settings.freeFallRecoveryTime) return FallRecoveryReason.FreeFallTimeout;
            return FallRecoveryReason.None;
        }

        /// <summary>안전 위치 후보를 검사해도 되는 상태인지(위치 자체의 검증은 따로 한다).</summary>
        public bool IsStableGround(FallRecoverySettings settings) => StableGroundTimer >= settings.stableGroundTime;

        public void ResetTimers()
        {
            StableGroundTimer = 0f;
            FreeFallTimer = 0f;
        }
    }

    /// <summary>최근 복구 지점 기록. 같은 지점으로 짧은 시간에 반복 복구하는지 판단한다(순수 C#, 할당 없음).</summary>
    public sealed class RecoveryHistory
    {
        const int Capacity = 8;
        readonly Vector3[] points = new Vector3[Capacity];
        readonly float[] times = new float[Capacity];
        int count;
        int next;

        public void Record(Vector3 point, float time)
        {
            points[next] = point;
            times[next] = time;
            next = (next + 1) % Capacity;
            if (count < Capacity) count++;
        }

        /// <summary>window s 안에 point 근처(distance m)로 복구한 횟수.</summary>
        public int CountRecent(Vector3 point, float now, float window, float distance)
        {
            int n = 0;
            float d2 = distance * distance;
            for (int i = 0; i < count; i++)
                if (now - times[i] <= window && (points[i] - point).sqrMagnitude <= d2) n++;
            return n;
        }

        public void Clear()
        {
            count = 0;
            next = 0;
        }
    }
}
