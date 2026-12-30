using AlicesLastHope.GameFlow;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 탈출 연출용 흰 화면과 완료 화면(7-2 U-9, Step 11 D9). 기본 문구는 거인의 방 임시 완료 화면이며, 마력숲은 문구를 주입한다.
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

        /// <summary>기본 문구(거인의 방 임시 완료 화면, 마력숲 로드 실패 대체 경로 D10)로 보인다.</summary>
        public void ShowCompletion() => ShowCompletion(TitleText, BodyText, PromptText);

        /// <summary>주입한 문구로 보인다(Step 11 마력숲 프로토타입 완료 화면 D9). null 항목은 기본 문구를 쓴다.</summary>
        public void ShowCompletion(string title, string body, string prompt)
        {
            LastPrompt = prompt ?? PromptText;
            if (titleText != null) titleText.text = title ?? TitleText;
            if (bodyText != null) bodyText.text = body ?? BodyText;
            if (promptText != null) promptText.text = LastPrompt;
            if (completionGroup != null) completionGroup.alpha = 1f;
        }

        /// <summary>마지막으로 보인 안내 문구(불러오기 실패 뒤 되돌릴 때 쓴다).</summary>
        public string LastPrompt { get; private set; } = PromptText;

        public void ShowLoading()
        {
            if (promptText != null) promptText.text = LoadingText;
        }

        public void HideCompletion()
        {
            if (completionGroup != null) completionGroup.alpha = 0f;
        }

        /// <summary>이 화면의 Enter 입력(이번 프레임). guard는 앞에서 눌러 둔 키를 거른다.</summary>
        public static bool EnterPressed(ref JumpReleaseGuard guard)
        {
            var k = Keyboard.current;
            bool held = k != null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed);
            bool down = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
            return guard.Filter(held, down);
        }
    }
}
