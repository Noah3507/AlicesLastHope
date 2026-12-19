using System;
using AlicesLastHope.GameFlow;
using UnityEngine;

namespace AlicesLastHope.GiantRoom
{
    /// <summary>원형 탁자에 자 없이 처음 도착했을 때 정해지는 분기(최신 기획 3가지 경우, U-3).</summary>
    public enum GiantRoomTableBranch
    {
        /// <summary>아직 자 없이 탁자에 오지 않았다(분기 2: 책상에서 먼저 자 획득).</summary>
        None = 0,
        /// <summary>분기 1: 자를 보기 전에 탁자 도착 → "다리로 쓸 만한 물체를 찾자".</summary>
        FindBridge = 1,
        /// <summary>분기 3: 책상에서 자를 보고 그냥 지나친 뒤 탁자 도착 → "접이식 자를 챙기자".</summary>
        TakeRuler = 2,
    }

    /// <summary>
    /// 거인의 방 진행 상태(7-2). 진행은 이 한 곳에서만 정하고 표시(<see cref="GiantRoomView"/>)·목표·상호작용 조건은 여기서 파생한다.
    /// 값은 한 방향(false → true)으로만 바뀐다. 바뀔 때마다 <see cref="Changed"/>를 알린다. 씬과 함께 새로 만들어진다(재시작은 처음부터).
    /// </summary>
    public sealed class GiantRoomProgress
    {
        public bool BigDoor { get; private set; }
        public bool SmallDoor { get; private set; }
        public bool PostDoorLines { get; private set; }
        public bool DeskLine { get; private set; }
        public bool RulerNearLine { get; private set; }
        /// <summary>자 없이 탁자에 도착해 대사를 들었다(분기 1·3). 기획서의 TableVisited와 같다.</summary>
        public bool TableVisited { get; private set; }
        public bool TableLinesNoRuler => TableVisited;
        public GiantRoomTableBranch TableBranch { get; private set; }
        public bool RulerAcquired { get; private set; }
        public bool InventoryTutorialDone { get; private set; }
        public bool BridgeReadyLine { get; private set; }
        public bool BridgePlaced { get; private set; }
        public bool BridgeAfterLine { get; private set; }
        public bool DespairDone { get; private set; }
        public bool CookieEaten { get; private set; }
        public bool Flooded { get; private set; }
        public bool TeaspoonAcquired { get; private set; }
        public bool Escaped { get; private set; }

        public bool BothDoors => BigDoor && SmallDoor;

        /// <summary>바뀐 항목 이름.</summary>
        public event Action<string> Changed;

        // ------------------------------------------------------------------ 상호작용 조건(요청서 4.3)
        public bool CanInspectBigDoor => !BigDoor;
        public bool CanInspectSmallDoor => !SmallDoor;
        public bool CanTakeRuler => BothDoors && !RulerAcquired;
        public bool CanPlaceBridge => RulerAcquired && !BridgePlaced;
        public bool CanEatCookie => DespairDone && !CookieEaten;
        public bool CanDrinkPotion => CookieEaten && !Flooded;
        public bool CanTakeTeaspoon => Flooded && !TeaspoonAcquired;
        public bool CanBoardTeacup => TeaspoonAcquired && !Escaped;

        // ------------------------------------------------------------------ 구역 대사 조건(요청서 4.4-A). 오래된 대사는 재생하지 않는다.
        public bool WantsDeskLine => BothDoors && !DeskLine && !RulerAcquired;
        public bool WantsRulerNearLine => BothDoors && !RulerNearLine && !RulerAcquired;
        public bool WantsTableNoRulerLines => BothDoors && !RulerAcquired && !TableVisited;
        public bool WantsTableRulerLines => RulerAcquired && !BridgeReadyLine && !BridgePlaced;
        public bool WantsDespair => BridgePlaced && !DespairDone;

        /// <summary>
        /// 현재 목표(요청서 4.2 표, 위에서부터 첫 일치). 다리 설치 ~ 절망 연출 사이는 목표 없음(대사 "이제 건널 수 있어!"가 안내, 임시 Q-096).
        /// </summary>
        public string DeriveObjective()
        {
            if (Escaped) return Chapter0ObjectiveIds.None;
            if (TeaspoonAcquired || Flooded) return Chapter0ObjectiveIds.GiantRoomGetOut;
            if (CookieEaten) return Chapter0ObjectiveIds.GiantRoomDrink;
            if (DespairDone) return Chapter0ObjectiveIds.GiantRoomEat;
            if (BridgePlaced) return Chapter0ObjectiveIds.None;
            if (RulerAcquired) return TableBranch == GiantRoomTableBranch.FindBridge ? Chapter0ObjectiveIds.GiantRoomReturnToTable : Chapter0ObjectiveIds.GiantRoomFindCrossing;
            if (TableVisited) return TableBranch == GiantRoomTableBranch.TakeRuler ? Chapter0ObjectiveIds.GiantRoomTakeRuler : Chapter0ObjectiveIds.GiantRoomFindBridge;
            if (BothDoors) return Chapter0ObjectiveIds.GiantRoomFindWay;
            return Chapter0ObjectiveIds.GiantRoomOpenDoor;
        }

        /// <summary>지도 표시 상태(단방향).</summary>
        public GiantRoomViewState ToViewState() => new(Flooded, BridgePlaced, BothDoors, RulerAcquired, CookieEaten, TeaspoonAcquired);

        // ------------------------------------------------------------------ 확정(commit). 이미 참이면 false(멱등).
        public bool MarkBigDoor() => Set(BigDoor, () => BigDoor = true, nameof(BigDoor));
        public bool MarkSmallDoor() => Set(SmallDoor, () => SmallDoor = true, nameof(SmallDoor));
        public bool MarkPostDoorLines() => Set(PostDoorLines, () => PostDoorLines = true, nameof(PostDoorLines));
        public bool MarkDeskLine() => Set(DeskLine, () => DeskLine = true, nameof(DeskLine));
        public bool MarkRulerNearLine() => Set(RulerNearLine, () => RulerNearLine = true, nameof(RulerNearLine));

        /// <summary>자 없이 탁자 도착. 자를 이미 봤으면(자 근처 대사) 분기 3, 아니면 분기 1.</summary>
        public bool MarkTableVisited()
        {
            if (TableVisited) return false;
            TableBranch = RulerNearLine ? GiantRoomTableBranch.TakeRuler : GiantRoomTableBranch.FindBridge;
            TableVisited = true;
            Raise(nameof(TableVisited));
            return true;
        }

        public bool MarkRulerAcquired() => Set(RulerAcquired, () => RulerAcquired = true, nameof(RulerAcquired));
        public bool MarkInventoryTutorialDone() => Set(InventoryTutorialDone, () => InventoryTutorialDone = true, nameof(InventoryTutorialDone));
        public bool MarkBridgeReadyLine() => Set(BridgeReadyLine, () => BridgeReadyLine = true, nameof(BridgeReadyLine));
        public bool MarkBridgePlaced() => Set(BridgePlaced, () => BridgePlaced = true, nameof(BridgePlaced));
        public bool MarkBridgeAfterLine() => Set(BridgeAfterLine, () => BridgeAfterLine = true, nameof(BridgeAfterLine));
        public bool MarkDespairDone() => Set(DespairDone, () => DespairDone = true, nameof(DespairDone));
        public bool MarkCookieEaten() => Set(CookieEaten, () => CookieEaten = true, nameof(CookieEaten));
        public bool MarkFlooded() => Set(Flooded, () => Flooded = true, nameof(Flooded));
        public bool MarkTeaspoonAcquired() => Set(TeaspoonAcquired, () => TeaspoonAcquired = true, nameof(TeaspoonAcquired));
        public bool MarkEscaped() => Set(Escaped, () => Escaped = true, nameof(Escaped));

        bool Set(bool current, Action apply, string name)
        {
            if (current) return false;
            apply();
            Raise(name);
            return true;
        }

        void Raise(string name)
        {
            var handlers = Changed;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<string>)d)(name); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        public override string ToString() =>
            $"doors={(BigDoor ? "B" : "-")}{(SmallDoor ? "S" : "-")} postDoor={PostDoorLines} desk={DeskLine} rulerNear={RulerNearLine} table={TableVisited}/{TableBranch} " +
            $"ruler={RulerAcquired} tutorial={InventoryTutorialDone} bridgeLine={BridgeReadyLine} bridge={BridgePlaced} despair={DespairDone} cookie={CookieEaten} " +
            $"flooded={Flooded} teaspoon={TeaspoonAcquired} escaped={Escaped} objective={DeriveObjective()}";
    }
}
