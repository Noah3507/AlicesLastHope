using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 대사 표시 전용(TD-05). 진행 여부는 정하지 않고 DialogueRunner가 부르는 대로 보여 준다. 디자인은 임시다(프리팹 교체).
    /// 본문은 전체 문장을 먼저 넣고 maxVisibleCharacters로 Typewriter를 표시한다(문자열을 매 프레임 자르지 않아 줄바꿈·크기가 흔들리지 않는다).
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

        bool lineIsManual;
        bool lineComplete;
        bool externallyHidden;

        public bool IsShown { get; private set; }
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
            UpdateMarker();
            ApplyVisibility();
        }

        public void SetVisibleCharacters(int count)
        {
            if (bodyText != null) bodyText.maxVisibleCharacters = Mathf.Max(0, count);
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
            if (advanceMarker != null) advanceMarker.SetActive(IsShown && lineIsManual && lineComplete);
        }

        void ApplyVisibility()
        {
            if (panel == null) return;
            bool visible = IsShown && !externallyHidden;
            panel.alpha = visible ? 1f : 0f;
            panel.interactable = false;
            panel.blocksRaycasts = false;
        }
    }
}
