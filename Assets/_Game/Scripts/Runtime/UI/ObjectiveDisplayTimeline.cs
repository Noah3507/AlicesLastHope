using UnityEngine;

namespace AlicesLastHope.UI
{
    public enum ObjectiveDisplayState
    {
        Hidden,
        FadeIn,
        Visible,
        FadeOut,
    }

    /// <summary>
    /// 목표 표시의 시간·알파 상태(4단계). MonoBehaviour와 입력에 의존하지 않는 순수 계산이라 EditMode에서 시험한다.
    /// 표시 한 번의 총 시간은 마지막 유효 표시 요청(<see cref="Show"/>)부터 FadeIn + Hold + FadeOut으로 고정한다.
    /// - 페이드 인 중 다시 요청: 현재 알파에서 이어서 올라간다.
    /// - 유지 중 다시 요청: 알파 1 그대로(깜빡임 없음), 남은 시간만 처음으로 되돌린다.
    /// - 페이드 아웃 중 다시 요청: 현재 알파에서 다시 올라간다. 다시 올라가는 시간은 총 시간 안에 포함된다(총 시간을 늘리지 않음).
    /// 시간은 프레임 수가 아니라 경과 초로 계산하며, 한 프레임에 큰 dt가 들어와도 남은 시간 기준으로 바로 맞는 상태가 된다.
    /// </summary>
    public sealed class ObjectiveDisplayTimeline
    {
        float fadeIn, hold, fadeOut;

        public ObjectiveDisplayTimeline(float fadeInSeconds, float holdSeconds, float fadeOutSeconds) =>
            Configure(fadeInSeconds, holdSeconds, fadeOutSeconds);

        /// <summary>남은 표시 시간 s. 숨김이면 0.</summary>
        public float Remaining { get; private set; }
        public float Alpha { get; private set; }
        public float TotalSeconds => fadeIn + hold + fadeOut;
        public bool IsShowing => Remaining > 0f;

        public ObjectiveDisplayState State
        {
            get
            {
                if (Remaining <= 0f) return ObjectiveDisplayState.Hidden;
                if (Remaining <= fadeOut && Alpha < 1f) return ObjectiveDisplayState.FadeOut;
                return Alpha >= 1f ? ObjectiveDisplayState.Visible : ObjectiveDisplayState.FadeIn;
            }
        }

        public void Configure(float fadeInSeconds, float holdSeconds, float fadeOutSeconds)
        {
            fadeIn = Mathf.Max(0f, fadeInSeconds);
            hold = Mathf.Max(0f, holdSeconds);
            fadeOut = Mathf.Max(0f, fadeOutSeconds);
        }

        /// <summary>표시를 (다시) 시작한다. 총 시간은 지금부터 다시 센다. 현재 알파는 유지한다.</summary>
        public void Show()
        {
            Remaining = TotalSeconds;
            if (Remaining <= 0f) { Hide(); return; }
            if (fadeIn <= 0f) Alpha = 1f;
        }

        /// <summary>즉시 숨긴다(입력 제한 시작·재시작 등).</summary>
        public void Hide()
        {
            Remaining = 0f;
            Alpha = 0f;
        }

        /// <summary>dt초 진행한다. 음수·NaN은 0으로 본다.</summary>
        public void Tick(float dt)
        {
            if (Remaining <= 0f) return;
            if (!(dt > 0f)) dt = 0f;
            Remaining -= dt;
            if (Remaining <= 0f) { Hide(); return; }
            float rising = fadeIn <= 0f ? 1f : Mathf.Min(1f, Alpha + dt / fadeIn);
            // 마지막 fadeOut초에는 남은 시간 비율이 상한이다. 페이드 인 중에 이 구간에 들어오면 둘 중 작은 값.
            float cap = fadeOut <= 0f ? 1f : Mathf.Clamp01(Remaining / fadeOut);
            Alpha = Mathf.Min(rising, cap);
        }
    }
}
