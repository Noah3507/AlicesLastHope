using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 대사 표시 전용(TD-05). 진행 여부는 정하지 않고 DialogueRunner가 부르는 대로 보여 준다. 이전 대사창은 정식 UI가 없는 씬·테스트에서만 보인다.
    /// 본문은 전체 문장을 먼저 넣고 maxVisibleCharacters로 Typewriter를 표시한다(문자열을 매 프레임 자르지 않아 줄바꿈·크기가 흔들리지 않는다).
    /// <see cref="official"/>이 연결되면 정식 대사창에 그리고(Step 18-2, DD-179) 이전 대사창은 숨겨 둔다. 이때 이전 대사창의 글은 표시 상태 기록으로만 남는다.
    /// Rich Text를 끄므로 원문의 특수문자가 태그로 해석되지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DialogueView : MonoBehaviour
    {
        [SerializeField] CanvasGroup panel;
        [SerializeField] TMP_Text speakerText;
        [SerializeField] GameObject speakerRoot;
        [SerializeField] TMP_Text bodyText;
        [Tooltip("수동 줄의 문장이 완성되면 보이는 (SPACE) 표시.")]
        [SerializeField] GameObject advanceMarker;
        [Tooltip("SPACE 진행 안내 문구(줄 데이터의 showAdvanceHint, T-02).")]
        [SerializeField] GameObject advanceHint;

        [Tooltip("정식 UI(씬에서 연결). 연결되면 이전 대사창은 숨기고 정식 대사창에 그린다.")]
        [SerializeField] OfficialUi official;

        bool lineIsManual;
        bool lineComplete;
        bool externallyHidden;

        public bool IsShown { get; private set; }
        public OfficialUi Official => official;
        public TMP_Text BodyText => bodyText;
        public TMP_Text SpeakerText => speakerText;
        public bool AdvanceMarkerVisible => advanceMarker != null && advanceMarker.activeSelf;
        public bool AdvanceHintVisible => advanceHint != null && advanceHint.activeSelf;
        public int VisibleCharacters => bodyText != null ? bodyText.maxVisibleCharacters : 0;

        /// <summary>외부 연출이 대사 상태와 관계없이 화면에서 숨길 때 쓴다(예: 특정 전환 중). 대사 진행에는 영향이 없다.</summary>
        public bool ExternallyHidden
        {
            get => externallyHidden;
            set { externallyHidden = value; ApplyVisibility(); }
        }

        void Awake()
        {
            if (bodyText != null) bodyText.richText = false;
            if (speakerText != null) speakerText.richText = false;
            if (!IsShown) Hide();
        }

        public void ShowPanel()
        {
            if (!IsShown && official != null) official.ShowDialogue(string.Empty, string.Empty, false); // 앞 대사의 글이 비치지 않게
            IsShown = true;
            ApplyVisibility();
        }

        public void ShowLine(string speaker, string text, bool manual, bool showHint)
        {
            IsShown = true;
            lineIsManual = manual;
            lineComplete = false;
            bool hasSpeaker = !string.IsNullOrEmpty(speaker);
            if (speakerRoot != null) speakerRoot.SetActive(hasSpeaker);
            if (speakerText != null)
            {
                speakerText.richText = false;
                speakerText.text = hasSpeaker ? speaker : string.Empty;
            }
            if (bodyText != null)
            {
                bodyText.richText = false;
                bodyText.text = text ?? string.Empty;
                bodyText.maxVisibleCharacters = 0;
            }
            if (advanceHint != null) advanceHint.SetActive(showHint);
            ApplyVisibility();
            if (official != null) official.ShowDialogue(hasSpeaker ? speaker : string.Empty, text ?? string.Empty, showHint);
            UpdateMarker();
        }

        public void SetVisibleCharacters(int count)
        {
            if (bodyText != null) bodyText.maxVisibleCharacters = Mathf.Max(0, count);
            if (official != null) official.SetDialogueCharacters(count);
        }

        public void SetLineComplete(bool complete)
        {
            lineComplete = complete;
            UpdateMarker();
        }

        public void Hide()
        {
            IsShown = false;
            lineComplete = false;
            if (advanceMarker != null) advanceMarker.SetActive(false);
            if (advanceHint != null) advanceHint.SetActive(false);
            if (bodyText != null)
            {
                bodyText.text = string.Empty;
                bodyText.maxVisibleCharacters = 0;
            }
            if (speakerText != null) speakerText.text = string.Empty;
            ApplyVisibility();
        }

        void UpdateMarker()
        {
            // 자동 줄은 SPACE로 넘길 수 없으므로 (SPACE) 표시를 숨긴다(T-02).
            bool show = IsShown && lineIsManual && lineComplete;
            if (advanceMarker != null) advanceMarker.SetActive(show);
            if (official != null) official.SetDialogueNext(show);
        }

        void ApplyVisibility()
        {
            if (panel == null) return;
            bool visible = IsShown && !externallyHidden;
            if (official != null) official.SetDialogueVisible(visible, externallyHidden);
            panel.alpha = visible && official == null ? 1f : 0f;
            panel.interactable = false;
            panel.blocksRaycasts = false;
        }
    }
}
