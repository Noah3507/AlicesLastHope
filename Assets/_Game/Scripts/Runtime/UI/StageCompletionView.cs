using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 탈출 연출용 흰 화면과 임시 완료 화면(7-2, U-9). 다음 스테이지가 없어 "챕터 0 완료 → Enter로 초원부터 새 게임"을 보여 준다.
    /// 흰 화면은 대사보다 아래(GameHud 캔버스 아래), 완료 화면은 모든 HUD 위에 그린다. 문구는 실행 중에 채운다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageCompletionView : MonoBehaviour
    {
        public const string TitleText = "챕터 0 완료";
        public const string BodyText = "거인의 방을 탈출했습니다. 다음 스테이지는 준비 중입니다.";
        public const string PromptText = "Enter 키를 누르면 초원에서 새 게임을 시작합니다.";
        public const string LoadingText = "불러오는 중…";

        [SerializeField] CanvasGroup whiteGroup;
        [SerializeField] CanvasGroup completionGroup;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text bodyText;
        [SerializeField] TMP_Text promptText;

        public float WhiteAlpha => whiteGroup != null ? whiteGroup.alpha : 0f;
        public bool CompletionVisible => completionGroup != null && completionGroup.alpha > 0f;
        public string Prompt => promptText != null ? promptText.text : string.Empty;
        public TMP_Text TitleLabel => titleText;
        public TMP_Text BodyLabel => bodyText;
        public TMP_Text PromptLabel => promptText;

        internal void Configure(CanvasGroup white, CanvasGroup completion, TMP_Text title, TMP_Text body, TMP_Text prompt)
        {
            whiteGroup = white;
            completionGroup = completion;
            titleText = title;
            bodyText = body;
            promptText = prompt;
        }

        void Awake()
        {
            SetWhite(0f);
            HideCompletion();
        }

        public void SetWhite(float alpha)
        {
            if (whiteGroup != null) whiteGroup.alpha = Mathf.Clamp01(alpha);
        }

        public void ShowCompletion()
        {
            if (titleText != null) titleText.text = TitleText;
            if (bodyText != null) bodyText.text = BodyText;
            if (promptText != null) promptText.text = PromptText;
            if (completionGroup != null) completionGroup.alpha = 1f;
        }

        public void ShowLoading()
        {
            if (promptText != null) promptText.text = LoadingText;
        }

        public void HideCompletion()
        {
            if (completionGroup != null) completionGroup.alpha = 0f;
        }
    }
}
