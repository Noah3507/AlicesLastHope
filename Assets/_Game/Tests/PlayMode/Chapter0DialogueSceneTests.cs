#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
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
    /// 실제 챕터 0-1 초원 씬에서 2단계 배치(GameHud·DialogueRunner·FallRecoveryFade)와 개발 샘플(Ctrl+F10/F11)을 가상 키보드로 검증한다.
    /// 씬은 Build Settings 경로로 불러온다(DD-042).
    /// </summary>
    public sealed class Chapter0DialogueSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        readonly InputTestFixture input = new();
        Keyboard keyboard;
        bool fixtureActive;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        DialogueRunner runner;
        int jumps;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 오프닝을 검증하지 않는 테스트: 오프닝을 이미 본 세션으로 시작한다(Direct 시작, 3단계).
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            InputFixtureActions.Remember();
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUpInput();
                throw;
            }
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            while (!op.isDone) yield return null;
            yield return null;
            player = Object.FindFirstObjectByType<PlayerController>();
            reader = player.GetComponent<PlayerInputReader>();
            gate = player.GetComponent<GameplayInputGate>();
            runner = Object.FindFirstObjectByType<DialogueRunner>();
            reader.InputAllowedOverride = true;
            runner.FocusOverride = true;
            jumps = 0;
            held.Clear();
            player.Jumped += OnJumped;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        void OnJumped() => jumps++;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameSessionState.ResetForTests();
            try
            {
                if (player != null) player.Jumped -= OnJumped;
                if (reader != null) reader.InputAllowedOverride = null;
                var meadow = SceneManager.GetSceneByPath(ScenePath);
                var empty = SceneManager.CreateScene("DialogueSceneTestEmpty_" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                if (meadow.IsValid() && meadow.isLoaded) yield return SceneManager.UnloadSceneAsync(meadow);
                yield return null;
            }
            finally
            {
                CleanUpInput();
            }
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUpInput()
        {
            try { if (fixtureActive) { fixtureActive = false; input.TearDown(); } }
            finally { InputFixtureActions.Restore(); }
        }

        readonly HashSet<Key> held = new();
        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); Queue(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); Queue(); }
        void Queue() => InputSystem.QueueStateEvent(keyboard, new KeyboardState(held.ToArray()));

        IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        static T Single<T>() where T : Object
        {
            var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(all.Length, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        static object Field(Object target, string name) =>
            target.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(target);

        [UnityTest]
        public IEnumerator Builder_PlacesHudRunnerAndRecoveryFade_WithoutDuplicates()
        {
            yield return null;
            var hud = Single<GameHud>();
            var r = Single<DialogueRunner>();
            var fade = Single<FallRecoveryFade>();
            var recovery = Single<FallRecovery>();
            Assert.That(r.View, Is.SameAs(hud.DialogueView));
            Assert.That(r.InputGate, Is.SameAs(gate));
            Assert.That(r.VoiceSource, Is.Not.Null);
            Assert.That(r.VoiceSource.playOnAwake, Is.False);
            Assert.That(r.VoiceSource.spatialBlend, Is.Zero);
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(r.Tuning), Is.EqualTo("Assets/_Game/Data/Dialogue/DialogueTuning.asset"));
            Assert.That(fade.Fader, Is.SameAs(hud.ScreenFader));
            Assert.That(recovery.Transition, Is.SameAs(fade), "FallRecovery uses the fade adapter");
            Assert.That(hud.ScreenFader.Alpha, Is.Zero, "scene starts with a clear screen");
            Assert.That(hud.DialogueView.IsShown, Is.False);
            Single<UnityEngine.Camera>();
            Single<AudioListener>();
            Assert.That(Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
            Assert.That(Object.FindObjectsByType<UnityEngine.UI.GraphicRaycaster>(FindObjectsInactive.Include, FindObjectsSortMode.None), Is.Empty);
            var tools = Single<DevChapter0Tools>();
            Assert.That(Field(tools, "dialogueRunner"), Is.SameAs(r));
            Assert.That(((DialogueSequence)Field(tools, "cutsceneSample")).developmentOnly, Is.True);
            Assert.That(((DialogueSequence)Field(tools, "gameplaySample")).developmentOnly, Is.True);
            var markerCanvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c != hud.GetComponent<Canvas>() && c.isRootCanvas).ToArray();
            foreach (var c in markerCanvas)
                Assert.That(hud.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(c.sortingOrder), $"HUD above {c.name}");
        }

        [UnityTest]
        public IEnumerator CtrlF10_CutsceneSample_PlaysWithSpace_NoJumpLeak_NoProgressChange()
        {
            yield return new WaitForSeconds(0.3f);
            bool openingBefore = GameSessionState.OpeningSeen;
            Press(Key.LeftCtrl);
            yield return Tap(Key.F10);
            Release(Key.LeftCtrl);
            yield return null;
            Assert.That(runner.IsPlaying, Is.True, "Ctrl+F10 starts the cutscene sample");
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(gate.IsBlocked, Is.True);
            Assert.That(runner.CurrentLine.id, Is.EqualTo("C0-OP-01"));
            var seen = new List<string>();
            runner.LineStarted += (s, i) => seen.Add(s.lines[i].id);
            float t = 0f;
            while (runner.IsPlaying && t < 30f)
            {
                if (runner.State == DialoguePlaybackState.WaitingAdvance || (runner.State == DialoguePlaybackState.Typing && runner.CurrentLine.mode == DialogueAdvanceMode.Manual && t > 0.5f))
                    yield return Tap(Key.Space);
                else
                    yield return null;
                t += 1f / 60f;
            }
            Assert.That(runner.IsPlaying, Is.False, "sample finished");
            CollectionAssert.AreEqual(new[] { "C0-OP-02", "C0-OP-03", "C0-OP-04" }, seen);
            Assert.That(gate.IsBlocked, Is.False);
            yield return new WaitForSeconds(0.2f);
            Assert.That(jumps, Is.Zero, "advancing the cutscene never jumps");
            Assert.That(GameSessionState.OpeningSeen, Is.EqualTo(openingBefore), "dev sample does not touch OpeningSeen");
        }

        [UnityTest]
        public IEnumerator CtrlF11_GameplaySample_KeepsMovement()
        {
            yield return new WaitForSeconds(0.3f);
            Vector3 start = player.transform.position;
            Press(Key.LeftCtrl);
            yield return Tap(Key.F11);
            Release(Key.LeftCtrl);
            yield return null;
            Assert.That(runner.IsPlaying, Is.True);
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Gameplay));
            Assert.That(runner.CurrentLine.id, Is.EqualTo("C0-FR-01"));
            Assert.That(gate.IsBlocked, Is.False);
            Press(Key.W);
            yield return new WaitForSeconds(0.5f);
            Release(Key.W);
            Assert.That((player.transform.position - start).magnitude, Is.GreaterThan(0.3f));
            float t = 0f;
            while (runner.IsPlaying && t < 6f) { t += Time.deltaTime; yield return null; }
            Assert.That(runner.IsPlaying, Is.False);
        }
    }
}
#endif
