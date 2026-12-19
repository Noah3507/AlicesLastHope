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

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        int loads, meadowLoads;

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
            SceneManager.sceneLoaded += OnSceneLoaded;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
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
            yield return Tap(Key.I);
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

            // 자 줍기(F) → 알림 → 튜토리얼 안내 → I 열기 → 안내 → ESC 닫기
            Assert.That(flow.View.FieldRuler.activeInHierarchy, Is.True);
            yield return PressF(t.ruler);
            yield return WaitUntil(() => flow.Notices.NoticeActive && flow.Notices.NoticeText == GiantRoomFlow.RulerNotice, 5f, "ruler notice");
            Assert.That(flow.View.FieldRuler.activeInHierarchy, Is.False, "field ruler hidden");
            Assert.That(inv.Has(flow.RulerItem) && inv.IsUnlocked, Is.True, "ruler in the unlocked inventory");
            string expectedObjective = branch == 1 ? Chapter0ObjectiveIds.GiantRoomReturnToTable : Chapter0ObjectiveIds.GiantRoomFindCrossing;
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(expectedObjective));
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialOpenHint, 10f, "open hint");
            Assert.That(gate.IsBlocked, Is.True, "tutorial keeps movement blocked");
            yield return Tap(Key.I);
            yield return WaitUntil(() => ic.IsOpen, 2f, "inventory open by I");
            var rows = ic.View.Rows.Where(r => r.gameObject.activeSelf).ToArray();
            Assert.That(rows.Length, Is.EqualTo(1));
            Assert.That(rows[0].Item, Is.EqualTo(flow.RulerItem));
            Assert.That(rows[0].ShowsNew, Is.True, "NEW badge on the first open after pickup");
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialInfoHint, 2f, "info hint");
            yield return WaitUntil(() => flow.Notices.HintText == GiantRoomFlow.TutorialCloseHint, 6f, "close hint");
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "ESC closes");
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Requested));
            yield return WaitIdle("tutorial end");
            Assert.That(flow.Progress.InventoryTutorialDone, Is.True);
            Assert.That(flow.Notices.HintActive, Is.False, "hint hidden");
            // 두 번째 열기: NEW 없음, I로 닫기
            yield return Tap(Key.I);
            yield return WaitUntil(() => ic.IsOpen, 2f, "reopen");
            Assert.That(ic.View.Rows.Where(r => r.gameObject.activeSelf).All(r => !r.ShowsNew), Is.True, "NEW only on the first open");
            Assert.That(gate.IsBlocked, Is.True, "open inventory blocks gameplay input");
            yield return Tap(Key.I);
            yield return WaitUntil(() => !ic.IsOpen && !gate.IsBlocked, 2f, "I closes");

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

        // ------------------------------------------------------------------ 절망 → 쿠키 → 물약 → 침수 → 티스푼 → 티컵 → 탈출 → 새 게임

        [UnityTest]
        public IEnumerator Despair_Cookie_Potion_Flood_Teaspoon_Teacup_Escape_NewGame()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Despair), Is.True, "setup: doors, ruler, bridge (commit methods)");
            yield return null;
            var d = flow.Dialogues;
            var t = flow.InteractionTargets;
            var cc = player.GetComponent<CharacterController>();
            var size = (player.transform.localScale, cc.height, cc.radius, cc.center, cc.stepOffset);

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
            yield return WaitIdle("teaspoon");

            // 티컵 → 자동 이동 → 대사 → 흰 화면/암전 → 완료 화면 → Enter → 초원 새 게임
            Vector3 cupStart = flow.Teacup.position;
            yield return PressF(t.teacup);
            yield return WaitUntil(() => flow.TeacupRideCompleted, 60f, "teacup ride");
            Assert.That(flow.TeacupRideDistance, Is.GreaterThan(20f), "cup actually travelled");
            Assert.That(Vector3.Distance(flow.Teacup.position, cupStart), Is.GreaterThan(20f));
            Assert.That(Vector3.Distance(new Vector3(flow.Teacup.position.x, 0, flow.Teacup.position.z), new Vector3(flow.MainDoor.position.x, 0, flow.MainDoor.position.z)), Is.LessThan(0.5f), "reached the main door");
            yield return AdvanceManualDialogue(d.escape);
            yield return WaitUntil(() => flow.WaitingForNewGame && flow.Completion.CompletionVisible, 20f, "completion screen");
            Assert.That(flow.Progress.Escaped && GameSessionState.GiantRoomCompleted, Is.True);
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
            Assert.That((player.transform.localScale, cc.height, cc.radius, cc.center, cc.stepOffset), Is.EqualTo(size), "Alice size unchanged after the ride");
            yield return Frames(10);
            yield return Tap(Key.Enter);
            yield return WaitUntil(() => meadowLoads > 0, 120f, "meadow new game");
            Assert.That(GameSessionState.OpeningSeen, Is.False, "new game from the meadow (opening plays again)");
            Assert.That(GameSessionState.GiantRoomCompleted, Is.False);
        }

        // ------------------------------------------------------------------ 인벤토리 입력 소유·ESC 중복 처리 없음

        [UnityTest]
        public IEnumerator Inventory_I_Esc_Ownership_ForcedCloseOnRecovery_NoCursorUnlock()
        {
            yield return LoadGiantRoom();
            Assert.That(flow.DevAdvanceTo(GiantRoomFlow.DevStage.Bridge), Is.True, "setup: ruler acquired, tutorial done");
            yield return null;
            var ic = flow.InventoryController;
            var cursor = Cursor.lockState;
            yield return Tap(Key.I);
            yield return WaitUntil(() => ic.IsOpen, 2f, "open");
            Assert.That(EscapeKeyClaim.IsClaimed, Is.True, "inventory owns ESC while open");
            Assert.That(flow.InteractionTargets.bridge.IsAvailable, Is.False, "no interactions while open");
            yield return Tap(Key.Escape);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "ESC close");
            yield return Frames(2);
            Assert.That(Cursor.lockState, Is.EqualTo(cursor), "ESC closing the inventory does not also unlock the cursor");
            Assert.That(EscapeKeyClaim.IsClaimed, Is.False);

            yield return Tap(Key.I);
            yield return WaitUntil(() => ic.IsOpen, 2f, "reopen");
            recovery.RequestRecovery(FallRecoveryReason.Manual);
            yield return WaitUntil(() => !ic.IsOpen, 2f, "forced close by recovery");
            Assert.That(ic.LastCloseReason, Is.EqualTo(InventoryCloseReason.Forced));
            yield return WaitUntil(() => !recovery.IsRecovering && !gate.IsBlocked, 20f, "recovery end");
            Assert.That(flow.PlayerInventory.Has(flow.RulerItem), Is.True, "inventory kept through recovery");
            Assert.That(flow.Progress.RulerAcquired, Is.True);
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
