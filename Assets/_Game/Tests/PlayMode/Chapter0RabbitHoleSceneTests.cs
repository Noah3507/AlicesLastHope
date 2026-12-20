#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 6단계 숲 진입 대사와 토끼굴 진입 연출을 실제 초원 씬(실제 볼륨 81개 상자, 실제 토끼굴 대상·지형·투명벽, 실제 대사·페이드 값)으로 검증한다.
    /// 숲 판정 경계는 플레이어 루트 기준이므로 측정한 최근접 거리(Chapter0ForestEntryTrigger.DistanceTo)로 시작 위치를 고른다.
    /// 모든 대기는 실제 시간 상한을 두고 실패 시 상태를 남긴다.
    /// </summary>
    public sealed class Chapter0RabbitHoleSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string GameplaySamplePath = "Assets/_Game/Data/Dialogue/Dev/DevDialogue_GameplaySample.asset";
        const string ForestPath = "Assets/_Game/Data/Dialogue/Chapter0_Forest.asset";
        const string RabbitHolePath = "Assets/_Game/Data/Dialogue/Chapter0_RabbitHole.asset";
        const float RoadCenterZ = -3.29f; // 이동 튜토리얼 종료선 마커 z(흙길 회랑 안)
        const float WallStopDistance = 1.81f; // 요청서 4장: 토끼굴 벽에 막혀 멈추는 중심 거리

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        int loads;
        int giantRoomLoads;
        Chapter0Director grDirector;
        GameHud grHud;
        DialogueRunner grRunner;
        GameplayInputGate grGate;

        Chapter0Director director;
        GameHud hud;
        InteractPromptView view;
        PlayerInteractor interactor;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        FallRecovery recovery;
        DialogueRunner runner;
        Chapter0RabbitHoleEntry entry;
        Chapter0ForestEntryTrigger forest;
        PlayerCameraController camCtl;
        Interactable hole;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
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
            loads = 0;
            giantRoomLoads = 0;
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
                var empty = SceneManager.CreateScene("RabbitHoleSceneTestEmpty_" + Time.frameCount);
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
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUpInput()
        {
            try
            {
                if (fixtureActive) { fixtureActive = false; input.TearDown(); }
            }
            finally
            {
                InputFixtureActions.Restore();
            }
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

        static List<T> AllInScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToList();

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == GiantRoomPath)
            {
                giantRoomLoads++;
                grDirector = InScene<Chapter0Director>(scene);
                grHud = InScene<GameHud>(scene);
                grRunner = InScene<DialogueRunner>(scene);
                var grPlayer = InScene<PlayerController>(scene);
                grGate = grPlayer != null ? grPlayer.GetComponent<GameplayInputGate>() : null;
                var grReader = grPlayer != null ? grPlayer.GetComponent<PlayerInputReader>() : null;
                if (grReader != null) grReader.InputAllowedOverride = true;
                if (grRunner != null) grRunner.FocusOverride = true;
                return;
            }
            if (scene.path != ScenePath) return;
            loads++;
            director = InScene<Chapter0Director>(scene);
            hud = InScene<GameHud>(scene);
            view = hud != null ? hud.InteractPromptView : null;
            player = InScene<PlayerController>(scene);
            interactor = player != null ? player.GetComponent<PlayerInteractor>() : null;
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            runner = InScene<DialogueRunner>(scene);
            entry = InScene<Chapter0RabbitHoleEntry>(scene);
            forest = InScene<Chapter0ForestEntryTrigger>(scene);
            camCtl = InScene<PlayerCameraController>(scene);
            hole = entry != null ? entry.Target : null;
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null) runner.FocusOverride = true;
        }

        IEnumerator Load(bool openingSeen = true)
        {
            if (openingSeen) GameSessionState.MarkOpeningSeen();
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            float start = Time.realtimeSinceStartup;
            while (!op.isDone)
            {
                if (Time.realtimeSinceStartup - start > 30f) Assert.Fail("meadow scene did not load within 30 s real time");
                yield return null;
            }
            Assert.That(director, Is.Not.Null);
            Assert.That(entry, Is.Not.Null, "Chapter0RabbitHoleEntry in the meadow");
            Assert.That(forest, Is.Not.Null, "Chapter0ForestEntryTrigger in the meadow");
        }

        IEnumerator LoadToFreeControl()
        {
            yield return Load();
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "free control");
            yield return Frames(3);
        }

        string Diag()
        {
            string e = entry != null ? $"entry={entry.State}/{entry.Result} issue='{entry.LastIssue}' begins={entry.BeginCount} transitions={entry.TransitionRequestCount}" : "no entry";
            string f = forest != null ? $"forest d={forest.CurrentDistance:F2} thr={forest.EntryThreshold:F2} attempts={forest.PlayAttempts} issue='{forest.LastIssue}'" : "no forest";
            string d = director != null ? $"started={director.HasGameplayStarted} restarting={director.IsRestarting} load={director.IsLoadRequested} progress=({director.Progress})" : "no director";
            string i = interactor != null ? $"displayed={(interactor.DisplayedTarget != null ? interactor.DisplayedTarget.name : "-")} last='{interactor.LastResult}'" : "no interactor";
            string r = runner != null ? $"dialogue={runner.State} seq={(runner.CurrentSequence != null ? runner.CurrentSequence.sequenceId : "-")} line {runner.LineIndex}" : "no runner";
            string p = player != null ? $"pos={player.transform.position}" : "";
            return $"{e}; {f}; {d}; {i}; {r}; alpha={(hud != null ? hud.ScreenFader.Alpha : -1f):F2}; gate=[{(gate != null ? gate.DescribeOwners() : "none")}]; {p}; frame={Time.frameCount}";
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

        static Vector3 Ground(float x, float z)
        {
            Assert.That(Physics.Raycast(new Vector3(x, 40f, z), Vector3.down, out var hit, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, $"ground at ({x}, {z})");
            return hit.point;
        }

        /// <summary>z 선을 따라 동쪽(+x)에서 서쪽으로 0.05m씩 가며 숲 최근접 거리가 처음 target 이하가 되는 x(그 지점의 거리 ≈ target).</summary>
        float XAtDistance(float z, float target)
        {
            for (float x = 40f; x >= -45f; x -= 0.05f)
                if (forest.DistanceTo(Ground(x, z)) <= target) return x;
            Assert.Fail($"no x with forest distance {target} at z {z}");
            return 0f;
        }

        void Place(Vector3 feet, float yaw)
        {
            player.Teleport(feet + Vector3.up * 0.02f, yaw);
            if (camCtl != null) camCtl.SnapBehind(yaw);
        }

        // ------------------------------------------------------------------ 19. 배치·설정

        [UnityTest]
        public IEnumerator Scene_RabbitHoleTarget_And_ForestTrigger_Wired_SinglePlacement()
        {
            yield return LoadToFreeControl();
            var scene = SceneManager.GetActiveScene();
            var targets = AllInScene<Interactable>(scene);
            Assert.That(targets.Count, Is.EqualTo(1), "only the rabbit hole target is placed");
            Assert.That(AllInScene<Chapter0RabbitHoleEntry>(scene).Count, Is.EqualTo(1));
            Assert.That(AllInScene<Chapter0ForestEntryTrigger>(scene).Count, Is.EqualTo(1));
            Assert.That(hole, Is.SameAs(targets[0]));
            Assert.That(hole.name, Is.EqualTo("RabbitHoleInteraction"));
            Assert.That(hole.transform.parent.name, Is.EqualTo("GameFlow"));
            var spot = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).First(t => t.name == "RabbitHole_Spot");
            Assert.That(Vector3.Distance(hole.transform.position, spot.position), Is.LessThan(1e-4f), "placed at RabbitHole_Spot");
            Assert.That(hole.PromptText, Is.EqualTo("토끼굴 들어가기"));
            Assert.That(hole.ApproachRadius, Is.EqualTo(3f));
            Assert.That(hole.HeightBelow, Is.EqualTo(0.5f));
            Assert.That(hole.HeightAbove, Is.EqualTo(2.5f));
            Assert.That(hole.RequireCameraAim || hole.RequireLineOfSight || hole.SingleUse, Is.False);
            Assert.That(hole.IsAvailable, Is.True, "offered at runtime once the entry registered its handler");
            Assert.That(hole.RequestHandler, Is.Not.Null);
            // 씬 저장값(interactable 꺼짐)은 EditMode Chapter0ForestRabbitHoleDataTests에서 씬 파일로 확인한다(실행 중에는 연출이 켠다).

            Assert.That(director.RabbitHoleEntry, Is.SameAs(entry));
            Assert.That(entry.Sequence, Is.SameAs(AssetDatabase.LoadAssetAtPath<DialogueSequence>(RabbitHolePath)));
            Assert.That(entry.FadeStartLineId, Is.EqualTo("C0-RH-02"));
            Assert.That(entry.FallFadeOutSeconds, Is.EqualTo(1f));
            Assert.That(entry.BlackoutHoldSeconds, Is.EqualTo(3f));
            var so = new SerializedObject(entry);
            Assert.That(so.FindProperty("dialogueRunner").objectReferenceValue, Is.SameAs(runner));
            Assert.That(so.FindProperty("fader").objectReferenceValue, Is.SameAs(hud.ScreenFader));
            Assert.That(so.FindProperty("inputGate").objectReferenceValue, Is.SameAs(gate));
            Assert.That(so.FindProperty("recovery").objectReferenceValue, Is.SameAs(recovery));
            Assert.That(so.FindProperty("lockOn").objectReferenceValue, Is.Not.Null);
            Assert.That(so.FindProperty("director").objectReferenceValue, Is.SameAs(director));

            var volumeGo = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Forest_DarkVolume").gameObject;
            Assert.That(forest.ColliderCount, Is.EqualTo(81), "all colliders on the forest volume");
            Assert.That(forest.BlendDistance, Is.EqualTo(volumeGo.GetComponent<Volume>().blendDistance), "read from the Volume");
            Assert.That(forest.BlendDistance, Is.EqualTo(14f));
            Assert.That(forest.EntryDistanceOffset, Is.EqualTo(0f), "temporary offset 0");
            Assert.That(forest.Sequence, Is.SameAs(AssetDatabase.LoadAssetAtPath<DialogueSequence>(ForestPath)));
            Assert.That(forest.DistanceTo(hole.transform.position), Is.EqualTo(0f), "rabbit hole inside the forest volume");
            // 측정한 효과 시작 경계(흙길, 발 위치 기준 최근접 거리 = blendDistance 14): z = -3.3에서 x ≈ -12.02
            Assert.That(forest.DistanceTo(Ground(-12.1f, -3.3f)), Is.LessThanOrEqualTo(forest.EntryThreshold));
            Assert.That(forest.DistanceTo(Ground(-11.9f, -3.3f)), Is.GreaterThan(forest.EntryThreshold));
        }

        // ------------------------------------------------------------------ 13·15·18. 흙길 걷기·달리기·점프

        [UnityTest]
        public IEnumerator Forest_RoadCenter_WalkRunJump_PlaysOnceAtBoundary_GameplayKept_NoReplay([Values("walk", "run", "jump")] string how)
        {
            yield return LoadToFreeControl();
            float startX = XAtDistance(RoadCenterZ, forest.EntryThreshold + 2f);
            Place(Ground(startX, RoadCenterZ), 266f);
            yield return Frames(3);
            Assert.That(forest.PlayAttempts, Is.Zero, "outside: " + Diag());
            var keys = how == "run" ? new[] { Key.W, Key.LeftShift } : new[] { Key.W };
            Press(keys);
            int jumpFrame = 0;
            yield return WaitUntil(() => director.Progress.ForestLineDone, 20f, "forest line by " + how, () =>
            {
                if (how == "jump" && ++jumpFrame % 40 == 1) { Press(Key.Space); }
                else if (how == "jump" && jumpFrame % 40 == 3) { Release(Key.Space); }
            });
            Release(Key.W, Key.LeftShift, Key.Space);
            Assert.That(forest.PlayAttempts, Is.EqualTo(1));
            Assert.That(forest.DistanceAtPlay, Is.LessThanOrEqualTo(forest.EntryThreshold), "played at or inside the boundary");
            Assert.That(forest.DistanceAtPlay, Is.GreaterThan(forest.EntryThreshold - 1f), "played as the boundary was reached");
            Assert.That(runner.CurrentSequence, Is.SameAs(forest.Sequence));
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Gameplay));
            // 18. 게임플레이 대사: 조작 유지, 이동 튜토리얼 줄 숨김(DD-066)
            Assert.That(gate.IsBlocked, Is.False, "gameplay dialogue keeps control");
            Assert.That(reader.GameplayBlocked, Is.False);
            yield return WaitUntil(() => hud.TutorialView.Alpha == 0f, 3f, "tutorial line hidden during the gameplay dialogue");
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "forest line end");

            // 15. 되돌아갔다 다시 진입: 재출력 없음
            Place(Ground(startX, RoadCenterZ), 266f);
            yield return Frames(5);
            float insideX = XAtDistance(RoadCenterZ, 2f);
            Place(Ground(insideX, RoadCenterZ), 266f);
            yield return Frames(30);
            Assert.That(forest.PlayAttempts, Is.EqualTo(1), "never replayed");
            Assert.That(runner.IsPlaying, Is.False);
        }

        // ------------------------------------------------------------------ 14. 흙길 북쪽·남쪽 가장자리

        [UnityTest]
        public IEnumerator Forest_NorthAndSouthEdges_RealMovement_PlaysOnce([Values(3.0f, -8.0f)] float z)
        {
            yield return LoadToFreeControl();
            float startX = XAtDistance(z, forest.EntryThreshold + 1f);
            Place(Ground(startX, z), 270f);
            yield return Frames(3);
            var cc = player.GetComponent<CharacterController>();
            yield return WaitUntil(() => director.Progress.ForestLineDone, 15f, $"forest line at edge z {z}", () => cc.Move(new Vector3(-0.08f, -0.05f, 0f)));
            Assert.That(forest.PlayAttempts, Is.EqualTo(1));
            Assert.That(forest.DistanceAtPlay, Is.LessThanOrEqualTo(forest.EntryThreshold));
            Assert.That(forest.DistanceAtPlay, Is.GreaterThan(forest.EntryThreshold - 0.5f));
        }

        // ------------------------------------------------------------------ 16. 카메라 회전만

        [UnityTest]
        public IEnumerator Forest_OneMeterOutside_CameraRotationOnly_NoLine()
        {
            yield return LoadToFreeControl();
            float x = XAtDistance(RoadCenterZ, forest.EntryThreshold + 1f);
            Place(Ground(x, RoadCenterZ), 266f);
            yield return Frames(3);
            for (int i = 0; i < 72; i++)
            {
                camCtl.SnapBehind(i * 10f);
                yield return null;
            }
            Assert.That(forest.PlayAttempts, Is.Zero, "camera rotation alone never triggers: " + Diag());
            Assert.That(director.Progress.ForestLineDone, Is.False);
            Assert.That(forest.CurrentDistance, Is.GreaterThan(forest.EntryThreshold));
        }

        // ------------------------------------------------------------------ 17. 대기 조건

        [UnityTest]
        public IEnumerator Forest_Waits_Opening_GateBlock_OtherDialogue_ThenPlaysIfStillInside([Values("opening", "gate", "dialogue")] string kind)
        {
            if (kind == "opening")
            {
                yield return Load(openingSeen: false);
                Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
                yield return Frames(5);
                player.Teleport(Ground(XAtDistance(RoadCenterZ, 3f), RoadCenterZ), 266f);
                for (int i = 0; i < 60; i++)
                {
                    yield return null;
                    Assert.That(forest.PlayAttempts, Is.Zero, "no forest line during the opening");
                }
                Assert.That(director.HasGameplayStarted, Is.False);
                yield break;
            }
            yield return LoadToFreeControl();
            float insideX = XAtDistance(RoadCenterZ, 3f);
            if (kind == "gate")
            {
                var token = new object();
                gate.Block(token);
                Place(Ground(insideX, RoadCenterZ), 266f); // 순간 이동으로 안쪽
                for (int i = 0; i < 30; i++) yield return null;
                Assert.That(forest.PlayAttempts, Is.Zero, "waits while blocked");
                gate.Unblock(token);
                yield return WaitUntil(() => director.Progress.ForestLineDone, 3f, "played once released (position state)");
            }
            else
            {
                var sample = AssetDatabase.LoadAssetAtPath<DialogueSequence>(GameplaySamplePath);
                Assert.That(runner.Play(sample, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
                Place(Ground(insideX, RoadCenterZ), 266f);
                for (int i = 0; i < 30; i++) yield return null;
                Assert.That(forest.PlayAttempts, Is.Zero, "does not cut another dialogue");
                Assert.That(runner.CurrentSequence, Is.SameAs(sample));
                yield return WaitUntil(() => director.Progress.ForestLineDone, 40f, "played after the other dialogue");
            }
            Assert.That(forest.PlayAttempts, Is.EqualTo(1));
            Assert.That(runner.CurrentSequence, Is.SameAs(forest.Sequence));
        }

        // ------------------------------------------------------------------ 20·21. 접근 방향

        Vector3 Around(float bearing, float r)
        {
            var c = hole.transform.position;
            float rad = bearing * Mathf.Deg2Rad;
            return Ground(c.x + Mathf.Sin(rad) * r, c.z + Mathf.Cos(rad) * r);
        }

        [UnityTest]
        public IEnumerator RabbitHole_ApproachFromNorthEastWest_CameraAway_PromptBeforeWallStop_NotBeyond3m()
        {
            yield return LoadToFreeControl();
            director.Progress.MarkForestLineDone(); // 숲 대사와 분리해 상호작용만 본다
            float shownAt = WallStopDistance + 0.3f + 0.05f;
            foreach (float bearing in new[] { 0f, 90f, 270f, 45f, 315f })
            {
                // 21. 3.0m 밖: 안내 없음, F 실행 없음
                Place(Around(bearing, 3.3f), bearing); // 카메라는 토끼굴 반대쪽
                yield return Frames(5);
                Assert.That(interactor.DisplayedTarget, Is.Null, $"bearing {bearing}: nothing beyond 3 m: " + Diag());
                yield return Tap(Key.F);
                Assert.That(hole.SuccessCount, Is.Zero, $"bearing {bearing}: F beyond 3 m does nothing");

                // 20. 벽 정지 위치보다 0.3 m 이상 먼저 안내(카메라를 토끼굴 반대쪽으로 둔 채)
                Place(Around(bearing, shownAt), bearing);
                yield return WaitUntil(() => interactor.DisplayedTarget == hole && view.IsShown, 2f, $"prompt at bearing {bearing}, {shownAt:F2} m");
                Assert.That(view.ShownPrompt, Is.EqualTo("토끼굴 들어가기"));
                float dy = player.transform.position.y - hole.ApproachCenter.y;
                Assert.That(dy, Is.InRange(-hole.HeightBelow, hole.HeightAbove), $"bearing {bearing}: feet within the cylinder");
            }
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle));
        }

        // ------------------------------------------------------------------ 1·12·22. 실제 F → 대사 → 암전 → 3초 → 재시작

        [UnityTest]
        public IEnumerator RabbitHole_RealF_AcceptFrame_HeldAndMashedFOnce_FullSequence_LoadsGiantRoom()
        {
            yield return LoadToFreeControl();
            director.Progress.MarkForestLineDone();
            var oldDirector = director;
            var oldProgress = director.Progress;
            var oldEntry = entry;
            var fader = hud.ScreenFader;
            Assert.That(director.Progress.InteractTutorialDone, Is.False);
            Place(Around(0f, 2.4f), 0f);
            yield return WaitUntil(() => interactor.DisplayedTarget == hole && view.IsShown, 3f, "prompt");
            Assert.That(view.ShownTutorial, Is.Not.Empty, "first-use tutorial shown before the first success");

            // 1. 수락 프레임
            Press(Key.F);
            yield return WaitUntil(() => hole.SuccessCount > 0, 2f, "F accepted");
            Assert.That(gate.IsBlockedBy(oldEntry), Is.True, "entry owns the input block in the accept frame");
            Assert.That(recovery.IsSuspendedBy(oldEntry), Is.True);
            Assert.That(hole.IsAvailable, Is.False, "target off");
            Assert.That(director.Progress.InteractTutorialDone, Is.True, "first-use tutorial completed by the accepted request");
            // 12. 길게 누르기·연타: 대상 요청 1회
            for (int i = 0; i < 30; i++) yield return null;
            Release(Key.F);
            for (int i = 0; i < 6; i++) yield return Tap(Key.F);
            Assert.That(hole.SuccessCount, Is.EqualTo(1), "one request while running");
            Assert.That(oldEntry.BeginCount, Is.EqualTo(1));
            Assert.That(view.IsShown, Is.False, "prompt hidden during the sequence (DD-066)");
            Assert.That(hud.TutorialView.Alpha, Is.EqualTo(0f), "movement tutorial hidden during the cutscene");

            // 22. 대사 2줄 → RH-02 시작에 암전 → 대사·암전 완료 뒤 3초 → 거인의 방 로드(7단계)
            float endAt = -1f, rh02At = -1f, restartAt = -1f;
            bool sawRh01 = false;
            runner.SequenceEnded += (s, r) => { if (s == oldEntry.Sequence && endAt < 0f) endAt = Time.unscaledTime; };
            runner.LineStarted += (s, i) => { if (s == oldEntry.Sequence && i == 1 && rh02At < 0f) rh02At = Time.unscaledTime; };
            oldDirector.RestartStarted += () => restartAt = Time.unscaledTime;
            bool recordedBeforeUnload = false;
            // 전환 요청부터 도착 연출 페이드 인 시작까지 렌더된 모든 카메라 프레임이 완전 암전인지(씬 사이 공유 화면을 가정하지 않고 실제 프레임으로 확인).
            int blackFrames = 0, litFrames = 0, multiCameraFrames = 0;
            bool grFadeInSeen = false;
            string firstLit = null;
            void OnCamera(ScriptableRenderContext _, Camera cam)
            {
                if (restartAt < 0f || cam.cameraType != CameraType.Game || cam.targetTexture != null) return; // 화면 카메라만(반사·RT 카메라 제외)
                bool grScene = cam.gameObject.scene.path == GiantRoomPath;
                if (grScene && grDirector != null && grDirector.Opening != null && grDirector.Opening.State == Chapter0OpeningState.FadingIn) grFadeInSeen = true;
                if (grFadeInSeen) return;
                var f = grScene ? (grHud != null ? grHud.ScreenFader : null) : (fader != null ? fader : null);
                float a = f != null ? f.Alpha : 0f;
                if (a >= 0.999f) blackFrames++;
                else { litFrames++; firstLit ??= $"frame {Time.frameCount} scene '{cam.gameObject.scene.path}' alpha {a:F3}"; }
                if (Camera.allCameras.Count(c => c.targetTexture == null && c.cameraType == CameraType.Game) > 1) multiCameraFrames++;
            }
            RenderPipelineManager.beginCameraRendering += OnCamera;
            try
            {
                yield return WaitUntil(() => giantRoomLoads >= 1, 90f, "Giant's Room scene after the transition", () =>
                {
                    if (oldEntry != null && oldEntry.State == Chapter0RabbitHoleState.Dialogue && runner != null && runner.LineIndex == 0)
                    {
                        sawRh01 = true;
                        Assert.That(fader.Alpha, Is.EqualTo(0f), "clear during RH-01");
                    }
                    if (oldDirector != null && oldDirector.IsLoadRequested && oldProgress.RabbitHoleEntered) recordedBeforeUnload = true;
                });
                Assert.That(sawRh01, Is.True);
                Assert.That(rh02At, Is.GreaterThanOrEqualTo(0f));
                Assert.That(endAt, Is.GreaterThan(rh02At));
                Assert.That(restartAt, Is.GreaterThanOrEqualTo(0f), "transition requested");
                float bothDone = Mathf.Max(endAt, rh02At + 1f);
                Assert.That(restartAt - bothDone, Is.GreaterThanOrEqualTo(3f - 1e-3f), "3 s hold after the dialogue end and the fade end");
                Assert.That(restartAt - bothDone, Is.LessThanOrEqualTo(3f + 4f / 60f), "no extra wait");
                Assert.That(oldProgress.RabbitHoleEntered, Is.True, "recorded when the load request was accepted");
                Assert.That(recordedBeforeUnload, Is.True, "recorded while the old scene was still there");
                Assert.That(loads, Is.EqualTo(1), "the meadow was not reloaded");

                // 거인의 방: 도착 연출 준비(첫 프레임 암전) → 페이드 인 → GR-01~03 → 조작
                Assert.That(grDirector, Is.Not.Null);
                Assert.That(grDirector.StartMode, Is.EqualTo(Chapter0StartMode.Opening), "arrival plays (not seen this session)");
                yield return WaitUntil(() => grFadeInSeen || grDirector.Opening.State >= Chapter0OpeningState.FadingIn, 30f, "arrival fade-in");
            }
            finally { RenderPipelineManager.beginCameraRendering -= OnCamera; }
            Assert.That(litFrames, Is.Zero, "no lit frame between the transition and the arrival fade-in: " + firstLit);
            Assert.That(blackFrames, Is.GreaterThan(0), "frames were rendered while black");
            Assert.That(multiCameraFrames, Is.Zero, "one camera at a time");
            yield return WaitUntil(() => grDirector.HasGameplayStarted && !grGate.IsBlocked, 60f, "free control in the Giant's Room");
            Assert.That(grDirector.Opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed));
            Assert.That(GameSessionState.GiantRoomArrivalSeen, Is.True);
            Assert.That(GameSessionState.OpeningSeen, Is.True, "session kept");
            Assert.That(grDirector.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.GiantRoomOpenDoor));
            Assert.That(grHud.ScreenFader.Alpha, Is.EqualTo(0f), "no black screen left");
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled), Is.EqualTo(1), "one audio listener");
        }

        // ------------------------------------------------------------------ 23. 연출 중 재시작

        [UnityTest]
        public IEnumerator RabbitHole_RestartDuringSequence_CleanReload_NoBlackLeft([Values("dialogue", "holding")] string phase)
        {
            yield return LoadToFreeControl();
            director.Progress.MarkForestLineDone();
            var oldEntry = entry;
            Place(Around(90f, 2.4f), 90f);
            yield return WaitUntil(() => interactor.DisplayedTarget == hole, 3f, "prompt");
            yield return Tap(Key.F);
            Assert.That(hole.SuccessCount, Is.EqualTo(1), Diag());
            var want = phase == "holding" ? Chapter0RabbitHoleState.Holding : Chapter0RabbitHoleState.Dialogue;
            yield return WaitUntil(() => oldEntry.State == want, 30f, "phase " + phase);
            Assert.That(director.RequestRestart(), Is.True, "dev restart (Ctrl+F5 path) while the sequence runs");
            yield return WaitUntil(() => loads >= 2, 30f, "reloaded");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "free control after reload");
            Assert.That(hud.ScreenFader.Alpha, Is.EqualTo(0f), "no black screen left");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle));
            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "new scene progress");
        }
    }
}
#endif
