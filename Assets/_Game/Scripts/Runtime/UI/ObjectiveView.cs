using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 화면 상단 중앙 목표 안내. 표시만 맡는다: 시간·입력·진행 판단은 Chapter0HudPresenter가 한다.
    /// <see cref="official"/>이 연결되면 정식 UI에 그리고(Step 18-1, DD-168) 이전 양피지 그림은 숨긴다. 없으면 이전 그림을 쓴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObjectiveView : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text hintText;
        [Tooltip("정식 UI(씬에서 연결).")]
        [SerializeField] OfficialUi official;
        float officialAlpha;

        public OfficialUi Official => official;
        public float Alpha => official != null ? officialAlpha : group != null ? group.alpha : 0f;
        public string Text => official != null ? logicalText : titleText != null ? (captured ? logicalText : titleText.text) : string.Empty;
        public string HintText => hintText != null ? hintText.text : string.Empty;
        public TMP_Text TitleLabel => titleText;
        public TMP_Text HintLabel => hintText;

        [Header("긴 목표 문구 맞춤 (7-2 사용자 검수)")]
        [Tooltip("양피지 안 글자 폭 한계(px, 기준 해상도). 왼쪽 밀랍 봉인·오른쪽 테두리 장식과 겹치지 않는 폭.")]
        [SerializeField, Min(1f)] float safeWidth = 500f;
        [Tooltip("한 줄 유지를 위해 줄일 수 있는 최소 글자 크기. 이보다 작아져야 하면 두 줄로 나눈다.")]
        [SerializeField, Min(1f)] float minSingleLineFontSize = 30f;
        [Tooltip("두 줄 표시 글자 크기(넘치면 최소값까지 1씩 줄인다).")]
        [SerializeField, Min(1f)] float twoLineFontSize = 28f;
        [SerializeField, Min(1f)] float minTwoLineFontSize = 24f;
        [Tooltip("두 줄 표시 때 제목 칸 높이(px). 가운데는 한 줄일 때와 같다.")]
        [SerializeField, Min(1f)] float twoLineTitleHeight = 82f;
        [Tooltip("두 줄 표시 때 '다시 확인' 안내를 내리는 거리(px). 양피지 안쪽 테두리선 안에 남는다.")]
        [SerializeField] float twoLineHintDrop = 21f;

        public enum TitleLayout { SingleLine, SingleLineShrunk, TwoLines }

        /// <summary>현재 목표 문구 배치(진단·검증용).</summary>
        public TitleLayout Layout { get; private set; }
        public float SafeWidth => safeWidth;

        string logicalText = string.Empty;
        bool captured;
        float baseFontSize;
        Vector2 baseTitleSize;
        Vector2 baseHintPosition;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
        }

        public void SetText(string text)
        {
            text ??= string.Empty;
            if (official != null)
            {
                logicalText = text;
                official.SetObjective(text);
                return;
            }
            if (titleText == null || (text == logicalText && captured)) return;
            logicalText = text;
            FitTitle();
        }

        void Capture()
        {
            if (captured || titleText == null) return;
            baseFontSize = titleText.fontSize;
            baseTitleSize = titleText.rectTransform.sizeDelta;
            if (hintText != null) baseHintPosition = hintText.rectTransform.anchoredPosition;
            captured = true;
        }

        /// <summary>
        /// 목표 문구를 양피지 안전 영역에 맞춘다: 한 줄에 들어가면 기존 배치(4단계 승인 배치) 그대로,
        /// 조금 넘치면 최소 크기까지 줄여 한 줄, 그래도 넘치면 가운데에 가까운 띄어쓰기에서 두 줄로 나누고 안내를 조금 내린다.
        /// 표시 문구(<see cref="Text"/>)는 줄바꿈 없는 원래 문구다.
        /// </summary>
        void FitTitle()
        {
            Capture();
            var rt = titleText.rectTransform;
            float width = Mathf.Min(baseTitleSize.x, safeWidth);
            rt.sizeDelta = baseTitleSize; // 들어가는 문구는 기존 칸 그대로(가운데 정렬이라 판정만 안전 폭으로 한다)
            if (hintText != null) hintText.rectTransform.anchoredPosition = baseHintPosition;
            titleText.textWrappingMode = TextWrappingModes.NoWrap;
            titleText.overflowMode = TextOverflowModes.Overflow;
            titleText.fontSize = baseFontSize;
            titleText.text = logicalText;
            Layout = TitleLayout.SingleLine;
            if (logicalText.Length == 0 || PreferredWidth(logicalText) <= width) return;

            for (float size = Mathf.Floor(baseFontSize) - 1f; size >= minSingleLineFontSize; size -= 1f)
            {
                titleText.fontSize = size;
                if (PreferredWidth(logicalText) <= width)
                {
                    rt.sizeDelta = new Vector2(width, baseTitleSize.y);
                    Layout = TitleLayout.SingleLineShrunk;
                    return;
                }
            }

            string split = SplitBalanced(logicalText);
            // 띄어쓰기가 없으면(현재 등록 문구에는 없음) 글자 크기 반복을 건너뛰고 마지막 단계(칸 안 자동 줄바꿈)로 간다.
            titleText.text = split;
            rt.sizeDelta = new Vector2(width, twoLineTitleHeight);
            if (hintText != null) hintText.rectTransform.anchoredPosition = baseHintPosition + Vector2.down * twoLineHintDrop;
            Layout = TitleLayout.TwoLines;
            for (float size = twoLineFontSize; size >= minTwoLineFontSize && split.IndexOf('\n') >= 0; size -= 1f)
            {
                titleText.fontSize = size;
                var pref = titleText.GetPreferredValues(split, float.PositiveInfinity, float.PositiveInfinity);
                if (pref.x <= width && pref.y <= twoLineTitleHeight) return;
            }
            titleText.fontSize = minTwoLineFontSize;
            // 최소 크기에서도 넘치는 문구(현재 등록 문구에는 없음)는 영역 안에서 자동 줄바꿈하고 넘치는 끝을 말줄임한다.
            titleText.textWrappingMode = TextWrappingModes.Normal;
            titleText.overflowMode = TextOverflowModes.Ellipsis;
        }

        float PreferredWidth(string s) => titleText.GetPreferredValues(s, float.PositiveInfinity, float.PositiveInfinity).x;

        /// <summary>가운데에 가장 가까운 띄어쓰기에서 두 줄로 나눈다("목표:" 바로 뒤에서는 나누지 않는다). 띄어쓰기가 없으면 그대로.</summary>
        internal static string SplitBalanced(string s)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            int prefix = s.IndexOf(':');
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != ' ' || i <= prefix + 1) continue;
                float score = Mathf.Abs(i - s.Length * 0.5f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best < 0 ? s : s.Substring(0, best) + "\n" + s.Substring(best + 1);
        }

        public void SetHint(string text)
        {
            if (hintText != null && hintText.text != text) hintText.text = text ?? string.Empty;
        }

        public void SetAlpha(float alpha)
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            alpha = Mathf.Clamp01(alpha);
            if (official != null)
            {
                officialAlpha = alpha;
                official.SetObjectiveAlpha(alpha);
                alpha = 0f;
            }
            if (group != null) group.alpha = alpha;
        }
    }
}
