using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 화면 중앙 약간 오른쪽·아래의 F키 상호작용 안내(5단계): F 키캡 + 대상별 문구(왼쪽 정렬) + 최초 상호작용 튜토리얼(작은 글씨).
    /// 표시만 맡는다: 대상 선택·입력은 <see cref="AlicesLastHope.Interaction.PlayerInteractor"/>가 한다. 페이드 없이 즉시 보이고 숨는다.
    /// 문구는 프리팹 TMP 글자에 넣지 않고 실행 중에 채운다(Editor에서 동적 폰트 에셋에 글리프가 생기지 않게, 4단계와 같음).
    /// 받침(반투명 검정, 임시 Q-075)은 문구 길이에 맞춰 폭을 늘린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InteractPromptView : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] Image keyIcon;
        [SerializeField] TMP_Text promptText;
        [SerializeField] TMP_Text tutorialText;
        [Tooltip("문구 길이에 맞춰 폭을 바꾸는 받침. 왼쪽 끝은 고정.")]
        [SerializeField] RectTransform backing;
        [Tooltip("받침 오른쪽 여백 px(1920×1080 기준).")]
        [SerializeField] float backingRightPadding = 20f;
        [Tooltip("튜토리얼 줄이 없을 때 받침 높이 px(위쪽 끝 고정).")]
        [SerializeField] float backingHeightPromptOnly = 70f;
        [Tooltip("튜토리얼 줄이 있을 때 받침 높이 px.")]
        [SerializeField] float backingHeightWithTutorial = 100f;

        float backingLeft = float.NaN;

        public bool IsShown { get; private set; }
        /// <summary>마지막으로 보이게 한 문구(글자 컴포넌트와 무관, 숨기면 비움). 진단·테스트용.</summary>
        public string ShownPrompt { get; private set; } = string.Empty;
        /// <summary>마지막으로 보이게 한 튜토리얼 문구(없거나 숨기면 빈 문자열).</summary>
        public string ShownTutorial { get; private set; } = string.Empty;
        public string Prompt => promptText != null ? promptText.text : string.Empty;
        public string Tutorial => tutorialText != null && tutorialText.gameObject.activeSelf ? tutorialText.text : string.Empty;
        public bool TutorialShown => IsShown && tutorialText != null && tutorialText.gameObject.activeSelf;
        public float Alpha => group != null ? group.alpha : 0f;
        public TMP_Text PromptLabel => promptText;
        public TMP_Text TutorialLabel => tutorialText;
        public Image KeyIcon => keyIcon;
        public RectTransform Backing => backing;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            Hide();
        }

        /// <summary>안내를 보인다. tutorial이 비어 있으면 튜토리얼 줄을 숨긴다.</summary>
        public void Show(string prompt, string tutorial)
        {
            if (promptText != null && promptText.text != prompt) promptText.text = prompt ?? string.Empty;
            bool showTutorial = !string.IsNullOrEmpty(tutorial);
            if (IsShown && ShownPrompt == (prompt ?? string.Empty) && ShownTutorial == (showTutorial ? tutorial : string.Empty)) return; // 매 프레임 같은 안내: 다시 재지 않음
            ShownPrompt = prompt ?? string.Empty;
            ShownTutorial = showTutorial ? tutorial : string.Empty;
            if (tutorialText != null)
            {
                if (showTutorial && tutorialText.text != tutorial) tutorialText.text = tutorial;
                if (tutorialText.gameObject.activeSelf != showTutorial) tutorialText.gameObject.SetActive(showTutorial);
            }
            FitBacking(showTutorial);
            SetVisible(true);
        }

        public void Hide()
        {
            ShownPrompt = string.Empty;
            ShownTutorial = string.Empty;
            SetVisible(false);
        }

        void SetVisible(bool visible)
        {
            IsShown = visible;
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group != null) group.alpha = visible ? 1f : 0f;
        }

        /// <summary>받침 오른쪽 끝을 가장 긴 문구의 오른쪽 끝 + 여백까지 늘린다(문구가 키캡·받침 밖으로 나가지 않게).</summary>
        void FitBacking(bool showTutorial)
        {
            if (backing == null) return;
            if (float.IsNaN(backingLeft)) backingLeft = backing.anchoredPosition.x - backing.pivot.x * backing.sizeDelta.x;
            float right = Mathf.Max(backingLeft, RightEdge(promptText));
            if (showTutorial) right = Mathf.Max(right, RightEdge(tutorialText));
            float width = Mathf.Max(0f, right + backingRightPadding - backingLeft);
            backing.sizeDelta = new Vector2(width, showTutorial ? backingHeightWithTutorial : backingHeightPromptOnly);
            backing.anchoredPosition = new Vector2(backingLeft + backing.pivot.x * width, backing.anchoredPosition.y);
        }

        /// <summary>왼쪽 정렬 글자의 오른쪽 끝(같은 부모 좌표, 피벗 x = 0 기준).</summary>
        static float RightEdge(TMP_Text text)
        {
            if (text == null) return float.MinValue;
            var rect = text.rectTransform;
            float left = rect.anchoredPosition.x - rect.pivot.x * rect.sizeDelta.x;
            return left + text.GetPreferredValues(text.text).x;
        }
    }
}
