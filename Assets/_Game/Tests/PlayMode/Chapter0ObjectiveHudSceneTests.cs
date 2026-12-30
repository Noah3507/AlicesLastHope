#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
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
    /// 챕터 0 4단계(목표 안내·이동 튜토리얼)를 실제 초원 씬·실제 Input Actions(Player/ShowObjective = T)·InputTestFixture 가상 입력으로 검증한다.
    /// 목표·튜토리얼 표시 시간은 실시간(unscaled)이라 기다림은 모두 실제 시간 상한을 두고 Assert.Fail로 상태를 남긴다.
    /// 일부 테스트는 테스트 전용 짧은 튜닝(공유 에셋은 그대로)으로 기다림을 줄인다.
    /// </summary>
    public sealed class Chapter0ObjectiveHudSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string GameplaySamplePath = "Assets/_Game/Data/Dialogue/Dev/DevDialogue_GameplaySample.asset";
        const string CutsceneSamplePath = "Assets/_Game/Data/Dialogue/Dev/DevDialogue_CutsceneSample.asset";
        const string ChaseText = "목표: 토끼를 쫓아가자";
        static readonly Vector3 MarkerPosition = new(2.10f, 2.89f, -3.29f);

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        readonly List<Object> temporary = new();
        Action<Chapter0Director> onLoadedExtra;

        Chapter0Director director;
        GameHud hud;
        Chapter0HudPresenter presenter;
        Chapter0TutorialEndLine endLine;
        ObjectiveView objective;
        MovementTutorialView tutorial;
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
            onLoadedExtra = null;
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
            onLoadedExtra = null;
            try
            {
                if (reader != null) reader.InputAllowedOverride = null;
                foreach (var o in temporary) if (o != null) Object.Destroy(o);
                temporary.Clear();
                var empty = SceneManager.CreateScene("ObjectiveHudTestEmpty_" + Time.frameCount);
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
            endLine = InScene<Chapter0TutorialEndLine>(scene);
            objective = hud != null ? hud.ObjectiveView : null;
            tutorial = hud != null ? hud.TutorialView : null;
            player = InScene<PlayerController>(scene);
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            recovery = InScene<FallRecovery>(scene);
            runner = InScene<DialogueRunner>(scene);
            dev = InScene<DevChapter0Tools>(scene);
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null) runner.FocusOverride = true;
            onLoadedExtra?.Invoke(director);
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
            Assert.That(presenter, Is.Not.Null, "Chapter0HudPresenter in scene");
        }

        /// <summary>게임플레이 시작과 자유 조작(제한 없음)까지 기다린다.</summary>
        IEnumerator LoadToFreeControl()
        {
            yield return Load();
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "free control");
        }

        /// <summary>테스트 전용 짧은 표시 시간(공유 튜닝 에셋은 바꾸지 않음).</summary>
        ObjectiveHudTuning UseShortTiming(float fadeIn = 0.1f, float hold = 0.6f, float fadeOut = 0.1f, float tutorialFade = 0.1f)
        {
            var t = ObjectiveHudTuning.CreateDefault();
            t.objectiveFadeInSeconds = fadeIn;
            t.objectiveHoldSeconds = hold;
            t.objectiveFadeOutSeconds = fadeOut;
            t.tutorialFadeOutSeconds = tutorialFade;
            temporary.Add(t);
            presenter.Configure(director, hud, objective, tutorial, t);
            return t;
        }

        string Diag()
        {
            string g = gate != null ? gate.DescribeOwners() : "none";
            string p = presenter != null
                ? $"state={presenter.Timeline.State} remaining={presenter.Timeline.Remaining:F2} objAlpha={(objective != null ? objective.Alpha : -1):F2} tutAlpha={(tutorial != null ? tutorial.Alpha : -1):F2} pending={presenter.HasPendingObjective} suppressed={presenter.RecallSuppressed} canShow={presenter.CanShowHud}"
                : "none";
            string d = director != null ? $"started={director.HasGameplayStarted} restarting={director.IsRestarting} progress=({director.Progress})" : "none";
            return $"{p}; gate=[{g}]; {d}; text='{(objective != null ? objective.Text : "")}'; real={Time.realtimeSinceStartup:F2} frame={Time.frameCount}";
        }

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

        IEnumerator WaitObjectiveHidden(float cap = 6f) =>
            WaitUntil(() => presenter.Timeline.State == ObjectiveDisplayState.Hidden && objective.Alpha == 0f, cap, "objective hidden");

        // ------------------------------------------------------------------ 입력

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

        IEnumerator CtrlKey(Key key) => Tap(Key.LeftCtrl, key);

        // ------------------------------------------------------------------ A. 씬·에셋 구성

        [UnityTest]
        public IEnumerator Scene_ObjectiveHud_IsWiredOnce_BelowFader_NoRaycastNoMissingScripts()
        {
            yield return Load();
            var scene = SceneManager.GetActiveScene();
            Assert.That(AllInScene<Chapter0HudPresenter>(scene).Count, Is.EqualTo(1));
            Assert.That(AllInScene<Chapter0TutorialEndLine>(scene).Count, Is.EqualTo(1));
            Assert.That(AllInScene<ObjectiveView>(scene).Count, Is.EqualTo(1));
            Assert.That(AllInScene<MovementTutorialView>(scene).Count, Is.EqualTo(1));
            Assert.That(AllInScene<GameHud>(scene).Count, Is.EqualTo(1));
            Assert.That(presenter.ObjectiveView, Is.SameAs(objective));
            Assert.That(presenter.TutorialView, Is.SameAs(tutorial));
            Assert.That(presenter.Director, Is.SameAs(director));
            Assert.That(endLine.Director, Is.SameAs(director));
            Assert.That(endLine.Player, Is.SameAs(player));

            // 그리기 순서: 목표·튜토리얼 < ScreenFader < DialogueView(같은 캔버스 형제)
            int o = objective.transform.GetSiblingIndex(), t = tutorial.transform.GetSiblingIndex();
            int f = hud.ScreenFader.transform.GetSiblingIndex(), dv = hud.DialogueView.transform.GetSiblingIndex();
            Assert.That(objective.transform.parent, Is.SameAs(hud.transform));
            Assert.That(tutorial.transform.parent, Is.SameAs(hud.transform));
            Assert.That(o, Is.LessThan(f));
            Assert.That(t, Is.LessThan(f));
            Assert.That(f, Is.LessThan(dv));

            // 새 Canvas·GraphicRaycaster 없음, Raycast Target 꺼짐
            Assert.That(hud.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "single HUD canvas");
            Assert.That(hud.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
            // Step 18-1: EventSystem은 정식 UI의 것 하나뿐이고, 메뉴가 닫혀 있으면 마우스를 받는 캔버스가 없다
            Assert.That(objective.Official, Is.Not.Null);
            var eventSystem = Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
            Assert.That(eventSystem.transform.IsChildOf(objective.Official.transform), Is.True);
            Assert.That(Object.FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None).Where(r => r.isActiveAndEnabled), Is.Empty);
            foreach (var g in objective.GetComponentsInChildren<Graphic>(true).Concat(tutorial.GetComponentsInChildren<Graphic>(true)))
                Assert.That(g.raycastTarget, Is.False, g.name);

            // 스프라이트·문구·글꼴·최소 크기
            var images = tutorial.GetComponentsInChildren<Image>(true).Where(i => i.sprite != null).Select(i => i.sprite.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "UI_MoveKey_01", "UI_MoveKey_02", "UI_MoveKey_03", "UI_MoveKey_04", "UI_ActionKey_01", "UI_ActionKey_02", "UI_Mouse_02", "UI_Mouse_04" }, images);
            Assert.That(objective.GetComponentsInChildren<Image>(true).Any(i => i.sprite != null && i.sprite.name == "UI_QuestParchment_01"), Is.True);
            foreach (var img in objective.GetComponentsInChildren<Image>(true).Concat(tutorial.GetComponentsInChildren<Image>(true)).Where(i => i.sprite != null))
                Assert.That(img.preserveAspect, Is.True, img.name + " keeps aspect");
            var labels = tutorial.GetComponentsInChildren<TMP_Text>(true).Select(x => x.text).ToArray();
            CollectionAssert.AreEquivalent(new[] { "카메라 정면 복귀", "카메라 회전", "이동", "이동 중 달리기", "점프" }, labels);
            Assert.That(objective.HintText, Is.EqualTo("T키로 목표 다시 확인"));
            foreach (var text in objective.GetComponentsInChildren<TMP_Text>(true).Concat(tutorial.GetComponentsInChildren<TMP_Text>(true)))
            {
                Assert.That(text.font, Is.SameAs(hud.FontSet.Get(text.GetComponent<UiTextRole>().role)), text.name + " uses UiFontSet");
                Assert.That(text.fontSize, Is.GreaterThanOrEqualTo(18f), text.name + " >= 18 px at 1920x1080");
                Assert.That(text.raycastTarget, Is.False);
            }
            foreach (var s in new[] { ChaseText, "T키로 목표 다시 확인", "카메라 정면 복귀 카메라 회전 이동 중 달리기 점프" })
            {
                foreach (var font in new[] { hud.FontSet.bodyFont, hud.FontSet.titleFont })
                    Assert.That(font.HasCharacters(s, out uint[] missing, false, true), Is.True, $"{font.name} missing glyphs: {string.Join(",", (missing ?? Array.Empty<uint>()).Select(c => ((char)c).ToString()))}");
            }

            // 종료선: 아트 마커 위치, 마커는 그대로(컴포넌트 추가 없음)
            var marker = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Single(x => x.name == Chapter0TutorialEndLineNames.Marker);
            Assert.That(Vector3.Distance(marker.position, MarkerPosition), Is.LessThan(0.01f), "marker position unchanged");
            Assert.That(marker.GetComponents<Component>().Length, Is.EqualTo(1), "marker keeps only its Transform");
            Assert.That(Vector3.Distance(endLine.transform.position, marker.position), Is.LessThan(1e-3f));
            Assert.That(endLine.transform.eulerAngles.y, Is.EqualTo(266f).Within(0.01f));

            // 누락 스크립트 없음
            foreach (var go in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Select(x => x.gameObject))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go), Is.Zero, go.name);
            foreach (var mb in new MonoBehaviour[] { presenter, endLine, objective, tutorial })
            {
                var so = new SerializedObject(mb);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_Script") continue;
                    // 스테이지 알림 표시(7-2, DD-077)는 거인의 방 전용 선택 참조다. 초원에는 알림이 없으므로 비어 있어야 한다.
                    if (mb == presenter && it.name == "noticeView")
                    {
                        Assert.That(it.objectReferenceValue, Is.Null, "meadow has no stage notice view (Giant Room only)");
                        continue;
                    }
                    Assert.That(it.objectReferenceValue, Is.Not.Null, $"{mb.GetType().Name}.{it.name}");
                }
            }
        }

        // ------------------------------------------------------------------ B. 오프닝 경로

        [UnityTest]
        public IEnumerator Opening_HudHiddenUntilGameplay_ThenObjectiveThreeSeconds_TutorialStays()
        {
            yield return Load(openingSeen: false);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            var opening = director.Opening;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                Assert.That(objective.Alpha, Is.Zero, "hidden during opening: " + Diag());
                Assert.That(tutorial.Alpha, Is.Zero, "hidden during opening: " + Diag());
                Assert.That(Chapter0ObjectiveTexts.Get(director.Progress.CurrentObjectiveId), Is.Empty, "no objective before gameplay");
            }
            // 오프닝 대사를 실제 Space로 끝까지 진행
            float start = Time.realtimeSinceStartup;
            while (opening.State != Chapter0OpeningState.Completed)
            {
                if (Time.realtimeSinceStartup - start > 120f) Assert.Fail("opening not completed: " + Diag());
                Assert.That(objective.Alpha, Is.Zero, "objective stays hidden under the opening: " + Diag());
                if (runner.IsPlaying && runner.CurrentLine != null && runner.CurrentLine.mode == DialogueAdvanceMode.Manual) yield return Tap(Key.Space);
                else yield return null;
            }
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "gameplay after opening");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));
            yield return WaitUntil(() => objective.Alpha > 0f, 2f, "objective shows after control returns");
            float shown = Time.realtimeSinceStartup;
            Assert.That(objective.Text, Is.EqualTo(ChaseText));
            Assert.That(tutorial.Alpha, Is.EqualTo(1f));
            yield return WaitObjectiveHidden(6f);
            float duration = Time.realtimeSinceStartup - shown;
            Assert.That(duration, Is.InRange(2.6f, 3.6f), "about 3 s in total (real time)");
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "tutorial stays until the end line");
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit), "objective data stays after the UI hides");
        }

        // ------------------------------------------------------------------ C. T 다시 확인

        [UnityTest]
        public IEnumerator T_ReshowsObjective_HoldDoesNotRepeat_RepressResetsTotal()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.1f, 0.6f, 0.1f);
            yield return WaitObjectiveHidden();
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));

            Press(Key.T);
            yield return null;
            yield return null;
            Assert.That(presenter.Timeline.IsShowing, Is.True, "T shows: " + Diag());
            Assert.That(objective.Text, Is.EqualTo(ChaseText));
            // 누르고 있는 동안 반복 표시 없음: 남은 시간이 다시 늘지 않는다.
            float last = presenter.Timeline.Remaining;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 0.4f)
            {
                yield return null;
                Assert.That(presenter.Timeline.Remaining, Is.LessThanOrEqualTo(last + 1e-4f), "holding T does not restart: " + Diag());
                last = presenter.Timeline.Remaining;
            }
            Release(Key.T);
            yield return null;
            Assert.That(presenter.Timeline.Remaining, Is.LessThan(0.45f));
            // 다시 누르면 총 시간이 처음부터(마지막 유효 입력 기준)
            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.Remaining, Is.GreaterThan(0.7f), "re-press restarts the total: " + Diag());
            yield return WaitObjectiveHidden();
        }

        [UnityTest]
        public IEnumerator T_DuringFadeOut_RestoresFromCurrentAlpha_NoFlicker()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.2f, 0.4f, 0.4f);
            yield return WaitObjectiveHidden();
            yield return Tap(Key.T);
            yield return WaitUntil(() => presenter.Timeline.State == ObjectiveDisplayState.FadeOut && objective.Alpha < 0.8f, 3f, "fade-out");
            float alpha = objective.Alpha;
            Assert.That(alpha, Is.GreaterThan(0f));
            Press(Key.T);
            yield return null;
            yield return null;
            Release(Key.T);
            Assert.That(objective.Alpha, Is.GreaterThanOrEqualTo(alpha - 0.15f), "no drop to zero on re-show: " + Diag());
            yield return WaitUntil(() => objective.Alpha >= 1f, 2f, "restored to full");
            yield return WaitObjectiveHidden();
        }

        [UnityTest]
        public IEnumerator T_WhileBlocked_IsIgnoredAndNotStored_HeldThroughReleaseIgnored()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.1f, 0.6f, 0.1f);
            yield return WaitObjectiveHidden();
            var token = new object();

            // 제한 중 T: 무시, 저장 안 함
            gate.Block(token);
            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.IsShowing, Is.False, Diag());
            gate.Unblock(token);
            yield return Frames(5);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "T pressed while blocked is not replayed after release: " + Diag());

            // 제한을 지나 누르고 있던 T: 해제 뒤에도 무시, 떼고 다시 누르면 표시
            gate.Block(token);
            Press(Key.T);
            yield return Frames(3);
            gate.Unblock(token);
            yield return Frames(5);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "held through release: ignored: " + Diag());
            Release(Key.T);
            yield return null;
            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.IsShowing, Is.True, "fresh press after release works: " + Diag());
            yield return WaitObjectiveHidden();

            // 해제 프레임에 눌린 T: 무시(입력 판독보다 앞에서 해제, 같은 프레임에 새로 눌림)
            gate.Block(token);
            yield return Frames(2);
            FrameHook.Create(-300, () => gate.Unblock(token));
            Press(Key.T);
            yield return null;
            Assert.That(gate.LastReleaseFrame, Is.EqualTo(Time.frameCount), "released this frame");
            Release(Key.T);
            yield return Frames(3);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "T on the release frame is ignored: " + Diag());
        }

        // ------------------------------------------------------------------ D. 제한·대사·복구 정책

        [UnityTest]
        public IEnumerator Block_HidesImmediately_NoAutoReshow_TutorialReturns()
        {
            yield return LoadToFreeControl();
            yield return WaitUntil(() => objective.Alpha >= 1f, 2f, "initial objective visible");
            Assert.That(tutorial.Alpha, Is.EqualTo(1f));
            var token = new object();
            gate.Block(token);
            Assert.That(objective.Alpha, Is.Zero, "hidden in the same call");
            Assert.That(tutorial.Alpha, Is.Zero, "hidden in the same call");
            Assert.That(presenter.Timeline.IsShowing, Is.False, "timer ended");
            yield return Frames(10);
            gate.Unblock(token);
            yield return Frames(10);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "old objective is not re-shown on release: " + Diag());
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "tutorial returns with control");
        }

        [UnityTest]
        public IEnumerator NewObjective_DuringBlock_IsPendingLatestOnly_ShownAfterRelease()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.1f, 0.6f, 0.1f);
            yield return WaitObjectiveHidden();
            var a = new object();
            var b = new object();
            gate.Block(a);
            director.Progress.SetObjective("dev.first");
            director.Progress.SetObjective("dev.latest");
            yield return Frames(3);
            Assert.That(objective.Alpha, Is.Zero);
            Assert.That(presenter.HasPendingObjective, Is.True);
            // 해제 → 같은 프레임 다른 제한(재진입): 계속 보류
            gate.Unblock(a);
            gate.Block(b);
            yield return Frames(3);
            Assert.That(presenter.Timeline.IsShowing, Is.False, Diag());
            Assert.That(presenter.HasPendingObjective, Is.True, "still pending across Released -> Block");
            gate.Unblock(b);
            yield return Frames(2);
            Assert.That(presenter.Timeline.IsShowing, Is.True, Diag());
            Assert.That(objective.Text, Is.EqualTo("dev.latest"), "latest objective only");
            Assert.That(presenter.HasPendingObjective, Is.False);
            // 목표 없음으로 바꾸면 즉시 숨김
            director.Progress.SetObjective(null);
            Assert.That(objective.Alpha, Is.Zero);
            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "T with no objective shows nothing");
        }

        [UnityTest]
        public IEnumerator BlockOwnerDestroyed_PrunedRelease_KeepsPolicy()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.1f, 0.6f, 0.1f);
            yield return WaitObjectiveHidden();
            var owner = new GameObject("TempBlockOwner");
            temporary.Add(owner);
            gate.Block(owner);
            director.Progress.SetObjective("dev.after_prune");
            Object.Destroy(owner);
            yield return Frames(3); // IsBlocked 조회가 파괴된 소유자를 정리하며 Released를 낸다
            Assert.That(gate.IsBlocked, Is.False);
            yield return Frames(2);
            Assert.That(objective.Text, Is.EqualTo("dev.after_prune"), Diag());
            Assert.That(presenter.Timeline.IsShowing, Is.True, Diag());
        }

        /// <summary>
        /// 게임플레이 대사(사용자 승인 2026-12-19, DD-066): 이동 튜토리얼만 숨기고 목표·T·입력은 유지, 완료 상태는 그대로,
        /// 정상 종료·중단·교체 뒤 미완료면 복원. 컷신 대사(게임플레이에서 교체 포함)는 입력을 막고 HUD를 모두 숨긴다.
        /// </summary>
        [UnityTest]
        public IEnumerator GameplayDialogue_HidesMoveTutorialOnly_RestoresAfterEndInterruptReplace_CutsceneHidesHud()
        {
            yield return LoadToFreeControl();
            var gameplay = AssetDatabase.LoadAssetAtPath<DialogueSequence>(GameplaySamplePath);
            var cutscene = AssetDatabase.LoadAssetAtPath<DialogueSequence>(CutsceneSamplePath);
            Assert.That(gameplay, Is.Not.Null);
            Assert.That(cutscene, Is.Not.Null);
            Assert.That(presenter.DialogueRunner, Is.SameAs(runner), "builder wires the scene DialogueRunner");
            yield return WaitObjectiveHidden();
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "movement tutorial before the dialogue");
            Assert.That(presenter.IsGameplayDialogueActive, Is.False);

            // 진행 중: 이동 튜토리얼만 숨김. 입력 제한 없음, 표시 가능 조건 유지, T 재표시 정상, 완료 상태 그대로
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(3);
            Assert.That(runner.IsPlaying, Is.True);
            Assert.That(presenter.IsGameplayDialogueActive, Is.True);
            Assert.That(gate.IsBlocked, Is.False, "gameplay dialogue does not block");
            Assert.That(presenter.CanShowHud, Is.True, "free-control condition unchanged");
            Assert.That(presenter.CanInteract, Is.True, "interaction stays allowed");
            Assert.That(tutorial.Alpha, Is.Zero, "movement tutorial hidden during gameplay dialogue");
            yield return Tap(Key.T);
            Assert.That(presenter.Timeline.IsShowing, Is.True, "T works during gameplay dialogue: " + Diag());
            yield return Frames(2);
            Assert.That(objective.Alpha, Is.GreaterThan(0f), "objective visible during gameplay dialogue");
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "hiding does not complete the tutorial");

            // 교체(게임플레이 → 게임플레이): 계속 숨김
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(tutorial.Alpha, Is.Zero, "still hidden after a replace");
            // 중단: 미완료라 즉시 복원
            runner.Interrupt();
            yield return Frames(2);
            Assert.That(presenter.IsGameplayDialogueActive, Is.False, "mode alone does not count once playback ended");
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "restored after interrupt");

            // 정상 종료: 미완료라 복원
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(tutorial.Alpha, Is.Zero);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "gameplay dialogue natural end");
            yield return Frames(2);
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "restored after normal end");
            Assert.That(director.Progress.MoveTutorialDone, Is.False);

            // 게임플레이 대사 → 컷신 대사로 교체: 입력 제한, 목표·튜토리얼 모두 숨김, T 무시
            yield return WaitObjectiveHidden();
            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(runner.Play(cutscene, DialoguePlayMode.Cutscene), Is.True, runner.LastError);
            yield return null;
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(gate.IsBlocked, Is.True);
            Assert.That(objective.Alpha, Is.Zero, "cutscene hides the objective");
            Assert.That(tutorial.Alpha, Is.Zero, "cutscene hides the tutorial");
            yield return Tap(Key.T);
            Assert.That(objective.Alpha, Is.Zero, "T does nothing during a cutscene");
            runner.Interrupt();
            yield return WaitUntil(() => !gate.IsBlocked, 3f, "cutscene released");
            yield return Frames(2);
            Assert.That(presenter.Timeline.IsShowing, Is.False, "no auto re-show after the cutscene");
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "incomplete tutorial back after the cutscene");
        }

        /// <summary>게임플레이 대사 중 종료선을 실제 이동으로 넘으면 정상 완료되고, 대사가 끝나도 다시 나오지 않는다(DD-066).</summary>
        [UnityTest]
        public IEnumerator GameplayDialogue_EndLineCrossedDuring_Completes_NotRestoredAfter()
        {
            yield return LoadToFreeControl();
            UseShortTiming(tutorialFade: 0.3f);
            var gameplay = AssetDatabase.LoadAssetAtPath<DialogueSequence>(GameplaySamplePath);
            var f = endLine.transform.forward; f.y = 0f; f.Normalize();
            player.Teleport(Ground(-1.5f, 0f), 266f);
            yield return Frames(3);
            Assert.That(tutorial.Alpha, Is.EqualTo(1f));

            Assert.That(runner.Play(gameplay, DialoguePlayMode.Gameplay), Is.True, runner.LastError);
            yield return Frames(2);
            Assert.That(tutorial.Alpha, Is.Zero);
            yield return MoveBy(f * 3f, 20);
            yield return null;
            Assert.That(runner.IsPlaying, Is.True, "crossed while the dialogue is playing");
            Assert.That(director.Progress.MoveTutorialDone, Is.True, "crossing during gameplay dialogue completes it: " + Diag());
            Assert.That(tutorial.Alpha, Is.Zero);
            runner.Interrupt();
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                Assert.That(tutorial.Alpha, Is.Zero, "completed tutorial never comes back after the dialogue");
            }
        }

        [UnityTest]
        public IEnumerator FallRecovery_HidesHud_TutorialReturnsAfter_ObjectiveNotReshown()
        {
            yield return LoadToFreeControl();
            yield return WaitObjectiveHidden();
            yield return CtrlKey(Key.F6); // 개발 도구: 맵 밖으로 떨어뜨려 실제 낙하 복구
            yield return WaitUntil(() => recovery.IsRecovering, 10f, "recovery start");
            Assert.That(tutorial.Alpha, Is.Zero, "hidden during recovery");
            yield return Tap(Key.T);
            Assert.That(objective.Alpha, Is.Zero, "T ignored during recovery");
            yield return WaitUntil(() => !recovery.IsRecovering && !gate.IsBlocked, 15f, "recovery end");
            yield return Frames(3);
            Assert.That(tutorial.Alpha, Is.EqualTo(1f), "tutorial back after control returns");
            Assert.That(presenter.Timeline.IsShowing, Is.False, "no automatic objective after recovery");
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "teleport is not a crossing");
        }

        // ------------------------------------------------------------------ E. 튜토리얼 종료선

        CharacterController Cc => player.GetComponent<CharacterController>();

        /// <summary>마커 기준 진행 방향 along m, 오른쪽 lateral m 지점의 지면 위치.</summary>
        Vector3 Ground(float along, float lateral)
        {
            var f = endLine.transform.forward; f.y = 0f; f.Normalize();
            var r = new Vector3(f.z, 0f, -f.x);
            var p = endLine.transform.position + f * along + r * lateral;
            Assert.That(Physics.Raycast(new Vector3(p.x, 30f, p.z), Vector3.down, out var hit, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            p.y = hit.point.y;
            return p;
        }

        /// <summary>CharacterController.Move로 한 프레임에 delta만큼 실제 이동(순간 이동 아님).</summary>
        IEnumerator MoveBy(Vector3 delta, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Cc.Move(delta / frames);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator EndLine_Walk_Run_Edges_LowFps_Complete_And_TeleportDoesNot()
        {
            yield return LoadToFreeControl();
            UseShortTiming(tutorialFade: 0.3f);
            var f = endLine.transform.forward; f.y = 0f; f.Normalize();

            // 순간 이동으로 넘김: 완료 아님
            player.Teleport(Ground(-2f, 0f), 266f);
            yield return Frames(3);
            player.Teleport(Ground(2f, 0f), 266f);
            yield return Frames(3);
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "teleport across is not a crossing");

            // 선 바로 앞에서 멈춤: 완료 아님 → 돌아가기
            player.Teleport(Ground(-1.5f, 0f), 266f);
            yield return Frames(3);
            yield return MoveBy(f * 1.2f, 20);
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "stopped just before");
            yield return MoveBy(-f * 1f, 10);
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "going back");
            Assert.That(tutorial.Alpha, Is.EqualTo(1f));

            // 오른쪽 끝(벽 가까이)에서 저fps 큰 걸음(한 프레임 3 m)
            player.Teleport(Ground(-1.5f, 5.8f), 266f);
            yield return Frames(3);
            yield return MoveBy(f * 3f, 1);
            yield return null;
            Assert.That(director.Progress.MoveTutorialDone, Is.True, "edge + large step crossing: " + Diag() + " pos " + player.transform.position);
            // 짧게 페이드 아웃 후 다시 나오지 않음
            Assert.That(tutorial.Alpha, Is.GreaterThan(0f), "fades, not cut");
            yield return WaitUntil(() => tutorial.Alpha == 0f, 2f, "tutorial fade-out");
            var token = new object();
            gate.Block(token);
            yield return null;
            gate.Unblock(token);
            yield return Frames(5);
            Assert.That(tutorial.Alpha, Is.Zero, "never reappears");
            yield return MoveBy(-f * 3f, 10);
            yield return MoveBy(f * 3f, 10);
            Assert.That(tutorial.Alpha, Is.Zero, "re-crossing changes nothing");
        }

        [UnityTest]
        public IEnumerator EndLine_RealInput_WalkAcross_LeftEdgeAndJump()
        {
            yield return LoadToFreeControl();
            // 실제 입력(W, 카메라 기준 앞)으로 걸어서 넘기: 플레이어·카메라를 진행 방향으로 둔다.
            var camCtl = Object.FindAnyObjectByType<AlicesLastHope.PlayerCamera.PlayerCameraController>();
            player.Teleport(Ground(-2.5f, -4.8f), 266f);
            if (camCtl != null) camCtl.SnapBehind(266f);
            yield return Frames(3);
            Press(Key.W, Key.Space);
            yield return null;
            Release(Key.Space);
            float start = Time.realtimeSinceStartup;
            while (!director.Progress.MoveTutorialDone)
            {
                if (Time.realtimeSinceStartup - start > 15f) Assert.Fail("did not cross by walking: " + Diag() + " pos " + player.transform.position);
                yield return null;
            }
            Release(Key.W);
            yield return null;
            Assert.That(director.Progress.MoveTutorialDone, Is.True);
        }

        [UnityTest]
        public IEnumerator EndLine_RecordsEvenWhenPresenterDisabled_TutorialStaysHiddenAfterEnable()
        {
            yield return LoadToFreeControl();
            var f = endLine.transform.forward; f.y = 0f; f.Normalize();
            presenter.enabled = false;
            Assert.That(tutorial.Alpha, Is.Zero, "disabled presenter hides its views");
            player.Teleport(Ground(-0.5f, 0f), 266f);
            yield return Frames(2);
            yield return MoveBy(f * 1f, 5);
            Assert.That(director.Progress.MoveTutorialDone, Is.True, "end line records on its own");
            presenter.enabled = true;
            yield return Frames(3);
            Assert.That(tutorial.Alpha, Is.Zero, "completed tutorial never shows");
            Assert.That(presenter.Timeline.IsShowing, Is.False, "re-enable does not re-show the old objective");
        }

        // ------------------------------------------------------------------ F. 시작 경로·재시작·개발 도구

        [UnityTest]
        public IEnumerator LateEnabledPresenter_SyncsFromHasGameplayStarted()
        {
            onLoadedExtra = d =>
            {
                var p = InScene<Chapter0HudPresenter>(d.gameObject.scene);
                p.enabled = false;
            };
            yield return Load();
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "gameplay");
            yield return Frames(3);
            Assert.That(objective.Alpha, Is.Zero);
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None), "presenter sets the first objective");
            presenter.enabled = true;
            Assert.That(director.Progress.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));
            yield return WaitUntil(() => objective.Alpha > 0f, 2f, "late-enabled objective");
            Assert.That(objective.Text, Is.EqualTo(ChaseText));
            Assert.That(tutorial.Alpha, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator Restart_HidesImmediately_ResetsTutorialAndObjective()
        {
            yield return LoadToFreeControl();
            director.Progress.MarkMoveTutorialDone();
            yield return WaitUntil(() => tutorial.Alpha == 0f, 2f, "tutorial done");
            var old = director;
            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(objective.Alpha, Is.Zero);
            Assert.That(tutorial.Alpha, Is.Zero);
            yield return WaitUntil(() => old == null && director != null && director != old, 30f, "restarted scene");
            yield return WaitUntil(() => director.HasGameplayStarted && !gate.IsBlocked, 10f, "gameplay after restart");
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "stage restart resets the tutorial");
            yield return WaitUntil(() => objective.Alpha > 0f && tutorial.Alpha == 1f, 3f, "objective + tutorial after restart");
            Assert.That(objective.Text, Is.EqualTo(ChaseText));
        }

        [UnityTest]
        public IEnumerator DevCtrlF9_ProgressChange_ReflectsInHud()
        {
            yield return LoadToFreeControl();
            UseShortTiming(0.1f, 0.6f, 0.1f, 0.1f);
            yield return WaitObjectiveHidden();
            yield return CtrlKey(Key.F9);
            Assert.That(director.Progress.MoveTutorialDone, Is.True);
            yield return WaitUntil(() => tutorial.Alpha == 0f, 2f, "tutorial fades on dev progress");
            Assert.That(objective.Text, Is.EqualTo("dev.test_objective"), "dev objective shown as its id");
            Assert.That(presenter.Timeline.IsShowing || objective.Alpha > 0f, Is.True, Diag());
        }
    }

    /// <summary>테스트가 쓰는 아트 마커 이름(빌더 상수와 같다).</summary>
    static class Chapter0TutorialEndLineNames
    {
        public const string Marker = "trig_UI_off_halfway";
    }
}
#endif
