using System;
using System.Collections.Generic;
using UnityEngine;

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
        /// <summary>최초 상호작용 성공(5단계, DD-062). 성공 전까지 상호작용 안내와 함께 튜토리얼 문구를 보인다. 거절된 요청은 완료하지 않는다.</summary>
        public bool InteractTutorialDone { get; private set; }
        /// <summary>숲 진입 대사 출력(7단계, DD-037).</summary>
        public bool ForestLineDone { get; private set; }
        /// <summary>토끼굴 진입 성공(7단계, DD-034).</summary>
        public bool RabbitHoleEntered { get; private set; }
        /// <summary>현재 목표 식별자(표시 문구 아님, <see cref="Chapter0ObjectiveIds"/>). 처음은 없음.</summary>
        public string CurrentObjectiveId { get; private set; } = Chapter0ObjectiveIds.None;

        /// <summary>
        /// 현재 목표가 실제로 바뀌었을 때만 발생한다(같은 값 다시 설정은 무시, 4단계). 인자는 새 목표 식별자.
        /// UI는 이 알림으로 새 목표를 표시한다. 구독자 예외는 다른 구독자와 상태 변경에 영향을 주지 않는다.
        /// </summary>
        public event Action<string> ObjectiveChanged;
        /// <summary>이동 튜토리얼이 처음 완료될 때 한 번만 발생한다(4단계).</summary>
        public event Action MoveTutorialCompleted;

        public void MarkMoveTutorialDone()
        {
            if (MoveTutorialDone) return;
            MoveTutorialDone = true;
            Raise(MoveTutorialCompleted);
        }

        public void MarkInteractTutorialDone() => InteractTutorialDone = true;
        public void MarkForestLineDone() => ForestLineDone = true;
        public void MarkRabbitHoleEntered() => RabbitHoleEntered = true;

        public void SetObjective(string objectiveId)
        {
            var id = objectiveId ?? Chapter0ObjectiveIds.None;
            if (id == CurrentObjectiveId) return;
            CurrentObjectiveId = id;
            var handlers = ObjectiveChanged;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<string>)d)(id); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        static void Raise(Action handlers)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        public override string ToString() =>
            $"moveTutorial={MoveTutorialDone} interactTutorial={InteractTutorialDone} forestLine={ForestLineDone} rabbitHole={RabbitHoleEntered} objective={(string.IsNullOrEmpty(CurrentObjectiveId) ? "-" : CurrentObjectiveId)}";
    }

    /// <summary>챕터 0 목표 식별자. 표시 문구는 <see cref="Chapter0ObjectiveTexts"/>에 따로 둔다(식별자와 문구 분리).</summary>
    public static class Chapter0ObjectiveIds
    {
        public const string None = "";
        /// <summary>"목표: 토끼를 쫓아가자"(맞춤법 수정 승인 DD-047).</summary>
        public const string ChaseRabbit = "c0.chase_rabbit";
        /// <summary>거인의 방 첫 목표 "목표: 문을 열어 밖으로 나가자"(7단계, Chapter0_Spec 8장 원문).</summary>
        public const string GiantRoomOpenDoor = "c0.gr.open_door";
        // 7-2 거인의 방 목표(GiantRoomProgress.DeriveObjective). 문구는 최신 기획 + Appendix A 표기 교정(U-3, U-13).
        public const string GiantRoomFindWay = "c0.gr.find_way";
        public const string GiantRoomFindBridge = "c0.gr.find_bridge";
        public const string GiantRoomTakeRuler = "c0.gr.take_ruler";
        public const string GiantRoomReturnToTable = "c0.gr.return_to_table";
        public const string GiantRoomFindCrossing = "c0.gr.find_crossing";
        public const string GiantRoomEat = "c0.gr.eat";
        public const string GiantRoomDrink = "c0.gr.drink";
        public const string GiantRoomGetOut = "c0.gr.get_out";
        // Step 11 마력숲(스토리 기획 10~11p, 오기 교정 DD-110).
        public const string ForestGetWatch = "c1.mf.get_watch";
        public const string ForestChaseHorse = "c1.mf.chase_horse";
        /// <summary>경기장 안, 보스 처치 전(Step 21-2).</summary>
        public const string ArenaCalmUnicorn = "c1.ar.calm_unicorn";
        /// <summary>보스 처치 뒤 임시 목표(Q-162). 다음 스테이지가 생기면 바꾼다.</summary>
        public const string ArenaNorthExitTemporary = "c1.ar.north_exit_temp";
    }

    /// <summary>
    /// 목표 식별자 → 화면 표시 문구(4단계). 퀘스트 시스템 없이 고정 표로 둔다. 문구 변경은 이 표만 고친다.
    /// 표에 없는 식별자(개발 도구의 시험 목표 등)는 식별자를 그대로 보여 준다.
    /// </summary>
    public static class Chapter0ObjectiveTexts
    {
        /// <summary>목표 표시 아래 안내 문구(UI 디자이너 시안).</summary>
        public const string RecallHint = "T키로 목표 다시 확인";

        static readonly Dictionary<string, string> texts = new()
        {
            { Chapter0ObjectiveIds.ChaseRabbit, "목표: 토끼를 쫓아가자" },
            { Chapter0ObjectiveIds.GiantRoomOpenDoor, "목표: 문을 열어 밖으로 나가자" },
            { Chapter0ObjectiveIds.GiantRoomFindWay, "목표: 문을 열 방법을 찾아보자" },
            { Chapter0ObjectiveIds.GiantRoomFindBridge, "목표: 다리로 쓸 만한 물체를 찾자" },
            { Chapter0ObjectiveIds.GiantRoomTakeRuler, "목표: 접이식 자를 챙기자" },
            { Chapter0ObjectiveIds.GiantRoomReturnToTable, "목표: 다시 탁자 앞으로 돌아가자" },
            { Chapter0ObjectiveIds.GiantRoomFindCrossing, "목표: 자를 이용해 건널 수 있는 곳을 찾자" },
            { Chapter0ObjectiveIds.GiantRoomEat, "목표: 배를 채우자" },
            { Chapter0ObjectiveIds.GiantRoomDrink, "목표: 음료수를 마시자" },
            { Chapter0ObjectiveIds.GiantRoomGetOut, "목표: 문 밖으로 나갈 방법을 찾아보자" },
            { Chapter0ObjectiveIds.ForestGetWatch, "목표: 흰 토끼에게서 시계를 돌려받자" },
            { Chapter0ObjectiveIds.ForestChaseHorse, "목표: 흔들말을 쫓아가자" },
            { Chapter0ObjectiveIds.ArenaCalmUnicorn, "목표: 유니콘을 진정시키자" },
            { Chapter0ObjectiveIds.ArenaNorthExitTemporary, "목표: 경기장 북쪽 출구로 가 보자" },
        };

        /// <summary>표에 있는지.</summary>
        /// <summary>등록된 모든 목표(식별자, 표시 문구). 표시 영역 검증용.</summary>
        public static IEnumerable<KeyValuePair<string, string>> All => texts;

        public static bool IsKnown(string id) => !string.IsNullOrEmpty(id) && texts.ContainsKey(id);

        /// <summary>표시 문구. 목표 없음이면 빈 문자열, 표에 없으면 식별자 그대로.</summary>
        public static string Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;
            return texts.TryGetValue(id, out var text) ? text : id;
        }
    }
}
