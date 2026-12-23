#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AliceGiantRoom;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 7-2 실제 거인의 방 플레이 씬: 두 문(양쪽 순서)·투명벽, 탁자 분기 3종, 자 획득·인벤토리 튜토리얼(I/ESC), 다리, 절망, 쿠키 → 물약 → 침수,
    /// 티스푼 전 티컵 차단, 티컵 자동 이동·탈출·완료 화면 → Enter 새 게임, 낙하·실패 후 진행 유지, 크기 불변.
    /// 상호작용은 가상 키보드 F(실제 PlayerInteractor 경로)로 하고, 앞 단계 준비만 개발용 단계 이동(같은 확정 메서드)을 쓴다. 대사 중복 재생도 센다.
    /// </summary>
    public sealed class Chapter0GiantRoomPuzzleSceneTests
    {
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string MeadowPath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string ForestPath = GiantRoomFlow.ForestScenePath;
        const string TeaspoonId = "item.teaspoon";
        const string UnregisteredPath = "Assets/_Game/Scenes/Levels/__NotInBuildSettings.unity";

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        int loads, meadowLoads, forestLoads;

        Chapter0Director director;
        GameHud hud;
        DialogueRunner runner;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        FallRecovery recovery;
        PlayerInteractor interactor;
        PlayerCameraController camCtl;
        GiantRoomFlow flow;
        GiantRoomState mapState;
        readonly List<string> sequencesStarted = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            GameSessionState.MarkGiantRoomArrivalSeen(); // 도착 연출은 7-1 테스트가 다룬다
            InputFixtureActions.Remember();
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUpInput();
                throw;
            }
            held.Clear();
            sequencesStarted.Clear();
            loads = 0;
            meadowLoads = 0;
            forestLoads = 0;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            CursorClaim.FocusOverride = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try
            {
                if (reader != null) reader.InputAllowedOverride = null;
                var empty = SceneManager.CreateScene("GiantRoomPuzzleTestEmpty_" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
                }
                yield return null;
            }
            finally
            {
                GameSessionState.ResetForTests();
                CleanUpInput();
            }
            Assert.That(Interactable.Active.Count, Is.Zero, "no targets left after unloading");
            Assert.That(EscapeKeyClaim.IsClaimed, Is.False, "no ESC claim left");
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUpInput()
        {
            try { if (fixtureActive) { fixtureActive = false; input.TearDown(); } }
            finally { InputFixtureActions.Restore(); }
        }

        static T InScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == MeadowPath) { meadowLoads++; return; }
            if (scene.path == ForestPath) { forestLoads++; return; }
            if (scene.path != GiantRoomPath) return;
            loads++;
            director = InScene<Chapter0Director>(scene);
            hud = InScene<GameHud>(scene);
            runner = InScene<DialogueRunner>(scene);
            player = InScene<PlayerController>(scene);
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            interactor = player != null ? player.GetComponent<PlayerInteractor>() : null;
            camCtl = InScene<PlayerCameraController>(scene);
            flow = InScene<GiantRoomFlow>(scene);
            mapState = InScene<GiantRoomState>(scene);
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null)
            {
                runner.FocusOverride = true;
                runner.SequenceStarted += s => sequencesStarted.Add(s.sequenceId);
            }
        }

        string Diag()
        {
            if (flow == null) return "no flow";
            var c = flow.Cutscenes;
            return $"progress=({flow.Progress}) objective={director?.Progress?.CurrentObjectiveId} cutscene={c?.CurrentId ?? "-"}:{c?.CurrentStepLabel} last={c?.LastId}/{c?.LastResult} issue='{c?.LastIssue}' " +
                   $"dialogue={(runner != null && runner.CurrentSequence != null ? runner.CurrentSequence.sequenceId + "#" + runner.LineIndex : "-")} gate=[{(gate != null ? gate.DescribeOwners() : "-")}] " +
                   $"alpha={(hud != null ? hud.ScreenFader.Alpha : -1f):F2} inv={(flow.InventoryController != null && flow.InventoryController.IsOpen)} ({flow.InventoryController?.InputDiag}) " +
                   $"displayed={(interactor != null && interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")} last='{interactor?.LastResult}' " +
                   $"pos={(player != null ? player.transform.position.ToString("F2") : "-")} recovering={recovery != null && recovery.IsRecovering} lines=[{string.Join(",", sequencesStarted)}] frame={Time.frameCount}";
        }

        IEnumerator WaitUntil(Func<bool> done, float realCap, string what, Action eachFrame = null)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {Diag()}");
                eachFrame?.Invoke();
                yield return null;
            }
        }

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        IEnumerator Tap(params Key[] keys)
        {
            Press(keys);
            yield return null;
            Release(keys);
            yield return null;
        }

        IEnumerator LoadGiantRoom()
        {
            int expected = loads + 1;
            var op = SceneManager.LoadSceneAsync(GiantRoomPath, LoadSceneMode.Single);
            yield return WaitUntil(() => op.isDone && loads >= expected, 120f, "Giant's Room load");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 30f, "free control");
            Assert.That(flow, Is.Not.Null, "GiantRoomFlow in the play scene");
        }

        bool Idle => flow.Cutscenes != null && !flow.Cutscenes.IsRunning && !runner.IsPlaying && !gate.IsBlocked && !recovery.IsRecovering;

        IEnumerator WaitIdle(string what, float cap = 60f) => WaitUntil(() => Idle, cap, what);

        int Count(DialogueSequence seq) => sequencesStarted.Count(id => id == seq.sequenceId);

        void Teleport(Vector3 feet, float yaw)
        {
            player.Teleport(feet + Vector3.up * 0.02f, yaw);
            camCtl.SnapBehind(yaw);
        }

        static float YawTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>대상 접근 원기둥 안의 설 수 있는 곳에 세우고 시선 기준점을 바라보게 한 뒤 F 안내가 그 대상을 가리킬 때까지 기다린다.</summary>
        IEnumerator StandAt(Interactable target)
        {
            Physics.SyncTransforms();
            Vector3 c = target.ApproachCenter;
            var tried = new List<string>();
            for (float r = 0.5f; r <= target.ApproachRadius * 0.85f; r += 0.3f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI * 2f / 16f;
                    Vector3 top = c + new Vector3(Mathf.Sin(a) * r, target.HeightAbove + 0.6f, Mathf.Cos(a) * r);
                    if (!Physics.Raycast(top, Vector3.down, out var hit, target.HeightAbove + target.HeightBelow + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(player.transform)) continue;
                    float dy = hit.point.y - c.y;
                    if (dy < -target.HeightBelow + 0.05f || dy > target.HeightAbove - 0.05f) continue;
                    if (!recovery.IsPositionUsable(hit.point, out _)) continue;
                    Teleport(hit.point, YawTo(hit.point, target.LookPoint));
                    yield return Frames(4);
                    if (interactor.DisplayedTarget == target) yield break;
                    tried.Add(hit.point.ToString("F2") + Explain(target));
                    if (tried.Count > 24) break;
                }
                if (tried.Count > 24) break;
            }
            Assert.Fail($"no stand spot shows the prompt for {target.name} (tried {string.Join(" ", tried)}): {Diag()}");
        }

        string Explain(Interactable target)
        {
            var cam = Camera.main;
            if (cam == null) return "[no cam]";
            var ct = cam.transform;
            float ang = AlicesLastHope.Interaction.InteractionMath.AimAngle(ct.position, ct.forward, target.LookPoint);
            bool cyl = AlicesLastHope.Interaction.InteractionMath.InCylinder(player.transform.position, target.ApproachCenter, target.ApproachRadius, target.HeightBelow, target.HeightAbove);
            bool los = interactor.HasLineOfSight(interactor.EyePosition, target);
            return $"[avail={target.IsAvailable} cyl={cyl} ang={ang:F0} los={los} shown={(interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")}]";
        }

        /// <summary>구역 안(ClosestPoint 판정과 같은 탐침)에 설 수 있는 곳으로 옮긴다. avoid 구역 안은 피한다.</summary>
        void StandIn(BoxCollider zone, BoxCollider avoid = null)
        {
            Physics.SyncTransforms();
            var b = zone.bounds;
            {
                for (int ix = 0; ix < 9; ix++)
                for (int iz = 0; iz < 9; iz++)
                {
                    float x = Mathf.Lerp(b.min.x, b.max.x, (ix + 0.5f) / 9f);
                    float z = Mathf.Lerp(b.min.z, b.max.z, (iz + 0.5f) / 9f);
                    var top = new Vector3(x, b.max.y + 0.5f, z);
                    if (!Physics.Raycast(top, Vector3.down, out var hit, b.size.y + 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(player.transform)) continue;
                    Vector3 probe = hit.point + Vector3.up * 0.5f;
                    if (!GiantRoomFlow.Inside(zone, probe)) continue;
                    if (avoid != null && GiantRoomFlow.Inside(avoid, probe)) continue;
                    if (!recovery.IsPositionUsable(hit.point, out _)) continue;
                    Teleport(hit.point, player.FacingYaw);
                    return;
                }
            }
            Assert.Fail($"no standing spot inside {zone.name}: {Diag()}");
        }

        IEnumerator PressF(Interactable target)
        {
            yield return StandAt(target);
            int before = target.SuccessCount;
            yield return Tap(Key.F);
            yield return WaitUntil(() => target.SuccessCount > before, 3f, "F accepted on " + target.name);
        }

        /// <summary>F를 눌러도 대상이 안내되지 않고 성공하지 않는지(조건 미충족 차단).</summary>
        IEnumerator AssertBlocked(Interactable target, string why)
        {
            Assert.That(target.IsAvailable, Is.False, why + ": target must be off");
            int before = target.SuccessCount;
            Teleport(target.ApproachCenter, player.FacingYaw);
            yield return Frames(6);
            Assert.That(interactor.DisplayedTarget, Is.Not.EqualTo(target), why + ": no prompt");
            // 이웃 대상(예: 물약 옆 쿠키)이 안내 중이면 F가 그 대상으로 가므로, 아무것도 안내되지 않는 방향을 찾은 뒤 누른다.
            // 방향을 돌려도 안 되면(가까운 대상은 시선 조건이 없을 수 있다) 대상 원기둥 안에서 다른 대상이 안내되지 않는 자리를 찾는다.
            var c = target.ApproachCenter;
            for (int i = 0; i < 64 && interactor.DisplayedTarget != null; i++)
            {
                float r = target.ApproachRadius * (i < 8 ? 0f : (0.45f + 0.5f * ((i / 16) % 2)));
                float a = i * Mathf.PI * 2f / 16f + (i / 16) * 0.2f;
                Vector3 top = c + new Vector3(Mathf.Sin(a) * r, target.HeightAbove + 0.6f, Mathf.Cos(a) * r);
                if (!Physics.Raycast(top, Vector3.down, out var hit, target.HeightAbove + target.HeightBelow + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.transform.IsChildOf(player.transform) || !recovery.IsPositionUsable(hit.point, out _)) continue;
                Teleport(hit.point, player.FacingYaw + 45f * i);
                yield return Frames(4);
                Assert.That(interactor.DisplayedTarget, Is.Not.EqualTo(target), why + ": no prompt (moved)");
            }
            Assert.That(interactor.DisplayedTarget, Is.Null, why + ": found a facing with no other prompt before pressing F");
            yield return Tap(Key.F);
            yield return Frames(4);
            Assert.That(target.SuccessCount, Is.EqualTo(before), why + ": F rejected");
        }

        IEnumerator AdvanceManualDialogue(DialogueSequence seq, float cap = 60f)
        {
            int n = 0;
            yield return WaitUntil(() => runner.CurrentSequence != seq && sequencesStarted.Contains(seq.sequenceId), cap, seq.sequenceId + " finished",
                () => { if (runner.CurrentSequence == seq && ++n % 30 == 0) { Press(Key.Space); } else if (held.Contains(Key.Space)) Release(Key.Space); });
            if (held.Contains(Key.Space)) Release(Key.Space);
        }

        // ------------------------------------------------------------------ 두 문·투명벽

        [UnityTest]
        public IEnumerator Doors_BothOrders_WallsStayUntilBoth_LinesOnce_Objective([Values(true, false)] bool bigFirst)
        {
            yield return LoadGiantRoom();
            var walls = GameObject.Find("GiantRoom/DryState/InvisibleWalls_DoorPath");
            Assert.That(walls != null && walls.activeInHierarchy, Is.True, "door path walls on at start");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            var t = flow.InteractionTargets;
            var first = bigFirst ? t.bigDoor : t.smallDoor;
            var second = bigFirst ? t.smallDoor : t.bigDoor;
            Assert.That(t.ruler.IsAvailable, Is.False, "ruler off before both doors");

            yield return PressF(first);
            Assert.That(gate.IsBlocked, Is.True, "door line blocks input");
            yield return WaitIdle("first door line");
            Assert.That(walls.activeInHierarchy, Is.True, "walls stay after one door");
            Assert.That(first.IsAvailable, Is.False, "inspected door off");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            Assert.That(sequencesStarted, Does.Not.Contain(flow.Dialogues.afterDoors.sequenceId));

            yield return PressF(second);
            yield return WaitUntil(() => runner.CurrentSequence == flow.Dialogues.afterDoors, 30f, "post-door gameplay lines");
            Assert.That(walls.activeInHierarchy, Is.False, "walls open after both doors");
            Assert.That(gate.IsBlocked, Is.False, "post-door lines are gameplay lines (control returns)");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindWay));
            yield return WaitIdle("post-door lines");
            Assert.That(Count(flow.Dialogues.doorBig), Is.EqualTo(1));
            Assert.That(Count(flow.Dialogues.doorSmall), Is.EqualTo(1));
            Assert.That(Count(flow.Dialogues.afterDoors), Is.EqualTo(1));
            Assert.That(t.bigDoor.IsAvailable || t.smallDoor.IsAvailable, Is.False, "doors not repeatable");
            Assert.That(t.ruler.IsAvailable, Is.True, "ruler offered after both doors");
            yield return Frames(30);
            Assert.That(Count(flow.Dialogues.afterDoors), Is.EqualTo(1), "no duplicate");
        }

        // ------------------------------------------------------------------ 탁자 분기 3종 + 자 + 인벤토리 + 다리

        [UnityTest]
        public IEnumerator TableBranches_Ruler_InventoryTutorial_Bridge([Values(1, 2, 3)] int branch)
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Table), Is.True, "setup: both doors (commit methods)");
            yield return null;
            var d = flow.Dialogues;
            var z = flow.ZoneColliders;
            var t = flow.InteractionTargets;
            var inv = flow.PlayerInventory;
            var ic = flow.InventoryController;
            Assert.That(inv.IsUnlocked, Is.False, "inventory locked before the ruler");
            yield return Tap(Key.Tab);
            Assert.That(ic.IsOpen, Is.False, "I does nothing before the first pickup");

            if (branch == 1)
            {
                StandIn(z.table);
                yield return WaitUntil(() => runner.CurrentSequence == d.tableNoRuler, 10f, "branch 1 table lines");
                Assert.That(flow.Progress.TableBranch, Is.EqualTo(GiantRoomTableBranch.FindBridge));
                Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomFindBridge));
                yield return WaitIdle("table lines");
                StandIn(z.desk, z.rulerNear);
                yield return WaitUntil(() => runner.CurrentSequence == d.desk, 10f, "desk line (after table)");
                yield return WaitIdle("desk line");
                StandIn(z.rulerNear);
                yield return WaitUntil(() => runner.CurrentSequence == d.rulerNear, 10f, "ruler-near line (after table)");
                yield return WaitIdle("ruler near line");
            }
            else
            {
                StandIn(z.desk, z.rulerNear);
                yield return WaitUntil(() => runner.CurrentSequence == d.deskKey, 10f, "desk key line (before table)");
                yield return WaitIdle("desk line");
                StandIn(z.rulerNear);
                yield return WaitUntil(() => runner.CurrentSequence == d.rulerNearUseful, 10f, "ruler-near useful line");
                yield return WaitIdle("ruler near line");
                if (branch == 3)
                {
                    StandIn(z.table);
                    yield return WaitUntil(() => runner.CurrentSequence == d.tableNoRulerSeen, 10f, "branch 3 table lines");
                    Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomTakeRuler));
                    yield return WaitIdle("table lines");
                }
            }
            // 구역 대사는 다시 서도 반복하지 않는다
            StandIn(z.desk, z.rulerNear);
            yield return Frames(20);
            StandIn(z.rulerNear);
            yield return Frames(20);
            Assert.That(Count(d.desk) + Count(d.deskKey), Is.EqualTo(1), "one desk line");
            Assert.That(Count(d.rulerNear) + Count(d.rulerNearUseful), Is.EqualTo(1), "one ruler-near line");

            // 자 줍기(F) → 알림 → 튜토리얼 안내 → Tab 열기 → 안내 → ESC 닫기
            Assert.That(flow.View.FieldRuler.activeInHierarchy, Is.True);
            yield return PressF(t.ruler);
            yield return WaitUntil(() => flow.Notices.NoticeActive && flow.Notices.NoticeText == GiantRoomFlow.RulerNotice, 5f, "ruler notice");
            Assert.That(flow.View.FieldRuler.activeInHierarchy, Is.False, "field ruler hidden");
            Assert.That(inv.Has(flow.RulerItem) && inv.IsUnlocked, Is.True, "ruler in the unlocked inventory");
            string expectedObjective = branch == 1 ? Chapter0ObjectiveIds.GiantRoomReturnToTable : Chapter0ObjectiveIds.GiantRoomFindCrossing;
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(expectedObjective));
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialOpenHint, 10f, "open hint");
            Assert.That(gate.IsBlocked, Is.True, "tutorial keeps movement blocked");
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "inventory open by Tab");
            var rows = ic.View.Rows.Where(r => r.gameObject.activeSelf).ToArray();
            Assert.That(rows.Length, Is.EqualTo(1));
            Assert.That(rows[0].Item, Is.EqualTo(flow.RulerItem));
            Assert.That(rows[0].ShowsNew, Is.True, "NEW badge on the first open after pickup");
            Assert.That(ic.SelectedId, Is.EqualTo(flow.RulerItem.id), "the ruler is selected automatically");
            Assert.That(flow.Notices.IsInventoryHeld, Is.False, "tutorial hints stay visible while open");
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialInfoHint, 2f, "info hint");
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialCloseHint, 6f, "close hint");
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "ESC closes");
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Requested));
            yield return WaitIdle("tutorial end");
            Assert.That(flow.Progress.InventoryTutorialDone, Is.True);
            Assert.That(flow.Notices.HintActive, Is.False, "hint hidden");
            // 두 번째 열기: 고른 자만 NEW 없음, Tab으로 닫기
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "reopen");
            Assert.That(ic.View.RowOf(flow.RulerItem.id).ShowsNew, Is.True, "automatic selection keeps NEW (step 15)");
            ic.SelectByUser(flow.RulerItem.id);
            Assert.That(ic.View.RowOf(flow.RulerItem.id).ShowsNew, Is.False, "NEW removed when the user selects the item");
            Assert.That(gate.IsBlocked, Is.True, "open inventory blocks gameplay input");
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => !ic.IsOpen && !gate.IsBlocked, 2f, "Tab closes");

            // 탁자(자 있음) 대사
            StandIn(z.table);
            var tableSeq = branch == 1 ? d.tableRuler : branch == 2 ? d.tableRulerFirst : d.tableRulerLate;
            yield return WaitUntil(() => runner.CurrentSequence == tableSeq, 10f, "table ruler lines");
            yield return WaitIdle("table ruler lines");
            Assert.That(Count(d.tableRuler) + Count(d.tableRulerFirst) + Count(d.tableRulerLate), Is.EqualTo(1), "one merge line set");

            // 다리 놓기
            Assert.That(t.bridge.IsAvailable, Is.True);
            yield return PressF(t.bridge);
            yield return WaitUntil(() => flow.Progress.BridgePlaced, 10f, "bridge placed");
            Assert.That(hud.ScreenFader.Alpha, Is.GreaterThan(0.99f), "placed during the blackout");
            Assert.That(inv.Has(flow.RulerItem), Is.False, "ruler consumed by the bridge");
            yield return WaitUntil(() => runner.CurrentSequence == d.bridgeAfter, 15f, "after-bridge gameplay line");
            Assert.That(hud.ScreenFader.Alpha, Is.LessThan(0.01f));
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None), "Q-096 temporary: no objective between bridge and despair");
            yield return WaitIdle("after bridge");
            Assert.That(Count(d.bridge), Is.EqualTo(1));
            Assert.That(Count(d.bridgeAfter), Is.EqualTo(1));
            Assert.That(t.bridge.IsAvailable, Is.False);
            Assert.That(mapState.bridgePlaced, Is.True);
        }

        // ------------------------------------------------------------------ 절망 → 쿠키 → 물약 → 침수 → 티스푼 → 티컵 → 탈출 → 마력숲(또는 대체 완료 화면 → 새 게임)

        /// <summary>
        /// Step 11(D10): 탈출 뒤 목적지가 마력숲으로 바뀌었다. 0은 마력숲 로드(티스푼 이월, 완료 화면 없음), 1은 미등록 경로로 요청이 거절될 때,
        /// 2는 요청이 받아들여진 뒤 로드 시작이 실패할 때 기존 임시 완료 화면 → Enter → 초원 새 게임(기존 단언 그대로)으로 대체되는지 본다.
        /// </summary>
        [UnityTest, Timeout(300000)] // 평소 약 120초. PC가 느린 날 기본 제한(180초)을 넘겨 시간만 늘렸다
        public IEnumerator Despair_Cookie_Potion_Flood_Teaspoon_Teacup_Escape_NewGame([Values(0, 1, 2)] int nextStage)
        {
            // 0: 마력숲 로드, 1: 미등록 경로 → 요청 거절, 2: 요청은 받아들여졌지만 로드 시작 실패 → 둘 다 임시 완료 화면 대체
            bool forestRegistered = nextStage == 0;
            yield return LoadGiantRoom();
            Assert.That(flow.NextStageScenePath, Is.EqualTo(ForestPath), "escape destination is the Magic Forest (Step 11 D10)");
            if (nextStage == 1) flow.NextStageScenePath = UnregisteredPath;
            if (nextStage == 2) director.SceneLoaderForTests = _ => null;
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Despair), Is.True, "setup: doors, ruler, bridge (commit methods)");
            yield return null;
            var d = flow.Dialogues;
            var t = flow.InteractionTargets;
            var cc = player.GetComponent<CharacterController>();
            var size = (player.transform.localScale, cc.height, cc.radius, cc.center, cc.stepOffset);
            // Step 8: 정식 앨리스 무기(티스푼)는 획득 전후·티컵·완료 화면에서 항상 숨김, 티컵 탑승 중 달리는 자세가 남지 않음
            var weaponVisual = player.GetComponentInChildren<PlayerWeaponVisual>();
            var animator = player.GetComponentInChildren<PlayerAnimatorBridge>().Animator;
            Assert.That(weaponVisual.Renderers[0].forceRenderingOff, Is.True, "teaspoon hidden before pickup");

            yield return AssertBlocked(t.cookie, "cookie before despair");
            // 다리 건너편 → 절망 연출(대사 → 암전 3초 → 대사)
            StandIn(flow.ZoneColliders.bridgeCrossed);
            yield return WaitUntil(() => flow.Cutscenes.CurrentId == "C0-GR-DESPAIR", 5f, "despair cutscene");
            // 유지 단계는 실제 시간(unscaled)으로 센다: 같은 시계로 잰다(테스트의 captureDeltaTime은 게임 시간만 고정).
            float blackStart = -1f, blackEnd = -1f;
            yield return WaitUntil(() => flow.Progress.DespairDone, 40f, "despair commit",
                () => { if (hud.ScreenFader.Alpha >= 0.999f && blackStart < 0f) blackStart = Time.unscaledTime; });
            yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 40f, "despair end",
                () => { if (hud.ScreenFader.Alpha < 0.999f && blackStart >= 0f && blackEnd < 0f) blackEnd = Time.unscaledTime; });
            Assert.That(blackEnd - blackStart, Is.GreaterThanOrEqualTo(3f - 0.05f), "full blackout held at least 3 s");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomEat));
            yield return WaitIdle("despair");

            yield return AssertBlocked(t.potion, "potion before cookie");
            yield return PressF(t.cookie);
            yield return WaitUntil(() => runner.CurrentSequence == d.cookie, 10f, "cookie line after eating");
            Assert.That(flow.Progress.CookieEaten, Is.True, "line comes after the eat commit (U-4)");
            yield return WaitIdle("cookie");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomDrink));

            yield return AssertBlocked(t.teacup, "teacup before flood/teaspoon");
            yield return PressF(t.potion);
            yield return WaitUntil(() => flow.Progress.Flooded, 40f, "flood commit");
            Assert.That(hud.ScreenFader.Alpha, Is.GreaterThan(0.99f), "flood switched during blackout");
            Assert.That(mapState.flooded, Is.True);
            yield return WaitUntil(() => runner.CurrentSequence == d.floodC, 60f, "door opened line");
            yield return WaitIdle("flood");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomGetOut));
            Assert.That((player.transform.localScale, cc.height, cc.radius, cc.center, cc.stepOffset), Is.EqualTo(size), "Alice size unchanged (U-5)");
            Assert.That(player.transform.position.y, Is.GreaterThan(flow.FloodHazardY), "player safe above water");
            foreach (var s in new[] { d.potion, d.floodA, d.floodB, d.floodC, d.cookie, d.despairA, d.despairB })
                Assert.That(Count(s), Is.EqualTo(1), s.sequenceId + " once");

            // 물속으로 떨어지면 복구되고 진행은 유지된다
            int recoveries = recovery.RecoveryCount;
            Teleport(new Vector3(-30f, -9.5f, 33f), 0f);
            yield return WaitUntil(() => recovery.RecoveryCount > recoveries && !recovery.IsRecovering, 20f, "water recovery");
            Assert.That(player.transform.position.y, Is.GreaterThan(flow.FloodHazardY));
            Assert.That(flow.Progress.Flooded && flow.Progress.CookieEaten, Is.True, "progress kept after recovery");
            yield return WaitIdle("after recovery");

            yield return AssertBlocked(t.teacup, "teacup before teaspoon");
            yield return PressF(t.teaspoon);
            yield return WaitUntil(() => flow.Notices.NoticeText == GiantRoomFlow.TeaspoonNotice, 20f, "teaspoon notice");
            Assert.That(flow.PlayerInventory.Has(flow.TeaspoonItem), Is.True);
            Assert.That(flow.PlayerInventory.FirstOfKind(ItemKind.Weapon), Is.EqualTo(flow.TeaspoonItem), "weapon hookup point");
            Assert.That(weaponVisual.HasWeaponItem, Is.True);
            Assert.That(weaponVisual.Renderers[0].forceRenderingOff, Is.True, "teaspoon model hidden after pickup (Step 8 policy)");
            yield return WaitIdle("teaspoon");

            // 티컵 → 자동 이동 → 대사 → 흰 화면/암전 → 완료 화면 → Enter → 초원 새 게임
            Vector3 cupStart = flow.Teacup.position;
            yield return PressF(t.teacup);
            float rideMaxSpeed = 0f;
            bool rideJumpOrFall = false, rideWeaponShown = false;
            yield return WaitUntil(() => flow.TeacupRideCompleted, 60f, "teacup ride", () =>
            {
                if (!player.ManualSimulation) return;
                rideMaxSpeed = Mathf.Max(rideMaxSpeed, animator.GetFloat(PlayerAnimatorBridge.SpeedId));
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if (!info.IsName("Locomotion") && !info.IsName("Land")) rideJumpOrFall = true;
                if (!weaponVisual.Renderers[0].forceRenderingOff) rideWeaponShown = true;
            });
            Assert.That(rideMaxSpeed, Is.LessThan(0.3f), "standing pose while riding the teacup (no running animation left over)");
            Assert.That(rideJumpOrFall, Is.False, "no jump/fall pose while riding");
            Assert.That(rideWeaponShown, Is.False);
            Assert.That(flow.TeacupRideDistance, Is.GreaterThan(20f), "cup actually travelled");
            Assert.That(Vector3.Distance(flow.Teacup.position, cupStart), Is.GreaterThan(20f));
            Assert.That(Vector3.Distance(new Vector3(flow.Teacup.position.x, 0, flow.Teacup.position.z), new Vector3(flow.MainDoor.position.x, 0, flow.MainDoor.position.z)), Is.LessThan(0.5f), "reached the main door");
            if (nextStage == 1) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Stage load refused"));
            if (nextStage == 2) LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Restart failed"));
            yield return AdvanceManualDialogue(d.escape);
            if (forestRegistered)
            {
                bool completionShown = false;
                yield return WaitUntil(() => forestLoads > 0, 120f, "Magic Forest load",
                    () => { if (flow != null && flow.Completion != null && flow.Completion.CompletionVisible) completionShown = true; });
                Assert.That(completionShown, Is.False, "no completion screen when the next stage loads (never both)");
                Assert.That(GameSessionState.GiantRoomCompleted, Is.True, "session kept into the forest");
                Assert.That(GameSessionState.CarriedItemIds, Does.Contain(TeaspoonId), "teaspoon carried over by id (D13)");
                Assert.That(GameSessionState.InventoryUnlocked, Is.True);
                Assert.That(meadowLoads, Is.Zero);
                yield return Frames(5);
                var forestInventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
                Assert.That(forestInventory, Is.Not.Null);
                Assert.That(forestInventory.Items.Any(i => i != null && i.id == TeaspoonId), Is.True, "teaspoon restored in the forest inventory");
                Assert.That(forestInventory.IsUnlocked, Is.True);
                var forestWeapon = UnityEngine.Object.FindAnyObjectByType<PlayerWeaponVisual>();
                Assert.That(forestWeapon.HasWeaponItem, Is.True, "weapon hookup sees the carried teaspoon");
                Assert.That(forestWeapon.Renderers[0].forceRenderingOff, Is.True, "teaspoon hidden while not attacking (Step 8 policy)");
                yield break;
            }
            yield return WaitUntil(() => flow.WaitingForNewGame && flow.Completion.CompletionVisible, 20f, "completion screen");
            Assert.That(flow.UsedCompletionFallback, Is.True, "fallback when the forest load is refused or fails");
            Assert.That(forestLoads, Is.Zero);
            if (nextStage == 2) Assert.That(flow.NextStageLoadRequested, Is.True, "accepted, then failed");
            director.SceneLoaderForTests = null; // 새 게임은 실제 로드
            Assert.That(flow.Progress.Escaped && GameSessionState.GiantRoomCompleted, Is.True);
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
            Assert.That((player.transform.localScale, cc.height, cc.radius, cc.center, cc.stepOffset), Is.EqualTo(size), "Alice size unchanged after the ride");
            Assert.That(weaponVisual.Renderers[0].forceRenderingOff, Is.True, "hidden on the completion screen");
            yield return Frames(10);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => meadowLoads > 0, 120f, "meadow new game");
            Assert.That(GameSessionState.OpeningSeen, Is.False, "new game from the meadow (opening plays again)");
            Assert.That(GameSessionState.GiantRoomCompleted, Is.False);
            yield return Frames(5);
            var newWeapon = UnityEngine.Object.FindAnyObjectByType<PlayerWeaponVisual>();
            Assert.That(newWeapon, Is.Not.Null);
            Assert.That(newWeapon.Renderers[0].forceRenderingOff, Is.True, "hidden after new game");
            Assert.That(newWeapon.HasWeaponItem, Is.False, "new game has no teaspoon");
            var newAnimator = newWeapon.GetComponent<PlayerAnimatorBridge>().Animator;
            Assert.That(newAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), "fresh animator state after new game");
        }

        // ------------------------------------------------------------------ 7-3: 확정 뒤 실패·절망 재시도

        /// <summary>
        /// 확정 뒤 실패(절망·쿠키·침수): 진행 상태가 유지되고, 남은 연출은 건너뛰며, 같은 연출이 다시 실행되지 않고, 이후 진행이 이어진다.
        /// 실패는 실제 대화 실행기 중단(<see cref="DialogueRunner.Interrupt"/>)으로 만든다.
        /// </summary>
        [UnityTest]
        public IEnumerator AfterCommitFailures_Despair_Cookie_Flood_KeepProgress_NoRerun_ProgressContinues()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Despair), Is.True, "setup: up to the bridge (commit methods)");
            yield return null;
            var d = flow.Dialogues;
            var t = flow.InteractionTargets;

            // 절망: 확정(암전 중) 뒤 마지막 대사에서 실패
            StandIn(flow.ZoneColliders.bridgeCrossed);
            yield return WaitUntil(() => runner.CurrentSequence == d.despairB, 40f, "despair line after the commit");
            Assert.That(flow.Progress.DespairDone, Is.True);
            Assert.That(runner.Interrupt(), Is.True);
            yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 10f, "despair restore");
            Assert.That(flow.Cutscenes.LastResult, Is.EqualTo(CutsceneResult.FailedAfterCommit), Diag());
            Assert.That(flow.DespairFailures, Is.Zero, "after-commit failure is not a retry");
            yield return WaitIdle("after despair failure");
            yield return WaitUntil(() => hud.ScreenFader.Alpha <= 0.001f, 10f, "screen back after despair failure");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomEat));
            yield return Frames(30); // 아직 다리 건너편 구역 안
            Assert.That(Count(d.despairA), Is.EqualTo(1), "despair not replayed while still in the zone");
            Assert.That(flow.Cutscenes.IsRunning, Is.False);

            // 쿠키: 확정 뒤 대사에서 실패
            yield return PressF(t.cookie);
            yield return WaitUntil(() => runner.CurrentSequence == d.cookie, 10f, "cookie line");
            Assert.That(flow.Progress.CookieEaten, Is.True);
            Assert.That(runner.Interrupt(), Is.True);
            yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 10f, "cookie restore");
            Assert.That(flow.Cutscenes.LastResult, Is.EqualTo(CutsceneResult.FailedAfterCommit), Diag());
            yield return WaitIdle("after cookie failure");
            Assert.That(flow.Progress.CookieEaten, Is.True, "cookie progress kept");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomDrink));
            yield return Frames(3);
            Assert.That(t.cookie.IsAvailable, Is.False, "cookie cannot be eaten twice");
            Assert.That(Count(d.cookie), Is.EqualTo(1));

            // 침수: 확정(암전 중)·밝아진 뒤 대사에서 실패 → 남은 대사·카메라 회전은 건너뛰고 침수 상태는 유지
            yield return PressF(t.potion);
            yield return WaitUntil(() => runner.CurrentSequence == d.floodB, 60f, "flood line after the commit");
            Assert.That(flow.Progress.Flooded, Is.True);
            Assert.That(runner.Interrupt(), Is.True);
            yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 10f, "flood restore");
            Assert.That(flow.Cutscenes.LastResult, Is.EqualTo(CutsceneResult.FailedAfterCommit), Diag());
            yield return WaitIdle("after flood failure");
            yield return WaitUntil(() => hud.ScreenFader.Alpha <= 0.001f, 10f, "screen back after flood failure");
            Assert.That(flow.Progress.Flooded && mapState.flooded, Is.True, "flood kept in progress and map");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomGetOut));
            Assert.That(player.transform.position.y, Is.GreaterThan(flow.FloodHazardY), "player safe above water");
            yield return Frames(3);
            Assert.That(t.potion.IsAvailable, Is.False, "potion cannot be drunk twice");
            Assert.That(Count(d.potion), Is.EqualTo(1));
            Assert.That(Count(d.floodC), Is.Zero, "rest of the cutscene skipped");

            // 이후 진행: 티스푼 획득
            yield return PressF(t.teaspoon);
            yield return WaitUntil(() => flow.PlayerInventory.Has(flow.TeaspoonItem), 20f, "teaspoon after the failures");
            yield return WaitIdle("teaspoon");
        }

        /// <summary>
        /// 절망 연출의 확정 전 실패: 진행 상태는 그대로이고, 구역 안에 있어도 재시도 간격 동안 다시 시작하지 않는다(이전에는 다음 프레임 즉시 재시작).
        /// 실패 한도에 이르면 연출 없이 절망 완료를 확정해 쿠키 진행이 막히지 않는다.
        /// </summary>
        [UnityTest]
        public IEnumerator Despair_FailBeforeCommit_WaitsCooldown_RetriesThenFailsafeCommits()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Despair), Is.True, "setup: up to the bridge (commit methods)");
            yield return null;
            var d = flow.Dialogues;
            flow.DespairRetryCooldownSeconds = 2f; // 0.6초 시점 검사와 여유를 둔다(교차 검수: 느린 프레임 흔들림)
            flow.DespairMaxFailures = 3;
            StandIn(flow.ZoneColliders.bridgeCrossed);
            for (int i = 1; i <= 3; i++)
            {
                yield return WaitUntil(() => runner.CurrentSequence == d.despairA, 10f, "despair attempt " + i);
                Assert.That(runner.Interrupt(), Is.True);
                yield return WaitUntil(() => !flow.Cutscenes.IsRunning, 10f, "restore after attempt " + i);
                float failedAt = Time.unscaledTime;
                Assert.That(flow.Cutscenes.LastResult, Is.EqualTo(CutsceneResult.FailedBeforeCommit), Diag());
                Assert.That(flow.DespairFailures, Is.EqualTo(i));
                if (i == 3) break;
                Assert.That(flow.Progress.DespairDone, Is.False, "pre-commit failure keeps progress");
                int starts = Count(d.despairA);
                yield return WaitUntil(() => Time.unscaledTime - failedAt >= 0.6f, 5f, "inside the cooldown");
                Assert.That(Count(d.despairA), Is.EqualTo(starts), "no restart inside the cooldown while in the zone");
                Assert.That(flow.Cutscenes.IsRunning, Is.False);
            }
            Assert.That(flow.Progress.DespairDone, Is.True, "failsafe commits despair at the failure limit");
            Assert.That(flow.DespairCommittedByFailsafe, Is.True);
            yield return WaitIdle("after failsafe");
            yield return WaitUntil(() => hud.ScreenFader.Alpha <= 0.001f, 10f, "screen back after failsafe");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomEat));
            int total = Count(d.despairA);
            yield return Frames(60);
            Assert.That(Count(d.despairA), Is.EqualTo(total), "no more despair attempts once done");
            Assert.That(flow.InteractionTargets.cookie.IsAvailable, Is.True, "cookie reachable: progress not blocked");
        }

        // ------------------------------------------------------------------ 인벤토리 입력 소유·ESC 중복 처리 없음

        [UnityTest]
        public IEnumerator Inventory_Tab_Esc_Ownership_ForcedCloseOnRecovery_NoCursorUnlock()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Bridge), Is.True, "setup: ruler acquired, tutorial done");
            yield return null;
            var ic = flow.InventoryController;
            CursorClaim.FocusOverride = true; // 테스트 창의 실제 포커스와 무관하게 같은 조건
            Cursor.lockState = CursorLockMode.Locked;
            var cursor = Cursor.lockState;
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "open");
            Assert.That(EscapeKeyClaim.IsClaimed, Is.True, "inventory owns ESC while open");
            Assert.That(flow.InteractionTargets.bridge.IsAvailable, Is.False, "no interactions while open");
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "ESC close");
            yield return Frames(2);
            Assert.That(Cursor.lockState, Is.EqualTo(cursor), "ESC closing the inventory does not also unlock the cursor");
            Assert.That(CursorClaim.IsClaimed, Is.False, "cursor given back");
            Assert.That(EscapeKeyClaim.IsClaimed, Is.False);

            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "reopen");
            recovery.RequestRecovery(FallRecoveryReason.Manual);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "forced close by recovery");
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Forced));
            yield return WaitUntil(() => !recovery.IsRecovering && !gate.IsBlocked, 20f, "recovery end");
            Assert.That(flow.PlayerInventory.Has(flow.RulerItem), Is.True, "inventory kept through recovery");
            Assert.That(flow.Progress.RulerAcquired, Is.True);
        }

        /// <summary>거인의 방 인벤토리는 씬 전용: 재시작하면 아이템과 퍼즐이 함께 처음부터이고 세션에는 남지 않는다.</summary>
        [UnityTest]
        public IEnumerator Restart_ResetsItemsAndPuzzle_SessionUntouched()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Bridge), Is.True);
            Assert.That(flow.PlayerInventory.Has(flow.RulerItem) && flow.PlayerInventory.IsUnlocked, Is.True);
            Assert.That(GameSessionState.Inventory.Has(ItemIds.FoldingRuler), Is.False, "scene items are not in the session");
            var oldDirector = director;
            int expected = loads + 1;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitUntil(() => loads >= expected && director != oldDirector, 120f, "restart load");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 30f, "free control after restart");
            Assert.That(flow.PlayerInventory.Has(flow.RulerItem) || flow.PlayerInventory.IsUnlocked, Is.False, "items reset");
            Assert.That(flow.Progress.RulerAcquired, Is.False, "puzzle reset with them");
            yield return Tap(Key.Tab);
            Assert.That(flow.InventoryController.IsOpen, Is.False, "locked again");
            Assert.That(CursorClaim.IsClaimed || EscapeKeyClaim.IsClaimed, Is.False);
        }

        // ------------------------------------------------------------------ 개발 단계 이동: 모든 단계에 설 곳이 있고 확정 메서드만 쓴다

        [UnityTest]
        public IEnumerator DevStageJumps_AllStagesReachable_FromFreshScene()
        {
            yield return LoadGiantRoom();
            foreach (GiantRoomFlow.DevStage stage in Enum.GetValues(typeof(GiantRoomFlow.DevStage)))
            {
                Assert.That(flow.DevAdvanceTo(stage), Is.True, stage + " advance");
                yield return null;
                Assert.That(flow.TryGetDevStageAnchor(stage, out var anchor), Is.True, stage + " anchor");
                Assert.That(flow.TryFindStandSpot(anchor, 0.8f, 3.2f, out var feet), Is.True, stage + " stand spot near " + anchor);
                Assert.That(feet.y, Is.GreaterThan(stage >= GiantRoomFlow.DevStage.Teaspoon ? flow.FloodHazardY : -20f), stage + " spot above water");
            }
            Assert.That(flow.Progress.TeaspoonAcquired && flow.Progress.Flooded, Is.True);
            Assert.That(flow.InteractionTargets.teacup.IsAvailable, Is.True, "teacup offered at the last stage");
        }

        // ------------------------------------------------------------------ 스테이지 로드: 우선순위·"불러오는 중…"

        // ------------------------------------------------------------------ 7-2 사용자 검수 수정 확인

        /// <summary>
        /// 큰 문: 문에 바짝 붙어(가운데·왼쪽·오른쪽 가장자리) 문을 보면 안내가 뜬다. 등지면, 멀면, 가운데 가림막이 있으면 뜨지 않는다.
        /// 다른 대상(작은 문 등)은 기존 바라보는 지점 하나 그대로다.
        /// </summary>
        [UnityTest]
        public IEnumerator BigDoor_PromptPressedAgainst_CenterAndEdges_NotFacingAway_NotFar_NotThroughOccluder()
        {
            yield return LoadGiantRoom();
            var door = flow.InteractionTargets.bigDoor;
            Assert.That(door.LookPointCount, Is.EqualTo(7), "big door: main + 6 face look points");
            foreach (var other in new[] { flow.InteractionTargets.smallDoor, flow.InteractionTargets.ruler, flow.InteractionTargets.bridge, flow.InteractionTargets.cookie, flow.InteractionTargets.potion, flow.InteractionTargets.teaspoon, flow.InteractionTargets.teacup })
                Assert.That(other.LookPointCount, Is.EqualTo(1), other.name + " keeps its single look point");
            Assert.That(door.RequireLineOfSight && door.RequireCameraAim, Is.True, "line of sight and aim checks stay on");
            Assert.That(flow.InteractionTargets.smallDoor.ApproachRadius, Is.EqualTo(3f), "small door radius unchanged");

            float faceZ = door.GetLookPoint(0).z;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < door.LookPointCount; i++) { minX = Mathf.Min(minX, door.GetLookPoint(i).x); maxX = Mathf.Max(maxX, door.GetLookPoint(i).x); }
            var cc = player.GetComponent<CharacterController>();
            float radius = cc.radius * player.transform.lossyScale.x;
            float floorY = door.ApproachCenter.y;

            IEnumerator Check(Vector3 feet, float yaw, bool expect, string what)
            {
                Teleport(feet, yaw);
                yield return Frames(6);
                Assert.That(interactor.DisplayedTarget == door, Is.EqualTo(expect), $"{what}: feet {feet:F2} {Explain(door)} {Diag()}");
            }

            float face = YawTo(Vector3.zero, Vector3.back);
            // 바라보는 지점이 문·문틀 콜라이더 안에 묻혀 있으면 가까이서 가시선이 막힌다.
            for (int i = 0; i < door.LookPointCount; i++)
                Assert.That(Physics.CheckSphere(door.GetLookPoint(i), 0.02f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.False, $"look point {i} {door.GetLookPoint(i):F2} is not inside a collider");

            // 실제 문짝 가장자리(렌더러 경계)에서 몸이 문짝 안에 들어가는 x, 그리고 충돌로 막힐 때까지 문으로 밀어 붙인 위치
            var leaf = GameObject.Find("Door_Main_Leaf");
            Assert.That(leaf, Is.Not.Null, "Door_Main_Leaf in the scene");
            var leafBounds = leaf.GetComponentInChildren<Renderer>().bounds;
            IEnumerator PressAgainst(float x, string name)
            {
                Teleport(new Vector3(x, floorY, faceZ + 1.5f), face);
                yield return Frames(2);
                float lastZ = float.MaxValue;
                for (int i = 0; i < 120 && lastZ - player.transform.position.z > 0.0005f; i++)
                {
                    lastZ = player.transform.position.z;
                    cc.Move(Vector3.back * 0.05f);
                }
                Physics.SyncTransforms();
                float z = player.transform.position.z;
                Assert.That(z, Is.LessThan(faceZ + radius + 0.35f), $"{name}: pushed up against the door (z {z:F3}, face {faceZ:F3})");
                Assert.That(z, Is.GreaterThan(leafBounds.min.z), $"{name}: blocked by the door, not through it");
                camCtl.SnapBehind(face);
                yield return Frames(6);
                Assert.That(interactor.DisplayedTarget == door, Is.True, $"{name}: prompt while touching the door at x {x:F2}, z {z:F3} {Explain(door)} {Diag()}");
            }
            foreach (var (x, name) in new[] { (leafBounds.center.x, "center"), (leafBounds.min.x + radius + 0.05f, "left leaf edge"), (leafBounds.max.x - radius - 0.05f, "right leaf edge") })
                yield return PressAgainst(x, "pressed against door, " + name);

            // 작은 문 앞에서는 작은 문이 안내된다(큰 문 영역이 넓어져도 경쟁에서 이기지 않음)
            var small = flow.InteractionTargets.smallDoor;
            Vector3 smallFeet = new Vector3(small.LookPoint.x, floorY, small.LookPoint.z + 1.6f);
            Teleport(smallFeet, YawTo(smallFeet, small.LookPoint));
            yield return Frames(6);
            Assert.That(interactor.DisplayedTarget, Is.EqualTo(small), $"small door wins in front of the small door {Explain(small)} {Diag()}");

            yield return Check(new Vector3((minX + maxX) * 0.5f, floorY, faceZ + 2.5f), face, true, "normal approach");
            // 등지기: 공통 규칙(DD-061·063)은 플레이어 뒤 0.5m까지의 대상을 허용하므로, 문에 등을 바짝 댄 경우(문 면이 약 0.3m 뒤)는 모든 대상과 같이 표시될 수 있다.
            // 그 허용 범위를 넘는 거리에서 등지면 표시되지 않아야 한다.
            yield return Check(new Vector3((minX + maxX) * 0.5f, floorY, faceZ + radius + 1.0f), YawTo(Vector3.zero, Vector3.forward), false, "facing away from the door (beyond the shared 0.5 m behind tolerance)");
            yield return Check(new Vector3((minX + maxX) * 0.5f, floorY, faceZ + 7f), face, false, "too far in front");
            yield return Check(new Vector3(maxX + 5.5f, floorY, faceZ + 1.2f), YawTo(new Vector3(maxX + 5.5f, 0f, 0f), new Vector3((minX + maxX) * 0.5f, 0f, -1f)), false, "too far to the side");

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.name = "Test_Occluder";
                wall.GetComponent<Renderer>().enabled = false;
                wall.transform.position = new Vector3((minX + maxX) * 0.5f, floorY + 6f, faceZ + 1.4f);
                wall.transform.localScale = new Vector3(14f, 12f, 0.2f);
                Physics.SyncTransforms();
                yield return Check(new Vector3((minX + maxX) * 0.5f, floorY, faceZ + 3f), face, false, "solid wall between player and door");
            }
            finally { UnityEngine.Object.Destroy(wall); }
            yield return null;
            yield return Check(new Vector3((minX + maxX) * 0.5f, floorY, faceZ + 3f), face, true, "same spot without the wall");

            // 실제 F 입력으로 조사 확정까지
            yield return PressAgainst(leafBounds.min.x + radius + 0.05f, "edge before F");
            int before = door.SuccessCount;
            yield return Tap(Key.F);
            yield return WaitUntil(() => door.SuccessCount > before, 3f, "F accepted at the door edge");
            yield return WaitUntil(() => flow.Progress.BigDoor, 10f, "big door checked from the edge");
        }

        /// <summary>등록된 모든 목표 문구가 양피지 안전 영역(밀랍 봉인·오른쪽 장식 안쪽, 안쪽 테두리선 안)에 들어가고 다시 확인 안내와 겹치지 않는다.</summary>
        [UnityTest]
        public IEnumerator ObjectiveTexts_All_FitParchmentSafeArea_NoHintOverlap_ShortOnesUnchanged()
        {
            yield return LoadGiantRoom();
            var view = hud.ObjectiveView;
            var title = view.TitleLabel;
            var hint = view.HintLabel;
            var parchment = (RectTransform)title.rectTransform.parent;
            string original = view.Text;
            view.SetHint(Chapter0ObjectiveTexts.RecallHint); // 안내 문구가 채워진 상태에서 겹침을 본다
            var baseSize = title.rectTransform.sizeDelta;
            float baseFont = title.fontSize;
            var baseHint = hint.rectTransform.anchoredPosition;
            int checkedCount = 0, twoLines = 0;
            var report = new List<string>();
            try
            {
                foreach (var kv in Chapter0ObjectiveTexts.All.Concat(new[] { new KeyValuePair<string, string>("test.long", "목표: 아주 길게 늘어난 시험용 목표 문구가 양피지 안에서 두 줄로 나뉘는지 확인하자") }))
                {
                    view.SetText(kv.Value);
                    yield return null;
                    Assert.That(view.Text, Is.EqualTo(kv.Value), "logical text unchanged");
                    var t = InkIn(parchment, title);
                    var h = InkIn(parchment, hint);
                    var r = parchment.rect;
                    var safe = Rect.MinMaxRect(r.xMin + ObjectiveSafeLeft, r.yMax - ObjectiveFrameBottom, r.xMin + ObjectiveSafeRight, r.yMax - ObjectiveFrameTop);
                    report.Add($"{kv.Key} layout={view.Layout} font={title.fontSize} title={t} hint={h}");
                    Assert.That(t.xMin >= safe.xMin && t.xMax <= safe.xMax, Is.True, $"{kv.Key} '{kv.Value}' stays between seal and right ornament: {t} vs {safe}");
                    Assert.That(t.yMin >= safe.yMin && t.yMax <= safe.yMax, Is.True, $"{kv.Key} title inside inner frame: {t} vs {safe}");
                    Assert.That(h.yMin >= safe.yMin && h.yMax <= safe.yMax && h.xMin >= safe.xMin && h.xMax <= safe.xMax, Is.True, $"{kv.Key} hint inside inner frame: {h}");
                    Assert.That(t.yMin, Is.GreaterThanOrEqualTo(h.yMax), $"{kv.Key} title does not overlap the recall hint");
                    Assert.That(title.fontSize, Is.GreaterThanOrEqualTo(24f), kv.Key + " readable size");
                    Assert.That(title.isTextTruncated, Is.False, kv.Key + " not truncated");
                    if (view.Layout == ObjectiveView.TitleLayout.SingleLine)
                    {
                        Assert.That(title.fontSize, Is.EqualTo(baseFont), kv.Key + " short text keeps the approved size");
                        Assert.That(hint.rectTransform.anchoredPosition, Is.EqualTo(baseHint), kv.Key + " hint stays");
                    }
                    if (view.Layout == ObjectiveView.TitleLayout.TwoLines) { twoLines++; Assert.That(title.textInfo.lineCount, Is.EqualTo(2), kv.Key + " two lines"); }
                    checkedCount++;
                }
            }
            finally { view.SetText(original); }
            Debug.Log("[ObjectiveFit] " + string.Join("\n", report));
            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(10));
            Assert.That(twoLines, Is.GreaterThanOrEqualTo(1), "the long test text uses two lines");
            yield return null;
            Assert.That(title.fontSize, Is.EqualTo(baseFont));
            Assert.That(title.rectTransform.sizeDelta.y, Is.EqualTo(baseSize.y));
        }

        /// <summary>인벤토리: 접이식 자·티스푼 설명이 말줄임 없이 여러 줄로 다 보이고 패널 안에 있다. 두 아이템을 함께 가져도 행 영역 안이다.</summary>
        [UnityTest]
        public IEnumerator Inventory_Descriptions_Wrap_FullyVisible_InsidePanel()
        {
            yield return LoadGiantRoom();
            var ic = flow.InventoryController;
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Bridge), Is.True);
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "open (ruler)");
            yield return null;
            AssertRowsReadable(ic.View, 1);
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "close");

            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Teacup), Is.True);
            yield return null;
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "open (teaspoon)");
            yield return null;
            AssertRowsReadable(ic.View, 1); // 티스푼은 장착 칸
            Assert.That(ic.View.VisibleRowCount, Is.Zero, "nothing else held");
            Assert.That(ic.View.EquipRow.Item, Is.EqualTo(flow.TeaspoonItem));
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "ESC close");

            // 두 아이템을 함께 가진 경우(현재 흐름에는 없지만 행 배치 한계 확인)
            flow.PlayerInventory.Add(flow.RulerItem);
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => ic.IsOpen, 2f, "open (both)");
            yield return null;
            AssertRowsReadable(ic.View, 2);
            yield return Tap(Key.Tab);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "close");
        }

        /// <summary>장착 칸과 가진 물건 줄을 하나씩 골라, 펼친 설명 세 구역이 잘리지 않고 줄·패널 안에 있는지 본다.</summary>
        static void AssertRowsReadable(InventoryView view, int expectedRows)
        {
            var panel = view.Panel;
            var ids = new[] { view.EquipRow.Id }.Concat(view.Rows.Where(r => !r.IsRemoving).Select(r => r.Id)).Where(id => id != null).ToList();
            Assert.That(ids.Count, Is.EqualTo(expectedRows));
            var p = panel.rect;
            string selected = view.SelectedId;
            foreach (var id in ids)
            {
                view.Select(id);
                var row = view.RowOf(id);
                for (int i = 0; i < 20; i++) foreach (var r in view.Rows.Append(view.EquipRow)) r.Tick(0.05f); // 펼침 연출 끝까지
                Canvas.ForceUpdateCanvases();
                Assert.That(row.IsSelected && Mathf.Approximately(row.ExpandedHeight, InventoryRowView.DescriptionHeight), Is.True, id + " expanded");
                var desc = row.DescriptionLabel;
                desc.ForceMeshUpdate();
                Assert.That(desc.text.Replace('\n', ' '), Is.EqualTo(row.Item.description), "full description bound (line breaks only at spaces)");
                Assert.That(desc.textInfo.lineCount, Is.EqualTo(desc.text.Split('\n').Length), id + " no automatic break inside a word");
                Assert.That(desc.textInfo.lineCount, Is.LessThanOrEqualTo(2), id + " at most two lines");
                Assert.That(desc.textInfo.characterCount, Is.EqualTo(desc.text.Length), id + " every character laid out");
                Assert.That(desc.text.Split('\n').All(l => l.Length > 0 && !l.StartsWith(" ")), Is.True, id + " clean lines: " + desc.text);
                var details = RectIn(panel, row.Details);
                float above = float.MaxValue;
                foreach (var label in new[] { row.EffectLabel, desc, row.InfoLabel })
                {
                    label.ForceMeshUpdate();
                    Assert.That(label.isTextTruncated, Is.False, $"{id} {label.name} not truncated");
                    var d = BoundsIn(panel, label);
                    Assert.That(p.Contains(d.min) && p.Contains(d.max), Is.True, $"{id} {label.name} inside panel: {d} vs {p}");
                    Assert.That(d.yMin >= details.yMin - 0.5f && d.yMax <= details.yMax + 0.5f && d.xMax <= details.xMax + 0.5f, Is.True, $"{id} {label.name} inside the opened area: {d} vs {details}");
                    Assert.That(d.yMax, Is.LessThanOrEqualTo(above + 0.5f), $"{id} {label.name} below the previous text");
                    above = d.yMin;
                }
                var n = BoundsIn(panel, row.NameLabel);
                Assert.That(n.yMin, Is.GreaterThanOrEqualTo(details.yMax - 0.5f), id + " name above the description");
                Assert.That(n.xMax, Is.LessThan(BoundsIn(panel, row.CountLabel).xMin), id + " name and count apart");
            }
            view.Select(selected);
        }

        const float ObjectiveSafeLeft = 80f, ObjectiveSafeRight = 605f, ObjectiveFrameTop = 21f, ObjectiveFrameBottom = 144f;

        static Rect BoundsIn(RectTransform space, TMPro.TMP_Text t)
        {
            t.ForceMeshUpdate();
            var b = t.textBounds;
            var a = space.InverseTransformPoint(t.transform.TransformPoint(b.min));
            var c = space.InverseTransformPoint(t.transform.TransformPoint(b.max));
            return Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
        }

        /// <summary>보이는 글자 잉크 영역(글리프 크기 기준, 셰이더 여백 제외)을 space 좌표로.</summary>
        static Rect InkIn(RectTransform space, TMPro.TMP_Text t)
        {
            t.ForceMeshUpdate();
            var info = t.textInfo;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible || ch.textElement == null) continue;
                var m = ch.textElement.glyph.metrics;
                float left = ch.origin + m.horizontalBearingX * ch.scale;
                float top = ch.baseLine + m.horizontalBearingY * ch.scale;
                foreach (var p in new[] { new Vector3(left, top - m.height * ch.scale), new Vector3(left + m.width * ch.scale, top) })
                {
                    var q = space.InverseTransformPoint(t.transform.TransformPoint(p));
                    xMin = Mathf.Min(xMin, q.x); xMax = Mathf.Max(xMax, q.x); yMin = Mathf.Min(yMin, q.y); yMax = Mathf.Max(yMax, q.y);
                }
            }
            return xMin > xMax ? default : Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        static Rect RectIn(RectTransform space, RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var a = space.InverseTransformPoint(corners[0]);
            var c = space.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, c.x), Mathf.Min(a.y, c.y), Mathf.Max(a.x, c.x), Mathf.Max(a.y, c.y));
        }

        /// <summary>
        /// 침수 뒤 원형 탁자 투명벽: 그대로 켜져 있고(24개, 고리가 닫혀 있음) 물에 빠지면(개발용 순간 이동) 탁자 위 안전 지점으로 복구되며 진행·인벤토리가 유지된다.
        /// 사용자 검수에서는 벽 때문에 직접 떨어질 수 없어 '해당 없음'으로 분류된 항목을 자동 테스트로 확인한다.
        /// </summary>
        [UnityTest]
        public IEnumerator Flood_TableWallsKept_WaterFallRecovers_ProgressAndInventoryKept()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Teaspoon), Is.True);
            yield return Frames(3);
            var walls = GameObject.Find("GiantRoom/FloodedState/InvisibleWalls_RoundTable_Flooded");
            Assert.That(walls, Is.Not.Null);
            Assert.That(walls.activeInHierarchy, Is.True, "flooded table walls on after the flood");
            var cols = walls.GetComponentsInChildren<BoxCollider>();
            Assert.That(cols.Length, Is.EqualTo(24));
            Vector3 center = Vector3.zero;
            foreach (var c in cols) { Assert.That(c.enabled && !c.isTrigger, Is.True, c.name); center += c.bounds.center; }
            center /= cols.Length;
            var ordered = cols.OrderBy(c => Mathf.Atan2(c.bounds.center.z - center.z, c.bounds.center.x - center.x)).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                var a = ordered[i];
                var b = ordered[(i + 1) % ordered.Count];
                float gap = Vector3.Distance(Flat(a.transform.position), Flat(b.transform.position));
                Assert.That(gap, Is.LessThan(a.size.x * a.transform.lossyScale.x + 0.05f), $"no gap between {a.name} and {b.name}");
            }
            Assert.That(Flat(flow.FloodSafeSpot.position - center).magnitude, Is.LessThan(Flat(cols[0].transform.position - center).magnitude), "safe spot inside the ring");
            Assert.That(flow.PlayerInventory.Has(flow.TeaspoonItem), Is.False);

            int n = recovery.RecoveryCount;
            foreach (var water in new[] { new Vector3(-30f, -9.5f, 33f), new Vector3(-44f, -9.5f, 45f), new Vector3(-20f, -9.5f, 20f) })
            {
                Teleport(water, 0f);
                yield return WaitUntil(() => recovery.RecoveryCount > n && !recovery.IsRecovering && !gate.IsBlocked, 20f, "water recovery from " + water);
                n = recovery.RecoveryCount;
                var feet = player.transform.position;
                Assert.That(feet.y, Is.GreaterThan(flow.FloodHazardY), "back above the water");
                Assert.That(Flat(feet - center).magnitude, Is.LessThan(Flat(cols[0].transform.position - center).magnitude), "back inside the table ring");
                Assert.That(flow.Progress.Flooded && flow.Progress.CookieEaten && !flow.Progress.TeaspoonAcquired, Is.True, "progress kept");
                Assert.That(walls.activeInHierarchy, Is.True, "walls still on");
                // 같은 지점 반복 복구 감지(5초 안 2회면 자동 복구 중단, 기존 설계)에 걸리지 않게 실제 플레이처럼 간격을 둔다.
                yield return new WaitForSeconds(recovery.Settings.repeatWindow + 0.5f);
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// 화면비별 HUD 배치 확인과 비교 캡처(측정용, 기본 실행 제외): 목표 안내(긴 문구)와 인벤토리(설명 두 줄 이상)를 16:9·16:10·4:3·21:9·1280x720에서 렌더링해 PNG로 남기고,
        /// 패널·목표 안내가 화면 안에 있는지 확인한다. '수정 전' 캡처는 이전 배치 값(제목 36px 한 줄·넘침 허용, 행 104/간격 112)을 그대로 재현한 것이다.
        /// </summary>
        [UnityTest, Explicit("captures"), Category("Measurement")]
        public IEnumerator HudCaptures_AllAspects()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Bridge), Is.True);
            yield return Frames(5);
            hud.ObjectiveView.SetAlpha(1f);
            const string longText = "목표: 자를 이용해 건널 수 있는 곳을 찾자";
            string dir = "C:/UnityProjects/_Verification/Step15/shots/giantroom";
            System.IO.Directory.CreateDirectory(dir);
            var ic = flow.InventoryController;
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
            var main = Camera.main;
            var camGo = new GameObject("Test_CaptureCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.enabled = false;
            try
            {
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
                // '수정 전' 재현은 행 크기를 바꾸므로 맨 마지막에 한 번만 찍는다.
                var shots = new[] { (1920, 1080, "after"), (1920, 1200, "after"), (1024, 768, "after"), (2560, 1080, "after"), (1280, 720, "after"), (1920, 1080, "before") };
                foreach (var (w, h, shotMode) in shots)
                {
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    foreach (var mode in new[] { shotMode })
                    {
                        // 목표 안내
                        if (ic.IsOpen) { yield return Tap(Key.Tab); yield return WaitUntil(() => !ic.IsOpen, 2f, "close"); }
                        hud.ObjectiveView.SetText(longText);
                        if (mode == "before") ReproduceOldObjective(hud.ObjectiveView);
                        yield return Frames(3);
                        Canvas.ForceUpdateCanvases();
                        hud.ObjectiveView.SetAlpha(1f); // 표시 시간이 지나 흐려진 경우에도 캡처에는 보이게
                        AssertInsideCanvas(hud.ObjectiveView.TitleLabel.rectTransform.parent as RectTransform, $"objective {w}x{h}");
                        Save(cam, rt, $"{dir}/objective_{mode}_{w}x{h}.png");
                        if (mode == "before") { hud.ObjectiveView.SetText(""); hud.ObjectiveView.SetText(longText); }
                        // 인벤토리
                        yield return Tap(Key.Tab);
                        yield return WaitUntil(() => ic.IsOpen, 2f, "open");
                        yield return new WaitForSecondsRealtime(0.5f); // 열기 연출 끝
                        Canvas.ForceUpdateCanvases();
                        AssertInsideCanvas(ic.View.Panel, $"inventory {w}x{h}");
                        Save(cam, rt, $"{dir}/inventory_{mode}_{w}x{h}.png");
                        yield return Tap(Key.Tab);
                        yield return WaitUntil(() => !ic.IsOpen, 2f, "close");
                    }
                    cam.targetTexture = null;
                    rt.Release();
                    UnityEngine.Object.Destroy(rt);
                }
            }
            finally
            {
                foreach (var c in canvases) if (c != null) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
                UnityEngine.Object.Destroy(camGo);
            }
        }

        static void ReproduceOldObjective(ObjectiveView view)
        {
            var t = view.TitleLabel;
            t.text = "목표: 자를 이용해 건널 수 있는 곳을 찾자";
            t.fontSize = 36f;
            t.rectTransform.sizeDelta = new Vector2(520f, 48f);
            t.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            t.overflowMode = TMPro.TextOverflowModes.Overflow;
        }

        static void AssertInsideCanvas(RectTransform rt, string what)
        {
            var canvas = rt.GetComponentInParent<Canvas>().rootCanvas;
            var space = (RectTransform)canvas.transform;
            var r = RectIn(space, rt);
            var c = space.rect;
            Assert.That(r.xMin >= c.xMin - 0.5f && r.xMax <= c.xMax + 0.5f && r.yMin >= c.yMin - 0.5f && r.yMax <= c.yMax + 0.5f, Is.True, $"{what}: {r} inside canvas {c}");
        }

        static void Save(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
        }

        // ------------------------------------------------------------------ 측정(수동 실행): 쿠키 상호작용 프레임 시간

        /// <summary>
        /// 7-2 사용자 검수 "쿠키 먹을 때 순간 렉" 재현 시도. 실제 F 입력부터 쿠키 대사가 끝날 때까지 프레임마다 실제 시간(Stopwatch)·GC 횟수를 남긴다.
        /// 회차: 첫 회(글자 아틀라스 비움: 빌드 첫 실행처럼 새 글자 생성) → 반복 2회(아틀라스 유지). 맵 상태 재적용 비용도 따로 잰다.
        /// 결과는 _Verification 폴더 파일로 남기고 단언은 하지 않는다(측정용, 기본 실행 제외).
        /// </summary>
        /// 주의: 첫 회는 에디터의 동적 글꼴 에셋(NotoSansKR SDF)의 생성 글자를 비운다. 이 글꼴 파일은 커밋 대상이 아니며(빌드 때 비움 설정) 검증 절차가 실행 뒤 원래 파일로 되돌린다.
        /// 결과는 저장소 밖 검증 폴더(_Verification)에 쓴다.
        [UnityTest, Explicit("measurement only"), Category("Measurement")]
        public IEnumerator CookiePerf_Measure()
        {
            Time.captureDeltaTime = 0f;
            var report = new System.Text.StringBuilder();
            report.AppendLine($"Cookie interaction frame-time measurement {DateTime.Now:yyyy-MM-dd HH:mm} (Editor PlayMode, {Screen.width}x{Screen.height}, vSync {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate})");
            string[] runs = { "cold-glyphs", "warm-1", "warm-2" };
            foreach (var run in runs)
            {
                // 첫 회는 글자 아틀라스를 비우고 씬을 불러온다(빌드 첫 실행과 같은 조건, 스테이지 시작의 글자 미리 만들기도 포함).
                if (run == runs[0])
                    foreach (var f in Resources.FindObjectsOfTypeAll<TMPro.TMP_FontAsset>().Where(f => f.atlasPopulationMode == TMPro.AtlasPopulationMode.Dynamic))
                        f.ClearFontAssetData(true);
                yield return LoadGiantRoom();
                var pre = GlyphPrewarm.LastResult;
                report.AppendLine($"[{run}] stage-start glyph prewarm: {pre.characters} chars, {pre.added} added, {pre.ms:F1} ms (during arrival blackout)");
                Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Cookie), Is.True);
                yield return Frames(30);
                // 맵 상태 재적용 비용(같은 상태를 다시 적용: 쿠키 확정이 부르는 경로와 같다)
                var swApply = System.Diagnostics.Stopwatch.StartNew();
                flow.View.Apply(flow.View.Current);
                swApply.Stop();
                var swState = System.Diagnostics.Stopwatch.StartNew();
                mapState.SetState(mapState.flooded, mapState.bridgePlaced);
                swState.Stop();
                yield return StandAt(flow.InteractionTargets.cookie);
                yield return Frames(30);
                var frames = new List<(int frame, double ms, int gc, string ev)>();
                string pending = null;
                void OnChanged(string what) => pending = (pending == null ? "" : pending + ";") + "progress:" + what;
                flow.Progress.Changed += OnChanged;
                int seqBefore = sequencesStarted.Count;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                double last = 0;
                int gc0 = GC.CollectionCount(0);
                Press(Key.F);
                bool released = false;
                float cap = Time.realtimeSinceStartup + 30f;
                while (Time.realtimeSinceStartup < cap)
                {
                    yield return null;
                    if (!released) { Release(Key.F); released = true; }
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (sequencesStarted.Count > seqBefore) { pending = (pending == null ? "" : pending + ";") + "line:" + sequencesStarted[sequencesStarted.Count - 1]; seqBefore = sequencesStarted.Count; }
                    frames.Add((Time.frameCount, now - last, GC.CollectionCount(0) - gc0, pending));
                    pending = null;
                    last = now;
                    if (flow.Progress.CookieEaten && Idle && frames.Count > 10) break;
                }
                flow.Progress.Changed -= OnChanged;
                var ordered = frames.Select(f => f.ms).OrderBy(x => x).ToList();
                double p50 = ordered[ordered.Count / 2], p95 = ordered[(int)(ordered.Count * 0.95)];
                var worst = frames.OrderByDescending(f => f.ms).Take(5).ToList();
                report.AppendLine($"[{run}] frames {frames.Count}, total {sw.Elapsed.TotalMilliseconds:F0} ms, median {p50:F1} ms, p95 {p95:F1} ms, max {ordered[ordered.Count - 1]:F1} ms, >50ms frames {frames.Count(f => f.ms > 50)}, gen0 GCs {frames[frames.Count - 1].gc}; view.Apply(same) {swApply.Elapsed.TotalMilliseconds:F2} ms, GiantRoomState.SetState(same) {swState.Elapsed.TotalMilliseconds:F2} ms");
                foreach (var w in worst)
                {
                    int i = frames.FindIndex(f => f.frame == w.frame);
                    string near = string.Join(" ", frames.Skip(Math.Max(0, i - 2)).Take(3).Where(f => f.ev != null).Select(f => $"[{f.frame}:{f.ev}]"));
                    report.AppendLine($"    worst frame {w.frame} (#{i}) {w.ms:F1} ms; events at/before: {near}");
                }
                foreach (var f in frames.Where(f => f.ev != null)) report.AppendLine($"    event frame {f.frame}: {f.ms:F1} ms {f.ev}");
            }
            System.IO.Directory.CreateDirectory("C:/UnityProjects/_Verification/Step7_2/perf");
            System.IO.File.WriteAllText($"C:/UnityProjects/_Verification/Step7_2/perf/cookie_{DateTime.Now:HHmmss}.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        /// <summary>Step 16 최종 값 회귀: 실제 입력으로 걷기·달리기 속도가 나오고, 전투가 없는 씬에서 공격·회피는 시작되지 않으며, 주요 자리에서 3.2m 카메라가 지형 안에 들어가지 않는다.</summary>
        [UnityTest]
        public IEnumerator Step16FinalTuning_WalkRun_NoCombat_CameraOutsideGeometry()
        {
            yield return LoadGiantRoom();
            yield return WaitIdle("arrival done");
            var combat = player.GetComponent<AlicesLastHope.Combat.PlayerCombat>();
            var tools = UnityEngine.Object.FindFirstObjectByType<AlicesLastHope.Dev.DevGiantRoomTools>();
            Assert.That(camCtl.Tuning.distance, Is.EqualTo(3.2f).Within(1e-4f), "approved camera distance (DD-155)");

            float walk = 0f, run = 0f;
            Press(Key.W);
            for (int i = 0; i < 60; i++) { yield return null; walk = Mathf.Max(walk, player.HorizontalSpeed); }
            Press(Key.LeftShift);
            for (int i = 0; i < 60; i++) { yield return null; run = Mathf.Max(run, player.HorizontalSpeed); }
            Release(Key.W, Key.LeftShift);
            yield return Frames(40);
            Assert.That(walk, Is.EqualTo(1.6f).Within(0.05f), "real input reaches the approved walk speed");
            Assert.That(run, Is.EqualTo(6f).Within(0.1f), "real input reaches the approved run speed");

            Vector3 stood = player.transform.position;
            yield return Tap(Key.R);
            yield return Frames(10);
            Assert.That(combat.State, Is.EqualTo(AlicesLastHope.Combat.CombatAction.None), "no dodge without a combat policy");
            Assert.That(Vector3.Distance(player.transform.position, stood), Is.LessThan(0.05f));

            var log = new List<string>();
            var inside = new List<string>();
            foreach (var spot in tools.Spots)
                for (int k = 0; k < 4; k++)
                {
                    player.Teleport(spot.position + Vector3.up * 0.05f, spot.yaw);
                    camCtl.SnapBehind(spot.yaw + k * 90f);
                    yield return Frames(45);
                    Vector3 cam = Camera.main.transform.position;
                    float d = Vector3.Distance(cam, camCtl.Pivot.position);
                    log.Add($"{spot.name} +{k * 90}: camera {d:F2} m");
                    if (Physics.CheckSphere(cam, 0.05f, 1, QueryTriggerInteraction.Ignore)) inside.Add(log[^1]);
                    Assert.That(d, Is.LessThan(3.2f + 0.15f), log[^1]);
                }
            Debug.Log($"[Measure] giant room walk {walk:F2} run {run:F2}; " + string.Join("; ", log));
            TestContext.WriteLine($"[Measure] giant room walk {walk:F2} run {run:F2}; " + string.Join("; ", log));
            Assert.That(inside, Is.Empty, "camera inside geometry");
            Assert.That(recovery.RecoveryCount, Is.Zero, "every spot is stable");

            // 단계 이동 키(U/H/Y)는 이동·카메라 비교 키와 같다. 이 씬에서는 단계 이동만 한다
            var compare = player.GetComponentInChildren<AlicesLastHope.Dev.DevLocomotionCompare>();
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.U);
            Assert.That(tools.LastAction, Does.Contain("Doors"));
            Assert.That(camCtl.DesiredRadius, Is.EqualTo(3.2f).Within(1e-4f), "Ctrl+Shift+U does not change the camera here");
            yield return WaitIdle("doors stage");
            yield return Frames(30);
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.H);
            Assert.That((compare.RunCandidate, compare.WalkCandidate), Is.EqualTo((0, 0)), "Ctrl+Shift+H does not change the run here");
        }

        [UnityTest]
        public IEnumerator StageLoad_RaisesPriority_RestoresIt_ShowsLoadingNoticeOnlyWhileLoading()
        {
            Time.captureDeltaTime = 0f; // 실제 시간으로 지연 판정
            var before = Application.backgroundLoadingPriority;
            Assert.That(before, Is.Not.EqualTo(ThreadPriority.High), "precondition: project default is lower than High");
            float start = Time.realtimeSinceStartup;
            var op = StageSceneLoader.LoadSingle(GiantRoomPath);
            Assert.That(op, Is.Not.Null);
            Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(ThreadPriority.High), "raised during the stage load");
            var indicator = StageLoadingIndicator.Current;
            Assert.That(indicator, Is.Not.Null);
            Assert.That(indicator.IsShowing, Is.False, "not shown at once");
            bool shown = false;
            float shownAt = -1f;
            while (!op.isDone)
            {
                if (Time.realtimeSinceStartup - start > 120f) Assert.Fail("load timeout");
                if (StageLoadingIndicator.Current != null && StageLoadingIndicator.Current.IsShowing && !shown) { shown = true; shownAt = Time.realtimeSinceStartup - start; }
                yield return null;
            }
            float total = Time.realtimeSinceStartup - start;
            yield return null;
            yield return null;
            Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(before), "restored after the load");
            Assert.That(StageLoadingIndicator.Current, Is.Null, "indicator removed after the load");
            if (total > StageSceneLoader.LoadingNoticeDelay + 0.3f) Assert.That(shown, Is.True, $"shown for a {total:F2} s load");
            Debug.Log($"[Step7-2 load] Giant Room LoadSingle {total:F2} s, loading notice at {shownAt:F2} s");
        }
    }
}
#endif
