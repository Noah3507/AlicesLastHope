using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 화면 상단 중앙 목표 안내(양피지 + 목표 문구 + 다시 확인 안내, 4단계). 표시만 맡는다: 시간·입력·진행 판단은 Chapter0HudPresenter가 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObjectiveView : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text hintText;

        public float Alpha => group != null ? group.alpha : 0f;
        public string Text => titleText != null ? titleText.text : string.Empty;
        public string HintText => hintText != null ? hintText.text : string.Empty;
        public TMP_Text TitleLabel => titleText;
        public TMP_Text HintLabel => hintText;

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
        }

        public void SetText(string text)
        {
            if (titleText != null && titleText.text != text) titleText.text = text ?? string.Empty;
        }

        public void SetHint(string text)
        {
            if (hintText != null && hintText.text != text) hintText.text = text ?? string.Empty;
        }

        public void SetAlpha(float alpha)
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group != null) group.alpha = Mathf.Clamp01(alpha);
        }
    }
}
