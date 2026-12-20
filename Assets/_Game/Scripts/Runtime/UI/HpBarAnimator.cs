using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 체력바 표시 상태(Step 12, DD-119): 실제 HP 비율(목표)과 별개로 화면에 그리는 체력·피해 잔상 비율을 시간으로 계산한다.
    /// 실제 HP·판정은 <see cref="AlicesLastHope.Combat.PlayerHealth"/>가 즉시 정하고, 이 클래스는 그리기만 맡는다(게임 로직은 읽지 않는다).
    /// 기본 UI 적용가이드: 피격 시 체력은 즉시 줄고 금색 잔상이 이전 위치에 <see cref="TrailHold"/>초 머문 뒤 <see cref="TrailShrink"/>초 동안 줄어든다,
    /// 회복은 <see cref="HealDuration"/>초 동안 채운다, 표시 비율 30% 이하는 위험 상태(1초 주기 깜빡임).
    /// 연속 피격은 남아 있는 잔상 중 높은 쪽에서 다시 머물고(잔상이 갑자기 짧아지거나 되돌아가지 않음), 회복 중 피격은 그 순간 표시값에서 바로 내려간다.
    /// </summary>
    public sealed class HpBarAnimator
    {
        public const float TrailHold = 0.5f;
        public const float TrailShrink = 0.3f;
        public const float HealDuration = 0.5f;
        public const float DangerRatio = 0.3f;
        public const float BlinkPeriod = 1f;
        /// <summary>깜빡임 최저 불투명도(미리보기 0.74±0.26 = 0.48~1.0).</summary>
        public const float BlinkMinAlpha = 0.48f;

        float target = 1f;
        float healFrom = 1f, healStart = float.NegativeInfinity;
        float trailFrom = 1f, trailStart = float.NegativeInfinity;

        public float Target => target;

        /// <summary>애니메이션 없이 바로 맞춘다(초기화·재시작·새 게임·숨김 뒤 복구). 잔상과 회복 진행을 지운다.</summary>
        public void SetImmediate(float ratio)
        {
            target = Mathf.Clamp01(ratio);
            healFrom = target;
            healStart = float.NegativeInfinity;
            trailFrom = target;
            trailStart = float.NegativeInfinity;
        }

        /// <summary>실제 HP 비율이 바뀌었다.</summary>
        public void SetTarget(float ratio, float now)
        {
            ratio = Mathf.Clamp01(ratio);
            if (Mathf.Approximately(ratio, target)) return;
            float shown = Displayed(now);
            float trail = Trail(now);
            if (ratio < shown)
            {
                // 피해: 체력은 즉시 내려가고, 잔상은 지금 보이는 것 중 높은 쪽에서 다시 머문다.
                trailFrom = Mathf.Max(trail, shown);
                trailStart = now;
                healFrom = ratio;
                healStart = float.NegativeInfinity;
            }
            else
            {
                // 회복(또는 회복 중 더 높은 목표): 지금 표시값에서 새 목표까지 채운다. 새 목표보다 높은 잔상은 그대로 줄어든다.
                healFrom = shown;
                healStart = now;
                if (trail <= ratio) { trailFrom = ratio; trailStart = float.NegativeInfinity; }
            }
            target = ratio;
        }

        /// <summary>화면에 그리는 현재 체력 비율.</summary>
        public float Displayed(float now)
        {
            if (healFrom >= target || float.IsNegativeInfinity(healStart)) return target;
            float k = Mathf.Clamp01((now - healStart) / HealDuration);
            return Mathf.Lerp(healFrom, target, k);
        }

        /// <summary>금색 잔상의 오른쪽 끝 비율(표시 체력 이상). 잔상이 없으면 표시 체력과 같다.</summary>
        public float Trail(float now)
        {
            float shown = Displayed(now);
            if (trailFrom <= target || float.IsNegativeInfinity(trailStart)) return shown;
            float k = Mathf.Clamp01((now - trailStart - TrailHold) / TrailShrink);
            return Mathf.Max(shown, Mathf.Lerp(trailFrom, target, k));
        }

        public bool HasTrail(float now) => Trail(now) > Displayed(now) + 0.0001f;
        public bool Animating(float now) => HasTrail(now) || Displayed(now) < target - 0.0001f;

        /// <summary>표시 비율 30% 이하(위험 프레임).</summary>
        public bool IsDanger(float now) => Displayed(now) <= DangerRatio + 0.0001f;

        /// <summary>위험 상태 프레임 불투명도(1초 주기, 미리보기 공식 0.74+0.26·cos). 위험이 아니면 1.</summary>
        public float FrameAlpha(float now)
        {
            if (!IsDanger(now)) return 1f;
            float mid = (1f + BlinkMinAlpha) * 0.5f, amp = (1f - BlinkMinAlpha) * 0.5f;
            return mid + amp * Mathf.Cos(now * 2f * Mathf.PI / BlinkPeriod);
        }
    }
}
