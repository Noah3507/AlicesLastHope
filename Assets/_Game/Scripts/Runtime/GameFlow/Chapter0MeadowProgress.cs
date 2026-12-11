namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 챕터 0 초원 스테이지 하나의 진행 상태(TD-03). 스테이지를 다시 시작하면 새 인스턴스로 바뀐다(DD-038: 오프닝 제외 초기화).
    /// 오프닝 시청 여부는 세션 상태(<see cref="GameSessionState"/>)라 여기 두지 않는다. 거인의 방 등 다른 스테이지는 자기 상태를 따로 둔다.
    /// 값은 해당 기능이 구현된 단계에서 켠다. 아직 없는 기능을 이유로 자동 완료시키지 않는다.
    /// </summary>
    public sealed class Chapter0MeadowProgress
    {
        /// <summary>이동 튜토리얼 종료(4단계, DD-036).</summary>
        public bool MoveTutorialDone { get; private set; }
        /// <summary>숲 진입 대사 출력(7단계, DD-037).</summary>
        public bool ForestLineDone { get; private set; }
        /// <summary>토끼굴 진입 성공(7단계, DD-034).</summary>
        public bool RabbitHoleEntered { get; private set; }
        /// <summary>현재 목표 식별자(표시 문구 아님, <see cref="Chapter0ObjectiveIds"/>). 처음은 없음.</summary>
        public string CurrentObjectiveId { get; private set; } = Chapter0ObjectiveIds.None;

        public void MarkMoveTutorialDone() => MoveTutorialDone = true;
        public void MarkForestLineDone() => ForestLineDone = true;
        public void MarkRabbitHoleEntered() => RabbitHoleEntered = true;
        public void SetObjective(string objectiveId) => CurrentObjectiveId = objectiveId ?? Chapter0ObjectiveIds.None;

        public override string ToString() =>
            $"moveTutorial={MoveTutorialDone} forestLine={ForestLineDone} rabbitHole={RabbitHoleEntered} objective={(string.IsNullOrEmpty(CurrentObjectiveId) ? "-" : CurrentObjectiveId)}";
    }

    /// <summary>챕터 0 목표 식별자. 표시 문구는 목표 UI 단계(4단계)에서 데이터로 둔다.</summary>
    public static class Chapter0ObjectiveIds
    {
        public const string None = "";
        /// <summary>"목표: 토끼를 쫒아가자"(원문 그대로, Q-049).</summary>
        public const string ChaseRabbit = "c0.chase_rabbit";
    }
}
