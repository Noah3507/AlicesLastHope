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
    /// <para><see cref="official"/>이 연결되면 정식 UI의 F 안내와 안내 창(최초 상호작용)에 그리고(Step 18-1, DD-168) 이전 그림은 숨긴다.</para>
    /// <para>안전 여백 보정(사용자 검수 반영, 2026-12-19): 좁은 화면에서 긴 문구로 받침 오른쪽 끝이 화면 오른쪽 여백을 넘으면
    /// 그룹 전체(받침·키캡·문구·튜토리얼)를 넘친 만큼만 왼쪽으로 옮긴다. 넘치지 않으면 빌더 배치 그대로다.</para>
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
        [Tooltip("받침 오른쪽 끝과 화면 오른쪽 끝 사이의 최소 여백 px(캔버스 좌표).")]
        [SerializeField] float screenRightMargin = 40f;
        [Tooltip("정식 UI(씬에서 연결).")]
        [SerializeField] OfficialUi official;

        bool layoutCaptured;
        float backingLeft;
        float keyX, promptX, tutorialX;
        float lastRootWidth = float.NaN;

        public bool IsShown { get; private set; }
        /// <summary>마지막으로 보이게 한 문구(글자 컴포넌트와 무관, 숨기면 비움). 진단·테스트용.</summary>
        public string ShownPrompt { get; private set; } = string.Empty;
        /// <summary>마지막으로 보이게 한 튜토리얼 문구(없거나 숨기면 빈 문자열).</summary>
        public string ShownTutorial { get; private set; } = string.Empty;
        public string Prompt => promptText != null ? promptText.text : string.Empty;
        public string Tutorial => tutorialText != null && tutorialText.gameObject.activeSelf ? tutorialText.text : string.Empty;
        public bool TutorialShown => IsShown && tutorialText != null && tutorialText.gameObject.activeSelf;
        public float Alpha => official != null ? IsShown ? 1f : 0f : group != null ? group.alpha : 0f;
        public OfficialUi Official => official;
        public TMP_Text PromptLabel => promptText;
        public TMP_Text TutorialLabel => tutorialText;
        public Image KeyIcon => keyIcon;
        public RectTransform Backing => backing;
        /// <summary>안전 여백 보정으로 그룹을 왼쪽으로 옮긴 px(0이면 빌더 배치 그대로). 진단·테스트용.</summary>
        public float SafeShift { get; private set; }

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
            float rootWidth = RootWidth();
            if (IsShown && ShownPrompt == (prompt ?? string.Empty) && ShownTutorial == (showTutorial ? tutorial : string.Empty)
                && rootWidth == lastRootWidth) return; // 매 프레임 같은 안내(같은 화면 폭): 다시 재지 않음
            lastRootWidth = rootWidth;
            ShownPrompt = prompt ?? string.Empty;
            ShownTutorial = showTutorial ? tutorial : string.Empty;
            if (tutorialText != null)
            {
                if (showTutorial && tutorialText.text != tutorial) tutorialText.text = tutorial;
                if (tutorialText.gameObject.activeSelf != showTutorial) tutorialText.gameObject.SetActive(showTutorial);
            }
            if (official == null) FitBacking(showTutorial);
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
            if (official != null)
            {
                official.SetPrompt(visible ? ShownPrompt : null);
                official.SetInteractGuide(visible && ShownTutorial.Length > 0);
                visible = false; // 이전 그림은 숨긴다
            }
            if (group != null) group.alpha = visible ? 1f : 0f;
        }

        /// <summary>빌더가 둔 배치(보정 전)를 한 번 기억한다. 이후 보정은 이 값에서 계산한다.</summary>
        void CaptureLayout()
        {
            if (layoutCaptured) return;
            layoutCaptured = true;
            if (backing != null) backingLeft = backing.anchoredPosition.x - backing.pivot.x * backing.sizeDelta.x;
            if (keyIcon != null) keyX = keyIcon.rectTransform.anchoredPosition.x;
            if (promptText != null) promptX = promptText.rectTransform.anchoredPosition.x;
            if (tutorialText != null) tutorialX = tutorialText.rectTransform.anchoredPosition.x;
        }

        /// <summary>
        /// 받침 오른쪽 끝을 가장 긴 문구의 오른쪽 끝 + 여백까지 늘린다(문구가 키캡·받침 밖으로 나가지 않게).
        /// 그 끝이 화면 오른쪽 안전 여백을 넘으면 그룹 전체를 넘친 만큼 왼쪽으로 옮긴다(중앙 앵커 기준, 화면 폭의 절반까지만 사용).
        /// </summary>
        void FitBacking(bool showTutorial)
        {
            if (backing == null) return;
            CaptureLayout();
            float right = Mathf.Max(backingLeft, RightEdge(promptText, promptX));
            if (showTutorial) right = Mathf.Max(right, RightEdge(tutorialText, tutorialX));
            float width = Mathf.Max(0f, right + backingRightPadding - backingLeft);

            float rootWidth = RootWidth();
            float shift = 0f;
            if (rootWidth > 0f)
            {
                float limit = rootWidth * 0.5f - screenRightMargin;
                shift = Mathf.Clamp(backingLeft + width - limit, 0f, Mathf.Max(0f, backingLeft)); // 화면 중앙보다 왼쪽으로는 옮기지 않는다
            }
            SafeShift = shift;

            backing.sizeDelta = new Vector2(width, showTutorial ? backingHeightWithTutorial : backingHeightPromptOnly);
            backing.anchoredPosition = new Vector2(backingLeft - shift + backing.pivot.x * width, backing.anchoredPosition.y);
            SetX(keyIcon != null ? keyIcon.rectTransform : null, keyX - shift);
            SetX(promptText != null ? promptText.rectTransform : null, promptX - shift);
            SetX(tutorialText != null ? tutorialText.rectTransform : null, tutorialX - shift);
        }

        static void SetX(RectTransform rect, float x)
        {
            if (rect == null) return;
            var p = rect.anchoredPosition;
            if (p.x != x) rect.anchoredPosition = new Vector2(x, p.y);
        }

        /// <summary>안내 루트(캔버스 전체로 늘림)의 폭. 레이아웃 전이면 0.</summary>
        float RootWidth() => transform is RectTransform rt ? rt.rect.width : 0f;

        /// <summary>왼쪽 정렬 글자의 오른쪽 끝(보정 전 배치 기준, 같은 부모 좌표).</summary>
        static float RightEdge(TMP_Text text, float baseX)
        {
            if (text == null) return float.MinValue;
            var rect = text.rectTransform;
            float left = baseX - rect.pivot.x * rect.sizeDelta.x;
            return left + text.GetPreferredValues(text.text).x;
        }
    }
}
