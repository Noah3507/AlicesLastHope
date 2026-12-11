#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using AlicesLastHope.Dev;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using NUnit.Framework;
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
    /// 챕터 0 오프닝(3단계)을 실제 초원 씬·실제 Input Actions·InputTestFixture 가상 입력으로 검증한다(요청 13장 A~I).
    /// 세션은 테스트마다 StartNewGame으로 시작한다(오프닝을 보지 않은 세션). Direct 경로가 필요한 테스트만 MarkOpeningSeen을 더한다.
    /// 대사는 논리 시간(Time.captureDeltaTime 1/60), 페이드는 실시간(unscaled)이다. 비동기 연출은 완료 상태를 기다리고
    /// 실제 시간 상한에서 Assert.Fail로 상태를 남긴다(PR #15 원칙). 전역 상태(시간·입력·세션·렌더 콜백)는 TearDown에서 복원한다.
    /// </summary>
    public sealed class Chapter0OpeningSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string OpeningAssetPath = "Assets/_Game/Data/Dialogue/Chapter0_Opening.asset";
        const string FadeTuningPath = "Assets/_Game/Data/UI/FadeTuning.asset";
        const string BadScenePath = "Assets/_Game/Scenes/Levels/__Missing_Chapter0_Test.unity";
        const int LastLine = 18;

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        Mouse mouse;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        readonly List<Object> temporary = new();
        Action<ScriptableRenderContext, Camera> renderHook;
        Action<Chapter0Director> onLoadedExtra;

        Chapter0Director director;
        Chapter0Opening opening;
        DialogueRunner runner;
        GameHud hud;
        ScreenFader fader;
        DialogueView view;
        PlayerController player;
        PlayerInputReader reader;
        GameplayInputGate gate;
        PlayerCameraController cam;
        FallRecovery recovery;
        DevChapter0Tools dev;
        int jumps;
        readonly Dictionary<Chapter0Director, int> starts = new();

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
                mouse = InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUpInput();
                throw;
            }
            held.Clear();
            starts.Clear();
            jumps = 0;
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
            if (renderHook != null) { RenderPipelineManager.beginCameraRendering -= renderHook; renderHook = null; }
            onLoadedExtra = null;
            try
            {
                if (player != null) player.Jumped -= OnJumped;
                if (reader != null) reader.InputAllowedOverride = null;
                foreach (var o in temporary) if (o != null) Object.Destroy(o);
                temporary.Clear();
                var empty = SceneManager.CreateScene("OpeningTestEmpty_" + Time.frameCount);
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

        void Find(Scene scene)
        {
            director = InScene<Chapter0Director>(scene);
            opening = director != null ? director.Opening : null;
            runner = InScene<DialogueRunner>(scene);
            hud = InScene<GameHud>(scene);
            fader = hud != null ? hud.ScreenFader : null;
            view = hud != null ? hud.DialogueView : null;
            player = InScene<PlayerController>(scene);
            reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            gate = player != null ? player.GetComponent<GameplayInputGate>() : null;
            cam = InScene<PlayerCameraController>(scene);
            recovery = InScene<FallRecovery>(scene);
            dev = InScene<DevChapter0Tools>(scene);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            // Awake·OnEnable 뒤, Start 전: 디렉터는 이미 시작 경로를 골랐고(오프닝이면 암전·제한까지) GameplayStarted는 아직이다.
            Find(scene);
            if (director != null && !starts.ContainsKey(director))
            {
                starts[director] = 0;
                var d = director;
                d.GameplayStarted += () => starts[d]++;
            }
            if (reader != null) reader.InputAllowedOverride = true;
            if (runner != null) runner.FocusOverride = true;
            if (player != null) player.Jumped += OnJumped;
            onLoadedExtra?.Invoke(director);
        }

        void OnJumped() => jumps++;

        int Starts(Chapter0Director d) => d != null && starts.TryGetValue(d, out int n) ? n : 0;

        IEnumerator Load(bool openingSeen = false)
        {
            if (openingSeen) GameSessionState.MarkOpeningSeen();
            Assert.That(StageSceneLoader.IsRegistered(ScenePath), Is.True);
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            float start = Time.realtimeSinceStartup;
            while (!op.isDone)
            {
                if (Time.realtimeSinceStartup - start > 30f) Assert.Fail("meadow scene did not load within 30 s real time");
                yield return null;
            }
            Assert.That(director, Is.Not.Null, "scene references found on load");
        }

        IEnumerator WaitForNewDirector(Chapter0Director old, float realCap = 30f)
        {
            yield return WaitUntil(() => old == null && director != null && director != old, realCap, "restarted scene");
        }

        IEnumerator WaitForDialogueStart()
        {
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Dialogue && runner.IsPlaying && runner.LineIndex == 0, 10f, "opening dialogue start");
        }

        // ------------------------------------------------------------------ 진단·대기

        static string H(FadeHandle h) => h == null ? "none" : $"#{h.Id}->{h.TargetAlpha} {h.Status}";

        string Diag()
        {
            string o = opening != null ? $"{opening.State}/{opening.Result} issue='{opening.LastIssue}' blackout={H(opening.Blackout)} fadeIn={H(opening.FadeInHandle)}" : "none";
            string r = runner != null ? $"{runner.State} line {runner.LineIndex} ({runner.CurrentLine?.id}) seq {runner.CurrentSequence?.sequenceId}" : "none";
            string f = fader != null ? $"{fader.Alpha:F3} current {H(fader.Current)}" : "none";
            string g = gate != null ? gate.DescribeOwners() : "none";
            string rc = recovery != null ? $"recovering={recovery.IsRecovering} count={recovery.RecoveryCount} suspensions={recovery.SuspensionCount}" : "none";
            string d = director != null ? $"mode={director.StartMode} started={director.HasGameplayStarted}({Starts(director)}) pending={director.IsGameplayStartPending} restarting={director.IsRestarting} loadRequested={director.IsLoadRequested}" : "none";
            return $"opening={o}; dialogue={r}; alpha={f}; gate=[{g}]; {rc}; OpeningSeen={GameSessionState.OpeningSeen}; director {d}; " +
                   $"real={Time.realtimeSinceStartup:F2}s logical={Time.time:F2}s frame={Time.frameCount}";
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
            if (keys.Length == 0) keys = new[] { Key.Space };
            Press(keys);
            yield return null;
            Release(keys);
            yield return null;
        }

        IEnumerator CtrlKey(Key key, bool shift = false)
        {
            if (shift) yield return Tap(Key.LeftCtrl, Key.LeftShift, key);
            else yield return Tap(Key.LeftCtrl, key);
        }

        /// <summary>실제 Space 입력으로 마지막 줄(OP-19)이 완성된 상태까지 진행한다. 수동 줄은 눌러 완성한 뒤 다시 눌러 넘기고, 자동 줄은 기다린다.</summary>
        IEnumerator AdvanceToLastLineComplete()
        {
            float start = Time.realtimeSinceStartup;
            while (!(runner.LineIndex == LastLine && runner.State == DialoguePlaybackState.WaitingAdvance))
            {
                if (Time.realtimeSinceStartup - start > 90f) Assert.Fail("did not reach the completed last line within 90 s real time: " + Diag());
                if (!opening.OwnsCurrentDialogue) Assert.Fail("opening dialogue is no longer playing: " + Diag());
                var line = runner.CurrentLine;
                if (line != null && line.mode == DialogueAdvanceMode.Manual) yield return Tap();
                else yield return null;
            }
        }

        IEnumerator CompleteOpening()
        {
            yield return AdvanceToLastLineComplete();
            yield return Tap();
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 10f, "opening completion");
        }

        /// <summary>테스트 전용: 이 씬 오프닝의 페이드 인 시간을 늘려 페이드 도중 동작을 안정적으로 끼운다(공유 에셋은 바꾸지 않음).</summary>
        void UseFadeInSeconds(float seconds)
        {
            var tuning = FadeTuning.CreateDefault();
            tuning.fadeInSeconds = seconds;
            temporary.Add(tuning);
            typeof(Chapter0Opening).GetField("fadeTuning", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(opening, tuning);
        }

        IEnumerator ReachFadingIn()
        {
            yield return AdvanceToLastLineComplete();
            yield return Tap();
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.FadingIn, 5f, "fade-in start");
            Assert.That(opening.FadeInHandle, Is.Not.Null, Diag());
            Assert.That(opening.FadeInHandle.IsDone, Is.False, "fade-in still running: " + Diag());
        }

        void AssertSafeAbnormalEnd(Chapter0Director d)
        {
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Completed), Diag());
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Abnormal), Diag());
            Assert.That(GameSessionState.OpeningSeen, Is.False, "abnormal opening is not recorded as seen: " + Diag());
            Assert.That(Starts(d), Is.EqualTo(1), "gameplay starts once after a safe abnormal end: " + Diag());
            Assert.That(gate.IsBlockedBy(opening), Is.False, Diag());
            Assert.That(recovery.IsSuspendedBy(opening), Is.False, Diag());
        }

        // ================================================================== A. 최초 실행 및 렌더링

        [UnityTest]
        public IEnumerator A_FirstMeadowRender_IsAlreadyBlack_WithOpeningOwnershipAndDialogue()
        {
            bool captured = false;
            float alpha = -1f;
            string snapshot = null;
            bool dialogueShown = false, gateOwned = false, suspendOwned = false, canvasOk = false;
            Chapter0OpeningState state = Chapter0OpeningState.Idle;
            int line = -1;
            renderHook = (ctx, c) =>
            {
                if (captured || c == null || c.cameraType != CameraType.Game || c.gameObject.scene.path != ScenePath) return;
                captured = true;
                var s = c.gameObject.scene;
                var h = InScene<GameHud>(s);
                var d = InScene<Chapter0Director>(s);
                var o = d.Opening;
                var r = InScene<DialogueRunner>(s);
                var p = InScene<PlayerController>(s);
                var rc = InScene<FallRecovery>(s);
                alpha = h.ScreenFader.Alpha;
                state = o.State;
                line = r.LineIndex;
                dialogueShown = h.DialogueView.IsShown;
                gateOwned = p.GetComponent<GameplayInputGate>().IsBlockedBy(o);
                suspendOwned = rc.IsSuspendedBy(o);
                var canvas = h.GetComponent<Canvas>();
                canvasOk = canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay && h.ScreenFader.gameObject.activeInHierarchy && o.Fader == h.ScreenFader;
                snapshot = $"camera '{c.name}' frame {Time.frameCount}, alpha {alpha:F3}, opening {state}, line {line}";
            };
            RenderPipelineManager.beginCameraRendering += renderHook; // 씬 로드 전에 구독
            yield return Load();
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            yield return WaitUntil(() => captured, 10f, "first meadow game-camera render (render callback never fired)");
            TestContext.WriteLine("first render: " + snapshot);
            Assert.That(alpha, Is.EqualTo(1f), "the meadow is never shown before the opening: " + snapshot);
            Assert.That(canvasOk, Is.True, "HUD overlay canvas and fader are active and referenced by the opening");
            Assert.That(state, Is.EqualTo(Chapter0OpeningState.Dialogue), snapshot);
            Assert.That(line, Is.Zero, "OP-01 is on screen on the first frame");
            Assert.That(dialogueShown, Is.True);
            Assert.That(gateOwned, Is.True, "opening owns an input block");
            Assert.That(suspendOwned, Is.True, "opening owns an auto-recovery suspend");
            Assert.That(Starts(director), Is.Zero);
            Assert.That(director.HasGameplayStarted, Is.False);
        }

        // ================================================================== B·C. 대사 진행, 화면 전환, 정상 완료

        [UnityTest]
        public IEnumerator BC_FullOpening_RealInput_Lines_Hints_AutoLines_FadeBlocksInput_ThenFreeGameplay()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var lines = opening.Sequence.lines;
            Assert.That(lines.Count, Is.EqualTo(19));

            // 10. 타이핑 중 Space: 줄 완성만(다음 줄로 넘어가지 않음)
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), "OP-01 is typing");
            Press(Key.Space);
            yield return null;
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), "the first press completes the line");
            Assert.That(runner.LineIndex, Is.Zero, "and does not advance");
            Release(Key.Space);
            yield return null;

            for (int i = 0; i < lines.Count; i++)
            {
                int index = i;
                yield return WaitUntil(() => runner.LineIndex == index, 20f, $"line {index + 1}");
                var line = lines[i];
                // 6. 순서·화자·표시 문장
                Assert.That(runner.CurrentLine.id, Is.EqualTo($"C0-OP-{i + 1:00}"));
                Assert.That(view.SpeakerText.text, Is.EqualTo(line.speakerDisplayName), line.id + " speaker");
                Assert.That(view.BodyText.text, Is.EqualTo(line.displayText), line.id + " body");
                // 8·9. 안내는 OP-01~04에서만
                Assert.That(view.AdvanceHintVisible, Is.EqualTo(i < 4), line.id + " advance hint visibility");
                if (line.mode == DialogueAdvanceMode.Auto)
                {
                    // 7. 자동 줄은 Space로 완성·진행되지 않는다
                    Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), line.id + " starts typing");
                    yield return Tap();
                    Assert.That(runner.LineIndex, Is.EqualTo(i), line.id + " Space does not advance an auto line");
                    Assert.That(runner.State, Is.Not.EqualTo(DialoguePlaybackState.WaitingAdvance), line.id + " auto line never waits for Space");
                    continue;
                }
                if (runner.State == DialoguePlaybackState.Typing) yield return Tap();
                Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), line.id + " complete");
                if (i < lines.Count - 1) yield return Tap();
            }

            // 11. 마지막 Space를 누른 채로 대사를 끝낸다
            Press(Key.Space);
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.FadingIn, 5f, "fade-in after the last line");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(view.IsShown, Is.False, "dialogue UI hidden before the fade-in");
            Assert.That(view.AdvanceHintVisible && view.IsShown, Is.False, "hint removed");
            // 15. 대사 실행기의 제한은 풀렸지만 오프닝의 제한은 유지된다
            Assert.That(gate.IsBlockedBy(opening), Is.True, "opening keeps its block during the fade-in");
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "only the opening blocks input now: " + gate.DescribeOwners());
            // 17. 페이드 인 직전에 등 뒤 시점
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, player.FacingYaw)), Is.LessThan(1f), "camera snapped behind Alice");

            // 14. 페이드 중 이동·점프·카메라 조작 차단
            Vector3 before = player.transform.position;
            float yawBefore = cam.Yaw;
            int jumpsBefore = jumps;
            Press(Key.W, Key.LeftShift);
            for (int f = 0; f < 6 && opening.State == Chapter0OpeningState.FadingIn; f++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(60f, 0f) });
                yield return null;
            }
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.FadingIn), "still fading (the checks above ran during the fade): " + Diag());
            Vector3 moved = player.transform.position - before; moved.y = 0f;
            Assert.That(moved.magnitude, Is.LessThan(0.02f), "no movement during the fade-in");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, yawBefore)), Is.LessThan(0.5f), "no camera control during the fade-in");
            Assert.That(jumps, Is.EqualTo(jumpsBefore), "no jump during the fade-in");
            Release(Key.W, Key.LeftShift);

            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "fade-in completion");
            // 16·18·19·20
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), Diag());
            Assert.That(opening.FadeInHandle.Status, Is.EqualTo(FadeStatus.Completed));
            Assert.That(fader.Alpha, Is.Zero, "screen clear after the fade-in");
            Assert.That(gate.IsBlocked, Is.False, "opening ownership released: " + gate.DescribeOwners());
            Assert.That(recovery.IsSuspended, Is.False, "auto recovery resumed");
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            Assert.That(director.HasGameplayStarted, Is.True);
            Assert.That(Starts(director), Is.EqualTo(1), "GameplayStarted exactly once");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, player.FacingYaw)), Is.LessThan(1f), "camera still behind Alice");

            // 12·13. 마지막 Space를 계속 누르고 있으면 점프하지 않고, 뗀 뒤 새로 누르면 점프한다
            yield return Frames(20);
            Assert.That(jumps, Is.Zero, "the held last Space never jumps (JumpReleaseGuard)");
            Assert.That(reader.JumpSuppressed, Is.True);
            Release(Key.Space);
            yield return Frames(3);
            Press(Key.Space);
            yield return Frames(3);
            Release(Key.Space);
            Assert.That(jumps, Is.EqualTo(1), "a fresh press jumps");
            yield return WaitUntil(() => player.IsGrounded, 5f, "landing");

            // 21. 정상 이동·카메라 조작
            before = player.transform.position;
            Press(Key.W);
            yield return Frames(40);
            Release(Key.W);
            moved = player.transform.position - before; moved.y = 0f;
            Assert.That(moved.magnitude, Is.GreaterThan(0.3f), "Alice moves after the opening");
            yawBefore = cam.Yaw;
            for (int f = 0; f < 5; f++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(60f, 0f) });
                yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, yawBefore)), Is.GreaterThan(1f), "mouse look works after the opening");
            Assert.That(Starts(director), Is.EqualTo(1));
        }

        // ================================================================== D. 재시작 및 세션

        [UnityTest]
        public IEnumerator D_CompletedOpening_ThenRestart_SkipsOpening_ResetsProgress_StartsOnce()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            yield return CompleteOpening();
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            director.Progress.MarkMoveTutorialDone();
            var old = director;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitForNewDirector(old);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct), "opening skipped after it was seen");
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Idle));
            Assert.That(director.Progress.MoveTutorialDone, Is.False, "progress reset");
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct gameplay start");
            yield return Frames(10);
            Assert.That(Starts(director), Is.EqualTo(1), "new director raises GameplayStarted once");
            Assert.That(fader.Alpha, Is.Zero, "no blackout on the direct path");
            Assert.That(gate.IsBlocked, Is.False, "no opening block on the direct path");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(GameSessionState.OpeningSeen, Is.True);
        }

        [UnityTest]
        public IEnumerator D_CtrlF5_DuringDialogue_ReplaysOpening_NoSeenRecord()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            yield return Tap();
            yield return Tap(); // OP-02로 진행
            var old = director;
            yield return CtrlKey(Key.F5);
            Assert.That(old == null || old.IsRestarting, Is.True, "Ctrl+F5 restart is allowed during the opening: " + (dev != null ? dev.LastAction : "no dev"));
            yield return WaitForNewDirector(old);
            Assert.That(GameSessionState.OpeningSeen, Is.False);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening), "opening plays again");
            yield return WaitForDialogueStart();
            Assert.That(runner.CurrentLine.id, Is.EqualTo("C0-OP-01"), "from the first line");
            Assert.That(Starts(old), Is.Zero, "the interrupted scene never started gameplay");
        }

        [UnityTest]
        public IEnumerator D_RestartDuringFadeIn_ReplaysOpening_LateCompletionDoesNotRecordSeen()
        {
            yield return Load();
            UseFadeInSeconds(1f);
            yield return WaitForDialogueStart();
            yield return ReachFadingIn();
            var old = director;
            var oldOpening = opening;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitForNewDirector(old);
            Assert.That(oldOpening == null, Is.True, "old opening destroyed with its scene");
            Assert.That(GameSessionState.OpeningSeen, Is.False, "a restart during the fade-in records nothing");
            Assert.That(Starts(old), Is.Zero);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            yield return WaitForDialogueStart();
        }

        [UnityTest]
        public IEnumerator D_RestartRequestedInSameFrameAsCompletion_HoldsSeenAndStart_ThenReplays()
        {
            // 완료 처리 중 입력 제한이 풀리는 순간(Released, 같은 프레임·완료 콜백 직전)에 재시작을 요청한다.
            yield return Load();
            yield return WaitForDialogueStart();
            bool requested = false;
            void OnReleased()
            {
                if (requested) return;
                requested = director.RequestRestart();
            }
            yield return AdvanceToLastLineComplete();
            gate.Released += OnReleased;
            var old = director;
            var oldGate = gate;
            try
            {
                yield return Tap();
                yield return WaitUntil(() => requested, 5f, "restart from the completion frame");
                Assert.That(old.Opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), "the opening itself completed");
                Assert.That(old.HasGameplayStarted, Is.False, "gameplay start is held while restarting");
                Assert.That(old.IsGameplayStartPending, Is.True);
                Assert.That(GameSessionState.OpeningSeen, Is.False, "seen is not recorded while restarting");
                yield return WaitForNewDirector(old);
            }
            finally { if (oldGate != null) oldGate.Released -= OnReleased; }
            Assert.That(Starts(old), Is.Zero);
            Assert.That(GameSessionState.OpeningSeen, Is.False, "the old scene's completion never recorded seen");
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening), "the new scene replays the opening");
        }

        [UnityTest]
        public IEnumerator D_RestartFailsAfterHeldCompletion_ProcessesHeldEnding()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            director.ScenePathOverride = BadScenePath;
            bool requested = false;
            void OnReleased()
            {
                if (requested) return;
                requested = director.RequestRestart();
            }
            yield return AdvanceToLastLineComplete();
            gate.Released += OnReleased;
            try
            {
                LogAssert.Expect(LogType.Error, new Regex("Scene is not in Build Settings"));
                LogAssert.Expect(LogType.Error, new Regex(@"\[Chapter0Director\] Restart failed"));
                yield return Tap();
                yield return WaitUntil(() => requested, 5f, "restart from the completion frame");
                Assert.That(director.HasGameplayStarted, Is.False);
                yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");
            }
            finally { gate.Released -= OnReleased; }
            Assert.That(director.LastRestartError, Is.Not.Null);
            Assert.That(director.HasGameplayStarted, Is.True, "the held ending is processed after the failure: " + Diag());
            Assert.That(Starts(director), Is.EqualTo(1));
            Assert.That(GameSessionState.OpeningSeen, Is.True, "a normally completed opening is recorded after the failed restart");
            Assert.That(gate.IsBlocked, Is.False, "no permanent block");
            Assert.That(fader.Alpha, Is.Zero, "no permanent black screen");
        }

        [UnityTest]
        public IEnumerator D_RestartCancelledBeforeLoad_HeldEndingProcessedWhenDirectorReenabled()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            bool requested = false;
            void OnReleased()
            {
                if (requested) return;
                requested = director.RequestRestart();
                director.enabled = false; // 같은 프레임에 로드 요청 전 취소
            }
            yield return AdvanceToLastLineComplete();
            gate.Released += OnReleased;
            try
            {
                yield return Tap();
                yield return WaitUntil(() => requested, 5f, "restart from the completion frame");
            }
            finally { gate.Released -= OnReleased; }
            yield return Frames(5);
            Assert.That(director.IsRestarting, Is.False, "cancelled before loading");
            Assert.That(director.LastRestartError, Does.Contain("cancelled"));
            Assert.That(director.HasGameplayStarted, Is.False, "never raised while the director is disabled");
            Assert.That(GameSessionState.OpeningSeen, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "no permanent block");
            director.enabled = true;
            Assert.That(director.HasGameplayStarted, Is.True, "held ending processed on re-enable: " + Diag());
            Assert.That(Starts(director), Is.EqualTo(1));
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            director.enabled = false;
            director.enabled = true;
            Assert.That(Starts(director), Is.EqualTo(1), "never twice");
        }

        [UnityTest]
        public IEnumerator D_StartNewGameAfterCompletion_ReloadReplaysOpening()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            yield return CompleteOpening();
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            GameSessionState.StartNewGame();
            var old = director;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitForNewDirector(old);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            yield return WaitForDialogueStart();
        }

        sealed class StartProbe : MonoBehaviour
        {
            public Chapter0Director target;
            public int received;
            public bool startedBeforeEvent;
            void Start()
            {
                startedBeforeEvent = !target.HasGameplayStarted;
                target.GameplayStarted += () => received++;
            }
        }

        [UnityTest]
        public IEnumerator D_DirectStart_RaisesAfterSceneStartInitialization_OnlyOnce()
        {
            StartProbe probe = null;
            onLoadedExtra = d =>
            {
                // 씬의 다른 컴포넌트처럼 Start에서 구독하는 후속 컴포넌트
                var go = new GameObject("GameplayStartedProbe");
                SceneManager.MoveGameObjectToScene(go, d.gameObject.scene);
                probe = go.AddComponent<StartProbe>();
                probe.target = d;
            };
            yield return Load(openingSeen: true);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct));
            Assert.That(fader.Alpha, Is.Zero, "no blackout on the direct path");
            Assert.That(gate.IsBlocked, Is.False);
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct gameplay start");
            Assert.That(probe.startedBeforeEvent, Is.True, "the event comes after Start initialization");
            Assert.That(probe.received, Is.EqualTo(1), "a Start-time subscriber does not miss the event");
            Assert.That(Starts(director), Is.EqualTo(1));
            director.enabled = false;
            director.enabled = true;
            yield return Frames(5);
            Assert.That(Starts(director), Is.EqualTo(1), "no duplicate after disable/enable");
            Assert.That(probe.received, Is.EqualTo(1));
        }

        /// <summary>디렉터(실행 순서 100)의 Start 바로 뒤 같은 프레임에 디렉터를 끈다(필요하면 바로 다시 켠다).</summary>
        [DefaultExecutionOrder(200)]
        sealed class DirectorToggleProbe : MonoBehaviour
        {
            public Chapter0Director target;
            public bool reenableSameFrame;
            public bool toggled;
            public bool routineAfterToggle; // 끄고(다시 켠) 직후 디렉터에 Direct 대기 코루틴이 있었는지
            void Start()
            {
                if (target == null) return;
                target.enabled = false;
                if (reenableSameFrame) target.enabled = true;
                routineAfterToggle = DirectRoutine(target) != null;
                toggled = true;
            }
        }

        DirectorToggleProbe AddToggleProbe(Chapter0Director d, bool reenableSameFrame)
        {
            var go = new GameObject("DirectorToggleProbe");
            SceneManager.MoveGameObjectToScene(go, d.gameObject.scene);
            var probe = go.AddComponent<DirectorToggleProbe>();
            probe.target = d;
            probe.reenableSameFrame = reenableSameFrame;
            return probe;
        }

        static Coroutine DirectRoutine(Chapter0Director d) =>
            (Coroutine)typeof(Chapter0Director).GetField("directRoutine", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(d);

        [UnityTest]
        public IEnumerator D_R2_DirectStart_DisabledInStartFrame_OldRoutineStopped_StartsOnceAfterReenable()
        {
            DirectorToggleProbe probe = null;
            onLoadedExtra = d => probe = AddToggleProbe(d, reenableSameFrame: false);
            yield return Load(openingSeen: true);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct));
            yield return WaitUntil(() => probe != null && probe.toggled, 5f, "probe toggled the director in its Start frame");
            Assert.That(director.enabled, Is.False);
            Assert.That(probe.routineAfterToggle, Is.False, "disabling clears the direct-start routine reference");
            for (int i = 0; i < 10; i++) yield return null;
            // enabled = false는 코루틴을 멈추지 않는다. 남은 DirectStart가 비활성 중에 시작 조건을 켜면 안 된다(명시적으로 멈춰야 함).
            Assert.That(director.IsGameplayStartPending, Is.False, "the stopped DirectStart routine did not keep running while disabled: " + Diag());
            Assert.That(director.HasGameplayStarted, Is.False);
            Assert.That(Starts(director), Is.Zero);
            director.enabled = true;
            Assert.That(DirectRoutine(director), Is.Not.Null, "re-enabling starts a fresh direct-start wait");
            Assert.That(director.HasGameplayStarted, Is.False, "Direct still waits one frame after re-enabling");
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct gameplay start after re-enable");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(Starts(director), Is.EqualTo(1), "GameplayStarted exactly once");
            Assert.That(DirectRoutine(director), Is.Null);
        }

        [UnityTest]
        public IEnumerator D_R2_DirectStart_DisableAndReenableInSameFrame_StartsExactlyOnce()
        {
            DirectorToggleProbe probe = null;
            onLoadedExtra = d => probe = AddToggleProbe(d, reenableSameFrame: true);
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => probe != null && probe.toggled, 5f, "probe toggled the director in its Start frame");
            Assert.That(director.enabled, Is.True);
            Assert.That(probe.routineAfterToggle, Is.True, "re-enabling in the same frame starts a fresh direct-start wait");
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct gameplay start");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(Starts(director), Is.EqualTo(1), "neither missed nor duplicated");
            Assert.That(DirectRoutine(director), Is.Null);
        }

        // ================================================================== E. 소유권 및 낙하 복구

        [UnityTest]
        public IEnumerator E_OtherGateAndSuspendOwners_AreKept()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var otherBlock = new object();
            var otherSuspend = new object();
            gate.Block(otherBlock);
            recovery.Suspend(otherSuspend);
            yield return CompleteOpening();
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), Diag());
            Assert.That(gate.IsBlockedBy(opening), Is.False);
            Assert.That(gate.IsBlockedBy(otherBlock), Is.True, "another block is kept after the opening");
            Assert.That(recovery.IsSuspendedBy(opening), Is.False);
            Assert.That(recovery.IsSuspendedBy(otherSuspend), Is.True, "another suspend is kept after the opening");
            Assert.That(Starts(director), Is.EqualTo(1));
            gate.Unblock(otherBlock);
            recovery.Resume(otherSuspend);
        }

        [UnityTest]
        public IEnumerator E_ExternalRecoveryDuringDialogue_WaitsForRecovery_ThenAbnormal()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            bool recoveringAtStart = true;
            director.GameplayStarted += () => recoveringAtStart = recovery.IsRecovering;
            Assert.That(recovery.RequestRecovery(), Is.True, "external request ignores the suspend");
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.WaitingRecovery || opening.State == Chapter0OpeningState.Completed, 5f, "opening reacts to the recovery");
            Assert.That(runner.IsPlaying, Is.False, "the opening's dialogue was stopped");
            Assert.That(gate.IsBlockedBy(opening), Is.True, "opening keeps its block while the recovery runs");
            Assert.That(recovery.IsSuspendedBy(opening), Is.True);
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 10f, "opening end after recovery", () =>
            {
                if (recovery.IsRecovering) Assert.That(Starts(director), Is.Zero, "no GameplayStarted before the recovery ends: " + Diag());
            });
            AssertSafeAbnormalEnd(director);
            Assert.That(recoveringAtStart, Is.False, "GameplayStarted only after the recovery finished");
            Assert.That(opening.LastIssue, Does.Contain("recovery"));
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            yield return WaitUntil(() => fader.Alpha <= 0f, 3f, "screen clear");
            Assert.That(gate.IsBlocked, Is.False, "no permanent block");
        }

        [UnityTest]
        public IEnumerator E_RecoveryDuringFadeIn_KeepsRecoveryScreen_EndsAbnormalAfterRecovery()
        {
            yield return Load();
            UseFadeInSeconds(2f);
            yield return WaitForDialogueStart();
            yield return ReachFadingIn();
            var openingFade = opening.FadeInHandle;
            bool recoveringAtStart = true;
            director.GameplayStarted += () => recoveringAtStart = recovery.IsRecovering;
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return null;
            Assert.That(openingFade.Status, Is.EqualTo(FadeStatus.Replaced), "the recovery took the screen");
            var recoveryFade = fader.Current;
            Assert.That(recoveryFade, Is.Not.SameAs(openingFade));
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 10f, "opening end after recovery", () =>
            {
                if (recovery.IsRecovering)
                {
                    Assert.That(Starts(director), Is.Zero, "no GameplayStarted before the recovery ends: " + Diag());
                    Assert.That(fader.Current == recoveryFade || !recovery.IsRecovering || fader.Current.TargetAlpha <= 0f, Is.True,
                        "the opening never overwrites the recovery's screen: " + Diag());
                }
            });
            AssertSafeAbnormalEnd(director);
            Assert.That(recoveringAtStart, Is.False);
            Assert.That(opening.LastIssue, Does.Contain("replaced"));
            yield return WaitUntil(() => fader.Alpha <= 0f, 3f, "screen clear (no permanent black)");
            Assert.That(gate.IsBlocked, Is.False);
        }

        // ================================================================== F. 비정상 종료

        [UnityTest]
        public IEnumerator F_RunnerDisabled_EndsAbnormal_SafelyFadesIn()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            runner.enabled = false; // Shutdown: 종료 이벤트 없음 → 감시 경로
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            AssertSafeAbnormalEnd(director);
            Assert.That(opening.LastIssue, Does.Contain("disabled"));
            Assert.That(fader.Alpha, Is.Zero, "screen restored");
            runner.enabled = true;
            yield return Frames(5);
            Assert.That(runner.IsPlaying, Is.False, "the opening does not restart the dialogue");
        }

        [UnityTest]
        public IEnumerator F_RunnerInterrupt_EndsAbnormal()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            Assert.That(runner.Interrupt(), Is.True);
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            AssertSafeAbnormalEnd(director);
            Assert.That(opening.LastIssue, Does.Contain("Interrupted"));
            Assert.That(fader.Alpha, Is.Zero);
        }

        [UnityTest]
        public IEnumerator F_ReplacedByAnotherDialogue_EndsAbnormal_OtherPlaybackUntouched()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var other = ScriptableObject.CreateInstance<DialogueSequence>();
            other.sequenceId = "TEST-OTHER";
            other.lines = new List<DialogueLine> { new("x", "앨리스", "다른 대사", DialogueAdvanceMode.Manual) };
            temporary.Add(other);
            Assert.That(runner.Play(other, DialoguePlayMode.Cutscene), Is.True);
            var otherToken = runner.GateToken;
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            AssertSafeAbnormalEnd(director);
            Assert.That(runner.IsPlaying, Is.True, "the other playback is not interrupted by the opening");
            Assert.That(runner.CurrentSequence, Is.SameAs(other));
            Assert.That(gate.IsBlockedBy(otherToken), Is.True, "the other playback keeps its block");
            Assert.That(view.IsShown, Is.True);
            runner.Interrupt();
        }

        [UnityTest]
        public IEnumerator F_FadeInCancelled_EndsAbnormal_ScreenCleared()
        {
            yield return Load();
            UseFadeInSeconds(2f);
            yield return WaitForDialogueStart();
            yield return ReachFadingIn();
            Assert.That(fader.Cancel(opening.FadeInHandle), Is.True);
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            AssertSafeAbnormalEnd(director);
            Assert.That(opening.LastIssue, Does.Contain("cancelled"));
            Assert.That(fader.Alpha, Is.Zero, "the opening clears its own cancelled fade (no permanent black)");
        }

        [UnityTest]
        public IEnumerator F_FadeInReplaced_EndsAbnormal_OtherOwnersScreenKept()
        {
            yield return Load();
            UseFadeInSeconds(2f);
            yield return WaitForDialogueStart();
            yield return ReachFadingIn();
            var other = fader.FadeOut(0f); // 다른 시스템이 화면을 맡음
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            AssertSafeAbnormalEnd(director);
            Assert.That(opening.FadeInHandle.Status, Is.EqualTo(FadeStatus.Replaced));
            Assert.That(fader.Current, Is.SameAs(other), "the other owner's request is untouched");
            Assert.That(fader.Alpha, Is.EqualTo(1f), "the other owner's black is not cleared by the opening");
            Assert.That(gate.IsBlocked, Is.False);
            fader.ReleaseIfCurrent(other);
        }

        // ================================================================== G. 생명주기

        [UnityTest]
        public IEnumerator G_OpeningDisabled_AbortsSilently_ReleasesOnlyOwn_DoesNotResume()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var otherBlock = new object();
            var otherSuspend = new object();
            gate.Block(otherBlock);
            recovery.Suspend(otherSuspend);
            opening.enabled = false;
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted));
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Aborted));
            Assert.That(runner.IsPlaying, Is.False, "the opening's own dialogue is interrupted");
            Assert.That(fader.Alpha, Is.Zero, "its own blackout is released");
            Assert.That(gate.IsBlockedBy(opening), Is.False);
            Assert.That(gate.IsBlockedBy(otherBlock), Is.True);
            Assert.That(recovery.IsSuspendedBy(opening), Is.False);
            Assert.That(recovery.IsSuspendedBy(otherSuspend), Is.True);
            opening.enabled = false; // 중복 정리
            opening.enabled = true;  // 재개하지 않음
            yield return Frames(30);
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted));
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(Starts(director), Is.Zero, "no GameplayStarted on abort");
            Assert.That(director.IsGameplayStartPending, Is.False);
            Assert.That(GameSessionState.OpeningSeen, Is.False);
            Object.Destroy(opening.gameObject.GetComponent<Chapter0Opening>());
            yield return null;
            Assert.That(gate.IsBlockedBy(otherBlock), Is.True, "destroy after abort releases nothing else");
            Assert.That(recovery.IsSuspendedBy(otherSuspend), Is.True);
            gate.Unblock(otherBlock);
            recovery.Resume(otherSuspend);
        }

        [UnityTest]
        public IEnumerator G_SceneUnloadDuringDialogue_NoStartNoSeen_NoErrors()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var old = director;
            var empty = SceneManager.CreateScene("OpeningUnloadEmpty_" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(ScenePath));
            yield return Frames(5);
            Assert.That(old == null, Is.True);
            Assert.That(Starts(old), Is.Zero);
            Assert.That(GameSessionState.OpeningSeen, Is.False);
        }

        [UnityTest]
        public IEnumerator G_GameplayStartedSubscriberThrows_OthersStillReceive()
        {
            int second = 0;
            onLoadedExtra = d =>
            {
                d.GameplayStarted += () => throw new InvalidOperationException("boom-gameplay-started");
                d.GameplayStarted += () => second++;
            };
            LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: boom-gameplay-started"));
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "gameplay start");
            Assert.That(second, Is.EqualTo(1), "a throwing subscriber does not stop later subscribers");
            Assert.That(Starts(director), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator G_SubscriberDisablesDirector_EventStillDelivered_NoDuplicate()
        {
            int second = 0;
            onLoadedExtra = d =>
            {
                d.GameplayStarted += () => d.enabled = false;
                d.GameplayStarted += () => second++;
            };
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "gameplay start");
            Assert.That(director.enabled, Is.False);
            Assert.That(second, Is.EqualTo(1), "the start already happened; remaining subscribers still get it");
            director.enabled = true;
            yield return Frames(5);
            Assert.That(second, Is.EqualTo(1));
            Assert.That(Starts(director), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator G_SubscriberRequestsRestart_RestartProceeds_NewDirectorStartsOnce()
        {
            bool restarted = false;
            int second = 0;
            Chapter0Director first = null;
            onLoadedExtra = d =>
            {
                if (first != null) return; // 새 씬에는 붙이지 않는다
                first = d;
                d.GameplayStarted += () => { if (!restarted) restarted = d.RequestRestart(); };
                d.GameplayStarted += () => second++;
            };
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => restarted, 5f, "restart from a GameplayStarted subscriber");
            Assert.That(second, Is.EqualTo(1));
            yield return WaitForNewDirector(first);
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "new director start");
            yield return Frames(5);
            Assert.That(Starts(director), Is.EqualTo(1));
            Assert.That(Starts(first), Is.EqualTo(1));
        }

        // ================================================================== H. 개발 도구

        [UnityTest]
        public IEnumerator H_DuringOpening_CtrlF6F7F10F11_AreIgnored_CtrlF5Allowed()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            Assert.That(dev, Is.Not.Null);
            Assert.That(dev.OpeningActive, Is.True);
            Vector3 before = player.transform.position;
            yield return CtrlKey(Key.F6);
            Assert.That(dev.LastAction, Does.Contain("ignored"), "Ctrl+F6 diagnostic");
            yield return CtrlKey(Key.F7);
            Assert.That(dev.LastAction, Does.Contain("ignored"), "Ctrl+F7 diagnostic");
            Assert.That(Vector3.Distance(player.transform.position, before), Is.LessThan(0.05f), "not moved off the map");
            yield return CtrlKey(Key.F10);
            Assert.That(dev.LastAction, Does.Contain("ignored"), "Ctrl+F10 diagnostic");
            yield return CtrlKey(Key.F11);
            Assert.That(dev.LastAction, Does.Contain("ignored"), "Ctrl+F11 diagnostic");
            Assert.That(opening.OwnsCurrentDialogue, Is.True, "the opening dialogue was not replaced");
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Dialogue));
            var old = director;
            yield return CtrlKey(Key.F5);
            Assert.That(old == null || old.IsRestarting, Is.True, "Ctrl+F5 still restarts: " + dev.LastAction);
            yield return WaitForNewDirector(old);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
        }

        [UnityTest]
        public IEnumerator H_PendingDelayedSample_IsDroppedDuringOpening_AndNeverFiresAfter()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var sample = (DialogueSequence)typeof(DevChapter0Tools).GetField("cutsceneSample", flags).GetValue(dev);
            Assert.That(sample, Is.Not.Null);
            Assert.That(sample, Is.Not.SameAs(opening.Sequence), "dev sample is separate from the real opening");
            // 오프닝 전에 예약돼 있던 지연 샘플을 재현한다(오프닝 중에는 새 예약이 막혀 있어 내부 필드로 만든다).
            typeof(DevChapter0Tools).GetField("pendingSample", flags).SetValue(dev, sample);
            typeof(DevChapter0Tools).GetField("pendingTime", flags).SetValue(dev, Time.unscaledTime + 0.3f);
            yield return Frames(2);
            Assert.That(dev.LastAction, Does.Contain("dropped"));
            Assert.That(opening.OwnsCurrentDialogue, Is.True, "the pending sample did not replace the opening");
            yield return CompleteOpening();
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed));
            float until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until)
            {
                Assert.That(runner.IsPlaying, Is.False, "the dropped sample never fires after the opening: " + Diag());
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator H_CtrlShiftF5_AfterCompletion_NewGameRestart_ReplaysOpening()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            yield return CompleteOpening();
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            int serial = GameSessionState.SessionSerial;
            var old = director;
            yield return CtrlKey(Key.F5, shift: true);
            Assert.That(dev == null || dev.LastAction.Contains("new game restart requested"), Is.True, dev != null ? dev.LastAction : "");
            yield return WaitForNewDirector(old);
            Assert.That(GameSessionState.OpeningSeen, Is.False, "new game");
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial + 1));
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening));
            yield return WaitForDialogueStart();
        }

        [UnityTest]
        public IEnumerator H_CtrlShiftF9_DuringOpening_MarksSeenAndRestarts_SkipsOpening()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            var old = director;
            yield return CtrlKey(Key.F9, shift: true);
            Assert.That(dev == null || dev.LastAction.Contains("opening-seen restart requested"), Is.True, dev != null ? dev.LastAction : "");
            Assert.That(old == null || old.Progress.CurrentObjectiveId == Chapter0ObjectiveIds.None, Is.True, "Ctrl+Shift+F9 does not run the Ctrl+F9 progress tool");
            yield return WaitForNewDirector(old);
            Assert.That(GameSessionState.OpeningSeen, Is.True);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct));
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct start");
            Assert.That(Starts(director), Is.EqualTo(1));
            Assert.That(Starts(old), Is.Zero, "the aborted opening scene never started gameplay");
        }

        [UnityTest]
        public IEnumerator H_DevRestart_RejectedFailedOrCancelled_KeepsSession()
        {
            yield return Load();
            yield return WaitForDialogueStart();
            director.ScenePathOverride = BadScenePath;

            // 로드 실패(실제 키 입력)
            LogAssert.Expect(LogType.Error, new Regex("Scene is not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex(@"\[Chapter0Director\] Restart failed"));
            yield return CtrlKey(Key.F9, shift: true);
            yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");
            Assert.That(GameSessionState.OpeningSeen, Is.False, "failed opening-seen restart does not mark seen");

            // 중복 요청 거부
            LogAssert.Expect(LogType.Error, new Regex("Scene is not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex(@"\[Chapter0Director\] Restart failed"));
            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(director.RequestRestart(Chapter0RestartSession.MarkOpeningSeen), Is.False, "duplicate request rejected");
            yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");
            Assert.That(GameSessionState.OpeningSeen, Is.False, "rejected duplicate does not mark seen");

            // 로드 요청 전 취소
            Assert.That(director.RequestRestart(Chapter0RestartSession.MarkOpeningSeen), Is.True);
            director.enabled = false;
            yield return Frames(3);
            Assert.That(director.IsRestarting, Is.False);
            Assert.That(GameSessionState.OpeningSeen, Is.False, "cancelled opening-seen restart does not mark seen");
            director.enabled = true;

            // 새 게임 재시작 실패: 이미 본 세션이 유지된다
            GameSessionState.MarkOpeningSeen();
            int serial = GameSessionState.SessionSerial;
            LogAssert.Expect(LogType.Error, new Regex("Scene is not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex(@"\[Chapter0Director\] Restart failed"));
            yield return CtrlKey(Key.F5, shift: true);
            yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");
            Assert.That(GameSessionState.OpeningSeen, Is.True, "failed new-game restart keeps the session");
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial));
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Dialogue), "the opening keeps running through the failed restarts");
        }

        [UnityTest]
        public IEnumerator H_InGameplay_ExistingDevToolsStillWork()
        {
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "direct start");
            Assert.That(dev.OpeningActive, Is.False);
            yield return CtrlKey(Key.F10);
            Assert.That(runner.IsPlaying, Is.True, "Ctrl+F10 plays the dev cutscene sample in gameplay: " + dev.LastAction);
            Assert.That(runner.CurrentSequence.developmentOnly, Is.True);
            runner.Interrupt();
            yield return Frames(2);
            Vector3 before = player.transform.position;
            yield return CtrlKey(Key.F6);
            Assert.That(dev.LastAction, Does.Contain("dropped off map"), dev.LastAction);
            Assert.That(Vector3.Distance(player.transform.position, before), Is.GreaterThan(10f));
        }

        // ================================================================== I. 씬 구성(빌더 결과)

        [UnityTest]
        public IEnumerator I_SceneWiring_SingleOpening_AllReferences_RealDataNotDevSample()
        {
            yield return Load();
            Assert.That(Object.FindObjectsByType<Chapter0Opening>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<Chapter0Director>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<DialogueRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<ScreenFader>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(opening, Is.Not.Null, "director references the opening");
            Assert.That(opening.gameObject, Is.SameAs(director.gameObject), "opening lives on GameFlow");
            object F(string name) => typeof(Chapter0Opening).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(opening);
            Assert.That(F("dialogueRunner"), Is.SameAs(runner));
            Assert.That(F("fader"), Is.SameAs(fader));
            Assert.That(F("inputGate"), Is.SameAs(gate));
            Assert.That(F("recovery"), Is.SameAs(recovery));
            Assert.That(F("playerCamera"), Is.SameAs(cam));
            Assert.That(F("player"), Is.SameAs(player));
            Assert.That(F("lockOn"), Is.SameAs(player.GetComponent<PlayerLockOn>()));
            var seq = (DialogueSequence)F("sequence");
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath(seq), Is.EqualTo(OpeningAssetPath));
            Assert.That(seq.developmentOnly, Is.False);
            Assert.That(seq.sequenceId, Is.EqualTo("C0-OPENING"));
            Assert.That(UnityEditor.AssetDatabase.GetAssetPath((Object)F("fadeTuning")), Is.EqualTo(FadeTuningPath));
            var devSample = (DialogueSequence)typeof(DevChapter0Tools).GetField("cutsceneSample", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dev);
            Assert.That(devSample, Is.Not.Null.And.Not.SameAs(seq), "dev sample kept and separate");
            Assert.That(devSample.developmentOnly, Is.True);
        }
    }
}
#endif
