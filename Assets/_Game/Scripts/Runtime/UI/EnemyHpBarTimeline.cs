using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 잡몹 체력바의 표시 상태. 맞으면 빨강은 바로 줄고, 금색은 <see cref="EnemyHpBarStyle.trailHold"/>초 뒤부터 일정한 속도로 줄어든다.
    /// 금색이 남아 있는 동안 또 맞아도 멈추지 않고 계속 줄어든다. 피해 숫자는 이어서 맞는 동안 더해진다.
    /// 플레이어용 <see cref="HpBarAnimator"/>는 맞을 때마다 다시 멈추는 다른 규칙이라 따로 둔다.
    /// </summary>
    public sealed class EnemyHpBarTimeline
    {
        const float Epsilon = 0.0001f;

        float trail = 1f, trailTime, drainFrom, lastHit = float.NegativeInfinity;

        /// <summary>남은 체력 비율.</summary>
        public float Health { get; private set; } = 1f;
        public bool Dead { get; private set; }
        /// <summary>이어서 맞은 피해의 합.</summary>
        public int Damage { get; private set; }

        /// <summary>처음 상태(가득 참, 안 보임)로 되돌린다.</summary>
        public void Reset()
        {
            Health = trail = 1f;
            Dead = false;
            Damage = 0;
            lastHit = float.NegativeInfinity;
        }

        public void Hit(float ratio, int amount, bool killed, float now, EnemyHpBarStyle style)
        {
            ratio = Mathf.Clamp01(ratio);
            if (!NumberVisible(now, style)) Damage = 0;
            float shown = Trail(now, style);
            if (shown <= Health + Epsilon)
            {
                shown = Health;
                drainFrom = now + style.trailHold;
            }
            trail = Mathf.Max(shown, ratio);
            trailTime = now;
            Health = ratio;
            Damage += amount;
            Dead = killed;
            lastHit = now;
        }

        /// <summary>금색 부분의 오른쪽 끝 비율. 남은 체력보다 작아지지 않는다.</summary>
        public float Trail(float now, EnemyHpBarStyle style)
        {
            float elapsed = Mathf.Max(0f, now - Mathf.Max(trailTime, drainFrom));
            return Mathf.Max(Health, trail - elapsed * style.trailSpeed);
        }

        public bool Visible(float now, EnemyHpBarStyle style) => now - lastHit < (Dead ? style.deadVisibleTime : style.visibleTime);

        public bool NumberVisible(float now, EnemyHpBarStyle style) =>
            Visible(now, style) && (Dead || now - lastHit < style.numberTime);
    }
}
