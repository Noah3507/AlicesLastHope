namespace AlicesLastHope.Combat
{
    /// <summary>패링 층위. 일반은 피해가 줄고, 퍼펙트는 피해를 받지 않는다.</summary>
    public enum ParryTier { None, Normal, Perfect }

    /// <summary>패링 입력 시각 판정(순수 C#). 누른 시각을 기억해 두고, 피해를 주기 직전에 성공 구간 안인지 확인한다.</summary>
    public sealed class ParryTiming
    {
        float pressedAt = float.NegativeInfinity;
        float readyAt = float.NegativeInfinity;

        /// <summary>누름을 받는다. 대기 중이면 무시하고 false(대기 시간은 늘어나지 않는다).</summary>
        public bool TryPress(float now, float retryDelay)
        {
            if (now < readyAt) return false;
            pressedAt = now;
            readyAt = now + retryDelay;
            return true;
        }

        public bool IsOpen(float now, float window) => now >= pressedAt && now - pressedAt <= window;

        /// <summary>누른 뒤 지난 시간으로 층위를 정한다. perfectWindow 안이면 퍼펙트, normalWindow 안이면 일반이다. 둘 다 누른 때부터 잰다.</summary>
        public ParryTier Judge(float now, float perfectWindow, float normalWindow) =>
            IsOpen(now, perfectWindow) ? ParryTier.Perfect : IsOpen(now, normalWindow) ? ParryTier.Normal : ParryTier.None;

        /// <summary>일반 패링으로 줄어든 피해. 원래 피해가 있으면 적어도 1은 받는다.</summary>
        public static int Reduce(int damage, float reduction)
        {
            if (damage <= 0) return damage;
            int left = (int)System.Math.Round(damage * (1m - (decimal)reduction), System.MidpointRounding.AwayFromZero);
            return left < 1 ? 1 : left > damage ? damage : left;
        }

        /// <summary>성공 처리: 이 누름은 다시 쓸 수 없고, 다음 누름은 기다리지 않는다.</summary>
        public void Consume() => Clear();

        public void Clear()
        {
            pressedAt = float.NegativeInfinity;
            readyAt = float.NegativeInfinity;
        }
    }
}
