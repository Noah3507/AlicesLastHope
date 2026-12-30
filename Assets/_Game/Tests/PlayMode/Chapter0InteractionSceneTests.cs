#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 5단계 공통 F키 상호작용을 실제 초원 씬(Cinemachine Brain 카메라, GameHud, Chapter0HudPresenter, 개발 도구)으로 검증한다.
    /// 씬에는 상호작용 대상이 배치돼 있지 않으므로 테스트가 카메라 정면에 임시 대상을 만든다.
    /// 기다림은 모두 실제 시간 상한을 두고 실패 시 상태를 남긴다.
    /// </summary>
    public sealed class Chapter0InteractionSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string GameplaySamplePath = "Assets/_Game/Data/Dialogue/Dev/DevDialogue_GameplaySample.asset";
        const string CutsceneSamplePath = "Assets/_Game/Data/Dialogue/Dev/DevDialogue_CutsceneSample.asset";

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        readonly List<Object> temporary = new();

        Chapter0Director director;
        GameHud hud;
        Chapter0HudPresenter presenter;
        InteractPromptView view;
        PlayerInteractor interactor;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        FallRecovery recovery;
        DialogueRunner runner;
        DevChapter0Tools dev;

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
                foreach (var o in temporary) if (o != null) Object.Destroy(o);
                temporary.Clear();
                var empty = SceneManager.CreateScene("InteractionSceneTestEmpty_" + Time.frameCount);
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

        // ------------------------------------------------------------------ 씬·참조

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
            if (scene.path != ScenePath) return;
            director = InScene<Chapter0Director>(scene);
            hud = InScene<GameHud>(scene);
            presenter = InScene<Chapter0HudPresenter>(scene);
            view = hud != null ? hud.InteractPromptView : null;
            player = InScene<PlayerController>(scene);
            interactor = player != null ? player.GetComponent<PlayerInteractor>() : null;
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            runner = InScene<DialogueRunner>(scene);
            dev = InScene<DevChapter0Tools>(scene);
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
            Assert.That(interactor, Is.Not.Null, "PlayerInteractor on the meadow player");
        }

        IEnumerator LoadToFreeControl()
        {
            yield return Load();
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "free control");
            yield return Frames(3);
        }

        string Diag()
        {
            string i = interactor != null
                ? $"displayed={Name(interactor.DisplayedTarget)} last='{interactor.LastResult}' guard={interactor.PressSuppressed} success={interactor.SuccessCount}"
                : "no interactor";
            string v = view != null ? $"shown={view.IsShown} prompt='{view.ShownPrompt}' tutorial='{view.ShownTutorial}'" : "no view";
            string d = director != null ? $"started={director.HasGameplayStarted} restarting={director.IsRestarting} progress=({director.Progress})" : "none";
            return $"{i}; {v}; gate=[{(gate != null ? gate.DescribeOwners() : "none")}]; {d}; frame={Time.frameCount}";
        }

        static string Name(Interactable t) => t != null ? t.name : "-";

        IEnumerator WaitUntil(Func<bool> done, float realCap, string what)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {Diag()}");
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

        /// <summary>
        /// 실제 출력 카메라 정면 선 위, 플레이어보다 1.5m 앞(수평)에 임시 대상을 만든다. 접근 기준점은 그 아래 지면, 시선 기준점은 카메라 정면 선 위.
        /// 씬에는 대상이 없으므로(이번 단계 범위) 테스트 전용 대상이다.
        /// </summary>
        Interactable PlaceInFront(string name, string prompt)
        {
            var cam = interactor.ViewCamera;
            Assert.That(cam, Is.Not.Null);
            Vector3 f = cam.transform.forward;
            Vector3 fh = new Vector3(f.x, 0f, f.z).normalized;
            Vector3 feet = player.transform.position;
            float camDepth = Vector3.Dot(cam.transform.position - feet, fh);
            float horizontal = new Vector2(f.x, f.z).magnitude;
            float t = (1.5f - camDepth) / Mathf.Max(0.2f, horizontal);
            Vector3 look = cam.transform.position + f * t;
            Assert.That(Physics.Raycast(look + Vector3.up * 20f, Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, "ground under the test target");
            Vector3 ground = hit.point;
            if (look.y < ground.y + 0.3f) look.y = ground.y + 0.3f;
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, player.gameObject.scene);
            root.transform.position = ground;
            var center = new GameObject("Center").transform;
            center.SetParent(root.transform, false);
            var lookT = new GameObject("Look").transform;
            lookT.SetParent(root.transform, false);
            lookT.position = look;
            var target = root.AddComponent<Interactable>();
            target.Configure(center, lookT);
            target.PromptText = prompt;
            float dy = feet.y - ground.y;
            Assert.That(dy, Is.InRange(-target.HeightBelow, target.HeightAbove), "test target height within the cylinder");
            return target;
        }

        // ------------------------------------------------------------------ A. 씬 구성

        [UnityTest]
        public IEnumerator Scene_InteractorWired_NoTargetsPlaced_PromptBelowFader_FontsGlyphs_BrainRefreshOncePerFrame()
        {
            yield return LoadToFreeControl();
            var scene = SceneManager.GetActiveScene();
            Assert.That(AllInScene<PlayerInteractor>(scene).Count, Is.EqualTo(1));
            // 6단계: 토끼굴 대상 하나만 배치된다(GameFlow/RabbitHoleInteraction). 그 밖의 상호작용 대상은 없다.
            var placed = AllInScene<Interactable>(scene);
            Assert.That(placed.Count, Is.EqualTo(1), "only the rabbit hole target is placed in the meadow (step 6)");
            Assert.That(placed[0].name, Is.EqualTo("RabbitHoleInteraction"));
            Assert.That(AllInScene<DevInteractionTestSet>(scene), Is.Empty, "dev set is runtime-only");
            Assert.That(AllInScene<InteractPromptView>(scene).Count, Is.EqualTo(1));
            Assert.That(interactor.PromptView, Is.SameAs(view));
            var so = new SerializedObject(interactor);
            Assert.That(so.FindProperty("inputGate").objectReferenceValue, Is.SameAs(gate));
            Assert.That(so.FindProperty("context").objectReferenceValue, Is.SameAs(presenter));
            Assert.That(so.FindProperty("requireContext").boolValue, Is.True, "fails closed without the chapter context");
            var cam = (Camera)so.FindProperty("viewCamera").objectReferenceValue;
            Assert.That(cam, Is.Not.Null);
            var brain = cam.GetComponent<CinemachineBrain>();
            Assert.That(brain, Is.Not.Null, "the view camera is the Cinemachine output camera");
            Assert.That(brain.OutputCamera, Is.SameAs(cam));
            Assert.That(so.FindProperty("eyeHeight").floatValue, Is.EqualTo(PlayerInteractor.DefaultEyeHeight));
            Assert.That(so.FindProperty("maxAimAngle").floatValue, Is.EqualTo(PlayerInteractor.DefaultMaxAimAngle));
            Assert.That(so.FindProperty("switchMarginDegrees").floatValue, Is.EqualTo(PlayerInteractor.DefaultSwitchMargin));
            Assert.That(so.FindProperty("behindPlayerTolerance").floatValue, Is.EqualTo(PlayerInteractor.DefaultBehindTolerance));
            Assert.That(so.FindProperty("allowWhileAirborne").boolValue, Is.True);

            int Index(Component c) => c.transform.GetSiblingIndex();
            Assert.That(view.transform.parent, Is.SameAs(hud.transform));
            Assert.That(Index(hud.TutorialView), Is.LessThan(Index(view)));
            Assert.That(Index(view), Is.LessThan(Index(hud.ScreenFader)), "prompt drawn under the screen fader");
            Assert.That(Index(hud.ScreenFader), Is.LessThan(Index(hud.DialogueView)));
            Assert.That(hud.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1));
            Assert.That(hud.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
            foreach (var g in view.GetComponentsInChildren<Graphic>(true)) Assert.That(g.raycastTarget, Is.False, g.name);
            Assert.That(view.IsShown, Is.False, "nothing shown without a target");
            Assert.That(view.KeyIcon.sprite.name, Is.EqualTo("UI_ActionKey_03"));
            foreach (var text in view.GetComponentsInChildren<TMP_Text>(true))
            {
                Assert.That(text.font, Is.SameAs(hud.FontSet.Get(text.GetComponent<UiTextRole>().role)), text.name + " uses UiFontSet");
                Assert.That(text.fontSize, Is.GreaterThanOrEqualTo(18f));
                Assert.That(text.text, Is.Empty, text.name + " filled at runtime only");
            }
            foreach (var s in new[]
            {
                InteractionTexts.FirstUseTutorial, "물체 조사하기", "문 조사하기", "아이템 획득하기", "토끼굴 들어가기",
                "왼쪽 상자 조사하기", "오른쪽 상자 조사하기", "벽 뒤 상자 조사하기", "방향 무관 대상 조사하기",
            })
            {
                foreach (var font in new[] { hud.FontSet.bodyFont, hud.FontSet.titleFont })
                    Assert.That(font.HasCharacters(s, out uint[] missing, false, true), Is.True, $"{font.name} missing glyphs in '{s}': {string.Join(",", (missing ?? Array.Empty<uint>()).Select(c => ((char)c).ToString()))}");
            }

            // 실제 Cinemachine 출력 카메라 갱신 이벤트로 프레임마다 한 번만 다시 고른다(LateUpdate 대체 경로와 중복 없음)
            int brainBefore = interactor.BrainRefreshCount, refreshBefore = interactor.RefreshCount;
            yield return Frames(20);
            Assert.That(interactor.BrainRefreshCount - brainBefore, Is.InRange(18, 45), "refresh driven by CinemachineCore.CameraUpdatedEvent (SmartUpdate may add fixed-step updates)");
            Assert.That(interactor.RefreshCount - refreshBefore, Is.EqualTo(interactor.BrainRefreshCount - brainBefore), "no extra LateUpdate refresh while the brain drives the camera");
            Assert.That(interactor.LastRefreshFrame, Is.EqualTo(Time.frameCount - 1).Or.EqualTo(Time.frameCount));
        }

        // ------------------------------------------------------------------ B. 오프닝·게임플레이·튜토리얼

        [UnityTest]
        public IEnumerator Opening_PromptHiddenAndFIgnored_ThenGameplay_ShowsWithTutorial_SuccessCompletesIt()
        {
            yield return Load(openingSeen: false);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            yield return Frames(5);
            var t = PlaceOnPlayer("OpeningTestTarget"); // 오프닝 카메라 방향과 무관하게 선택 조건을 만족하는 대상
            for (int i = 0; i < 20; i++)
            {
                yield return null;
                Assert.That(view.IsShown, Is.False, "hidden during the opening: " + Diag());
            }
            yield return Tap(Key.F);
            Assert.That(t.SuccessCount, Is.Zero, "F ignored during the opening");
            Object.Destroy(t.gameObject);

            var opening = director.Opening;
            float start = Time.realtimeSinceStartup;
            while (opening.State != Chapter0OpeningState.Completed)
            {
                if (Time.realtimeSinceStartup - start > 120f) Assert.Fail("opening not completed: " + Diag());
                Assert.That(view.IsShown, Is.False, "hidden under the opening: " + Diag());
                if (runner.IsPlaying && runner.CurrentLine != null && runner.CurrentLine.mode == DialogueAdvanceMode.Manual) yield return Tap(Key.Space);
                else yield return null;
            }
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "gameplay after opening");
            yield return Frames(5);

            var target = PlaceInFront("GameplayTestTarget", "물체 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt after control returns");
            Assert.That(view.ShownPrompt, Is.EqualTo("물체 조사하기"));
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "first-use tutorial until the first success");
            Assert.That(director.Progress.InteractTutorialDone, Is.False);
            bool moveDone = director.Progress.MoveTutorialDone;
            string objectiveId = director.Progress.CurrentObjectiveId;

            target.RequestHandler = _ => false;
            yield return Tap(Key.F);
            Assert.That(target.RejectCount, Is.EqualTo(1), Diag());
            Assert.That(director.Progress.InteractTutorialDone, Is.False, "a rejected interaction does not complete it");

            target.RequestHandler = null;
            yield return Tap(Key.F);
            Assert.That(target.SuccessCount, Is.EqualTo(1), Diag());
            Assert.That(director.Progress.InteractTutorialDone, Is.True, "first success completes it");
            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "interaction never enters the rabbit hole");
            Assert.That(director.Progress.MoveTutorialDone, Is.EqualTo(moveDone), "independent of the movement tutorial");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(objectiveId), "objective unchanged");
            yield return Frames(2);
            Assert.That(view.IsShown, Is.True, "reusable target stays shown: " + Diag());
            Assert.That(view.ShownTutorial, Is.Empty, "tutorial never shown again");
        }

        // ------------------------------------------------------------------ C. 대화·낙하 복구

        bool InteractGuideShown => ReferenceEquals(view.Official.ShownGuide, view.Official.Ui.texts.guideInteract);

        [UnityTest]
        public IEnumerator GameplayDialogue_KeepsPromptHidesTutorialLine_RestoresAfterInterruptEndReplace_CutsceneHides_FallRecoveryHides()
        {
            yield return LoadToFreeControl();
            var gameplay = AssetDatabase.LoadAssetAtPath<DialogueSequence>(GameplaySamplePath);
            var cutscene = AssetDatabase.LoadAssetAtPath<DialogueSequence>(CutsceneSamplePath);
            var target = PlaceInFront("DialogueTestTarget", "문 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt");

            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "tutorial line before the dialogue");
            Assert.That(InteractGuideShown, Is.True, "official guide shows the first-use text");

            // 게임플레이 대사(DD-066): 키캡·대상 문구는 유지, 최초 튜토리얼 안내만 숨김
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(5);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(view.IsShown, Is.True, "gameplay dialogue keeps the prompt: " + Diag());
            Assert.That(view.ShownPrompt, Is.EqualTo("문 조사하기"));
            Assert.That(view.ShownTutorial, Is.Empty, "first-use tutorial line hidden during gameplay dialogue");
            Assert.That(view.TutorialLabel.gameObject.activeSelf, Is.False);
            Assert.That(InteractGuideShown, Is.False, "official guide hides the first-use text");
            Assert.That(view.Official.PromptText, Is.EqualTo("문 조사하기"));
            Assert.That(presenter.ShowFirstUseTutorial, Is.False);
            Assert.That(director.Progress.InteractTutorialDone, Is.False, "hiding does not complete it");
            // 교체: 계속 숨김 → 중단: 미완료라 복원
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(view.ShownTutorial, Is.Empty, "still hidden after a replace");
            runner.Interrupt();
            yield return Frames(2);
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "restored after interrupt: " + Diag());
            Assert.That(InteractGuideShown, Is.True, "official guide shows the first-use text");
            // 정상 종료: 복원
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(view.ShownTutorial, Is.Empty);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "gameplay dialogue natural end");
            yield return Frames(2);
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "restored after normal end: " + Diag());

            // 게임플레이 대사 → 컷신 대사로 교체: 즉시 숨김·F 무시
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(view.IsShown, Is.True);
            Assert.That(runner.Play(cutscene, DialoguePlayMode.Cutscene), Is.True, runner.LastError);
            Assert.That(gate.IsBlocked, Is.True);
            Assert.That(view.IsShown, Is.False, "cutscene hides the prompt at once: " + Diag());
            yield return Tap(Key.F);
            Assert.That(target.SuccessCount, Is.Zero, "F ignored during a cutscene");
            runner.Interrupt();
            yield return WaitUntil(() => !gate.IsBlocked, 3f, "cutscene released");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt back after the cutscene");
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "incomplete tutorial shown again after control returns");

            Object.Destroy(target.gameObject);
            yield return Frames(2);
            yield return Tap(Key.LeftCtrl, Key.F6); // 개발 도구: 맵 밖으로 떨어뜨려 실제 낙하 복구
            yield return WaitUntil(() => recovery.IsRecovering, 10f, "recovery start");
            var during = PlaceOnPlayer("RecoveryTestTarget");
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Assert.That(view.IsShown, Is.False, "hidden during fall recovery: " + Diag());
            }
            yield return Tap(Key.F);
            Assert.That(during.SuccessCount, Is.Zero);
            Object.Destroy(during.gameObject);
            yield return WaitUntil(() => !recovery.IsRecovering && !gate.IsBlocked, 15f, "recovery end");
            yield return Frames(5);
            var after = PlaceInFront("AfterRecoveryTarget", "물체 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt after recovery");
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial));
            yield return Tap(Key.F);
            Assert.That(after.SuccessCount, Is.EqualTo(1), Diag());
        }

        /// <summary>
        /// 게임플레이 대사 중(DD-066): 이동·T 목표 재표시·실제 F 상호작용이 모두 동작하고, 대사 중 첫 성공은 정상 완료되며
        /// 대사가 끝나도 튜토리얼 줄이 다시 나오지 않는다.
        /// </summary>
        [UnityTest]
        public IEnumerator GameplayDialogue_MoveTAndFWork_FirstSuccessDuringDialogueCompletes_NotRestored()
        {
            yield return LoadToFreeControl();
            var gameplay = AssetDatabase.LoadAssetAtPath<DialogueSequence>(GameplaySamplePath);
            yield return WaitUntil(() => !presenter.Timeline.IsShowing, 30f, "start objective finished");
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);

            Vector3 before = player.transform.position;
            Press(Key.W);
            yield return Frames(30);
            Release(Key.W);
            yield return Frames(2);
            Vector3 moved = player.transform.position - before;
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.GreaterThan(0.3f), "player moves during gameplay dialogue");

            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.IsShowing, Is.True, "T recalls the objective during gameplay dialogue: " + Diag());

            var target = PlaceInFront("DuringDialogueTarget", "물체 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt during gameplay dialogue");
            Assert.That(runner.IsPlaying, Is.True, "still in the dialogue");
            Assert.That(view.ShownTutorial, Is.Empty);
            yield return Tap(Key.F);
            Assert.That(target.SuccessCount, Is.EqualTo(1), "F works during gameplay dialogue: " + Diag());
            Assert.That(director.Progress.InteractTutorialDone, Is.True, "first success during the dialogue completes it");
            runner.Interrupt();
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Assert.That(view.ShownTutorial, Is.Empty, "completed tutorial not restored after the dialogue: " + Diag());
            }
            Assert.That(view.IsShown, Is.True, "reusable target still prompted");
        }

        /// <summary>
        /// 플레이어를 따라다니는 방향·가림 무관 대상(플레이어 자식, 기준점 = 발). 카메라가 어디를 보든 선택 조건을 만족하므로
        /// 오프닝·낙하 복구처럼 카메라가 움직이는 동안 "입력 제한 때문에" 숨겨지는지만 확인한다.
        /// </summary>
        Interactable PlaceOnPlayer(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(player.transform, false);
            var t = go.AddComponent<Interactable>();
            t.PromptText = "물체 조사하기";
            t.RequireCameraAim = false;
            t.RequireLineOfSight = false;
            return t;
        }

        // ------------------------------------------------------------------ D. 재시작

        [UnityTest]
        public IEnumerator Restart_RejectedFailedCancelled_KeepTutorial_SuccessResets_RestartInCallbackSafe()
        {
            yield return LoadToFreeControl();
            var target = PlaceInFront("RestartTestTarget", "물체 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt");
            yield return Tap(Key.F);
            Assert.That(director.Progress.InteractTutorialDone, Is.True, Diag());
            var progress = director.Progress;

            // 실패한 재시작(씬 로드 실패)
            director.ScenePathOverride = "Assets/_Game/Scenes/Levels/NotInBuild.unity";
            LogAssert.Expect(LogType.Error, new Regex("not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex("Restart failed"));
            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(view.IsShown, Is.False, "hidden at once when the restart starts");
            Assert.That(director.RequestRestart(), Is.False, "duplicate request rejected");
            yield return WaitUntil(() => !director.IsRestarting, 3f, "restart failure");
            Assert.That(director.Progress, Is.SameAs(progress));
            Assert.That(progress.InteractTutorialDone, Is.True, "failed restart keeps it");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt back after the failed restart");
            Assert.That(view.ShownTutorial, Is.Empty);

            // 로드 요청 전 취소
            Assert.That(director.RequestRestart(), Is.True);
            director.enabled = false;
            Assert.That(director.IsRestarting, Is.False);
            director.enabled = true;
            yield return Frames(3);
            Assert.That(director.Progress, Is.SameAs(progress));
            Assert.That(progress.InteractTutorialDone, Is.True, "cancelled restart keeps it");
            director.ScenePathOverride = null;

            // 성공 콜백 안에서 재시작 요청: 파괴되는 오브젝트를 건드리지 않는다
            yield return WaitUntil(() => view.IsShown, 2f, "prompt before callback restart");
            var old = director;
            target.Interacted += _ => old.RequestRestart();
            yield return Tap(Key.F);
            Assert.That(target == null || target.SuccessCount == 2, Is.True);
            yield return WaitUntil(() => old == null && director != null && director != old, 30f, "restarted scene");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "gameplay after restart");
            Assert.That(director.Progress.InteractTutorialDone, Is.False, "stage restart resets the interaction tutorial");
            Assert.That(director.Progress.RabbitHoleEntered, Is.False);
            yield return Frames(5);
            var again = PlaceInFront("AfterRestartTarget", "물체 조사하기");
            yield return WaitUntil(() => view.IsShown, 2f, "prompt after restart");
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "tutorial shown again after restart");
            Object.Destroy(again.gameObject);
        }

        // ------------------------------------------------------------------ E. 개발 도구

        [UnityTest]
        public IEnumerator DevKeys_CtrlF10CutsceneOnly_CtrlShiftF10TestSetOnly_RepeatReplaces_RefusedWhileBlocked()
        {
            yield return LoadToFreeControl();
            string objectiveId = director.Progress.CurrentObjectiveId;

            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.F10);
            Assert.That(DevInteractionTestSet.Current, Is.Not.Null, "Ctrl+Shift+F10 spawns the test set: " + dev.LastAction);
            Assert.That(runner.IsPlaying, Is.False, "Ctrl+Shift+F10 does not start the cutscene sample");
            var set = DevInteractionTestSet.Current;
            Assert.That(set.Entries.Count, Is.EqualTo(6));
            // 6단계: 씬에 실제 토끼굴 대상(GameFlow/RabbitHoleInteraction) 하나가 함께 활성이다(검수 세트 6 + 토끼굴 1).
            Assert.That(Interactable.Active.Count(t => t.transform.IsChildOf(set.transform)), Is.EqualTo(6));
            Assert.That(Interactable.Active.Where(t => !t.transform.IsChildOf(set.transform)).Select(t => t.name).ToArray(),
                Is.EqualTo(new[] { "RabbitHoleInteraction" }), "only the scene rabbit hole target besides the test set");
            Assert.That(set.Entries.Select(e => e.target.PromptText).Distinct().Count(), Is.EqualTo(6), "distinct text per target");
            Assert.That(set.Find("A_SingleUse").target.SingleUse, Is.True);
            Assert.That(set.Find("B_Door").target.SingleUse, Is.False);
            var special = set.Find("F_AnyDirection").target;
            Assert.That(special.RequireCameraAim, Is.False);
            Assert.That(special.RequireLineOfSight, Is.False);
            Assert.That(special.ApproachRadius, Is.EqualTo(3f));
            foreach (var e in set.Entries)
            {
                var ground = Physics.RaycastAll(e.target.ApproachCenter + Vector3.up * 5f, Vector3.down, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(h => !h.collider.transform.IsChildOf(set.transform) && h.collider.GetComponentInParent<CharacterController>() == null)
                    .OrderBy(h => h.distance).ToArray();
                Assert.That(ground, Is.Not.Empty, e.key + " has ground below");
                Assert.That(Mathf.Abs(ground[0].point.y - e.target.ApproachCenter.y), Is.LessThan(0.05f), e.key + " approach center on the ground");
            }
            var wall = set.transform.Find("E_Wall");
            Assert.That(wall, Is.Not.Null);
            Assert.That(wall.gameObject.layer, Is.EqualTo(0), "opaque Default-layer wall");
            Assert.That(interactor.HasLineOfSight(interactor.EyePosition, set.Find("E_BehindWall").target), Is.False, "wall target hidden from the spawn point");

            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.F10);
            yield return null; // 이전 세트 Destroy 반영
            Assert.That(set == null, Is.True, "repeat press replaces the old set");
            Assert.That(Object.FindObjectsByType<DevInteractionTestSet>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Interactable.Active.Count(t => t.name != "RabbitHoleInteraction"), Is.EqualTo(6), "no duplicate targets");
            Assert.That(Interactable.Active.Count, Is.EqualTo(7), "test set 6 + scene rabbit hole target 1");

            yield return Tap(Key.LeftCtrl, Key.F2); // 개발 입력 제한 A
            Assert.That(gate.IsBlocked, Is.True);
            yield return Tap(Key.LeftCtrl, Key.LeftShift, Key.F10);
            Assert.That(dev.LastAction, Does.Contain("refused"), "spawn refused while blocked");
            yield return Tap(Key.LeftCtrl, Key.F2);
            yield return Frames(2);

            yield return Tap(Key.LeftCtrl, Key.F10);
            Assert.That(runner.IsPlaying, Is.True, "Ctrl+F10 plays the cutscene sample: " + dev.LastAction);
            Assert.That(dev.LastAction, Does.Not.Contain("interaction test set"), "Ctrl+F10 alone does not spawn the set");
            runner.Interrupt();
            yield return WaitUntil(() => !gate.IsBlocked, 3f, "cutscene released");

            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "dev targets never touch the rabbit hole state");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(objectiveId), "dev targets never touch the objective");
            Assert.That(director.Progress.InteractTutorialDone, Is.False);
        }
    }
}
#endif
