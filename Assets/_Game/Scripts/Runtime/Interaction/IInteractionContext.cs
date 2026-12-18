namespace AlicesLastHope.Interaction
{
    /// <summary>
    /// 공통 상호작용을 챕터 진행 상태에 연결하는 선택적 공급자(5단계). <see cref="PlayerInteractor"/>는 이 인터페이스만 알고 챕터 디렉터를 직접 참조하지 않는다.
    /// 챕터 0은 <see cref="AlicesLastHope.GameFlow.Chapter0HudPresenter"/>가 구현한다.
    /// </summary>
    public interface IInteractionContext
    {
        /// <summary>지금 상호작용 안내를 보이고 입력을 받아도 되는지(게임플레이 시작, 재시작·로드 아님, HUD 활성 등).</summary>
        bool CanInteract { get; }
        /// <summary>최초 상호작용 튜토리얼 문구를 함께 보일지(최초 성공 전).</summary>
        bool ShowFirstUseTutorial { get; }
        /// <summary>대상이 상호작용을 수락한 뒤 호출된다(최초 튜토리얼 완료 처리). 거절에서는 호출되지 않는다.</summary>
        void NotifyInteractionSucceeded(Interactable target);
    }

    /// <summary>상호작용 공통 문구(5단계). 대상별 문구는 <see cref="Interactable.PromptText"/>에 둔다.</summary>
    public static class InteractionTexts
    {
        /// <summary>최초 상호작용 튜토리얼(기획 원문 토끼굴 안내 멘트, 챕터 0 명세 A-15).</summary>
        public const string FirstUseTutorial = "F키를 눌러 물체와 상호작용할 수 있습니다.";
    }
}
