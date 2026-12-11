#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// DialogueRunner(TD-04, DD-035)를 실제 Player 프리팹·GameplayInputGate·GameHud 프리팹과 가상 키보드·게임패드(InputTestFixture, DD-041)로 검증한다.
    /// 프레임 시간은 Time.captureDeltaTime 1/60 s로 고정한다. 입력 이벤트는 다음 프레임 시작에 처리되어 그 프레임의 Update들이 "이번 프레임" 입력으로 본다.
    /// </summary>
    public sealed class DialogueRunnerTests : LockOnFixture
    {
        readonly InputTestFixture input = new();
        Keyboard keyboard;
        Gamepad gamepad;
        Mouse mouse;
        GameplayInputGate gate;
        DialogueRunner runner;
        AudioSource voice;
        GameHud hud;
        DialogueView view;
        int jumps;
        readonly List<string> events = new();
        bool fixtureActive, worldCreated;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            InputFixtureActions.Remember();
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                gamepad = InputSystem.AddDevice<Gamepad>();
                mouse = InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUp();
                throw;
            }
            worldCreated = true;
            yield return SetUpWorld();
            try
            {
                gate = player.AddComponent<GameplayInputGate>();
                reader.Gate = gate;
                reader.InputAllowedOverride = true;
                reader.enabled = true;
                pc.ManualSimulation = false;
                jumps = 0;
                held.Clear();
                events.Clear();
                pc.Jumped += OnJumped;

                var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
                extras.Add(hudGo);
                hud = hudGo.GetComponent<GameHud>();
                view = hud.DialogueView;
                var go = new GameObject("DialogueRunner");
                go.SetActive(false);
                voice = go.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                runner = go.AddComponent<DialogueRunner>();
                runner.InputGate = gate;
                runner.View = view;
                runner.VoiceSource = voice;
                runner.FocusOverride = true;
                go.SetActive(true);
                extras.Add(go);
                runner.SequenceStarted += s => events.Add("seq+");
                runner.LineStarted += (s, i) => events.Add("start" + i);
                runner.LineCompleted += (s, i) => events.Add("done" + i);
                runner.LineEnded += (s, i) => events.Add("end" + i);
                runner.SequenceEnded += (s, r) => events.Add("seq-" + r);
                Time.captureDeltaTime = 1f / 60f;
            }
            catch
            {
                CleanUp();
                throw;
            }
            yield return Step(2);
        }

        void OnJumped() => jumps++;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                CleanUpWorld();
                yield return null;
            }
            finally
            {
                CleanUpInput();
            }
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUp()
        {
            try { CleanUpWorld(); }
            finally { CleanUpInput(); }
        }

        void CleanUpWorld()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            if (!worldCreated) return;
            worldCreated = false;
            if (pc != null) pc.Jumped -= OnJumped;
            if (reader != null) { reader.enabled = false; reader.InputAllowedOverride = null; }
            TearDownWorld();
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

        static IEnumerator Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        readonly HashSet<Key> held = new();
        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }
        void PadSouth(bool down) => InputSystem.QueueStateEvent(gamepad, down ? new GamepadState().WithButton(GamepadButton.South) : new GamepadState());

        /// <summary>Space를 한 번 눌렀다 뗀다(누른 프레임에 처리됨).</summary>
        IEnumerator Tap()
        {
            Press(Key.Space);
            yield return Step();
            Release(Key.Space);
            yield return Step();
        }

        DialogueSequence Seq(params DialogueLine[] lines)
        {
            var s = ScriptableObject.CreateInstance<DialogueSequence>();
            s.sequenceId = "test" + extras.Count;
            s.lines = new List<DialogueLine>(lines);
            extras.Add(s);
            return s;
        }

        static DialogueLine M(string id, string text, bool hint = false) => new(id, "앨리스", text, DialogueAdvanceMode.Manual) { showAdvanceHint = hint };
        static DialogueLine A(string id, string text) => new(id, "앨리스", text, DialogueAdvanceMode.Auto);

        // ------------------------------------------------------------------ 수동 진행과 입력 누수

        [UnityTest]
        public IEnumerator Cutscene_SpaceCompletesThenAdvances_EndReleasesGate_NoJumpLeak()
        {
            int ended = 0;
            DialogueEndReason reason = DialogueEndReason.None;
            Assert.That(runner.Play(Seq(M("a", "가나다라마바사아자차카타파하"), M("b", "끝")), DialoguePlayMode.Cutscene, r => { ended++; reason = r; }), Is.True);
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True, "cutscene blocks gameplay input before the first line");
            yield return Step(3);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing));
            Press(Key.Space);
            yield return Step();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), "first press completes the line");
            Assert.That(runner.LineIndex, Is.Zero, "and does not also advance");
            Assert.That(view.VisibleCharacters, Is.EqualTo(14));
            Assert.That(view.AdvanceMarkerVisible, Is.True, "(SPACE) marker after a manual line completes");
            yield return Step(20);
            Assert.That(runner.LineIndex, Is.Zero, "holding Space does not advance");
            Release(Key.Space);
            yield return Step(2);
            yield return Tap();
            Assert.That(runner.LineIndex, Is.EqualTo(1));
            Assert.That(view.AdvanceMarkerVisible, Is.False, "marker from the previous line is cleared");
            yield return Step(10);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
            Press(Key.Space); // 마지막 줄을 끝내는 입력을 누른 채 유지
            yield return Step();
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(ended, Is.EqualTo(1));
            Assert.That(reason, Is.EqualTo(DialogueEndReason.Completed));
            Assert.That(gate.IsBlocked, Is.False, "gate released on completion");
            Assert.That(view.IsShown, Is.False);
            yield return Step(15);
            Assert.That(jumps, Is.Zero, "the Space that ended the cutscene, held, never jumps (JumpReleaseGuard)");
            Release(Key.Space);
            yield return Step(2);
            Press(Key.Space);
            yield return Step(2);
            Assert.That(jumps, Is.EqualTo(1), "a fresh press after release jumps again");
            Release(Key.Space);
            yield return Step(40);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1", "done1", "end1", "seq-Completed" }, events);
        }

        [UnityTest]
        public IEnumerator SpaceHeldAtStart_IsIgnoredUntilReleased()
        {
            Press(Key.Space);
            yield return Step(3);
            runner.Play(Seq(M("a", "가나다라마바사아자차카타파하하하하하하하하하하하하하하하하하하하")), DialoguePlayMode.Cutscene);
            yield return Step(10);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), "Space held before start does not complete the line");
            Assert.That(runner.AdvanceSuppressed, Is.True);
            Release(Key.Space);
            yield return Step(2);
            Assert.That(runner.AdvanceSuppressed, Is.False);
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), "a fresh press after release works");
        }

        [UnityTest]
        public IEnumerator PressOnStartFrame_IsIgnored()
        {
            runner.Play(Seq(M("a", "가나다라마바사아자차카타파하하하하하하하하하하하하하하하하하하하")), DialoguePlayMode.Cutscene);
            Press(Key.Space); // 시작한 프레임 직후 처리되는 입력
            yield return Step();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing));
            Release(Key.Space);
            yield return Step(2);
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
        }

        [UnityTest]
        public IEnumerator AutoLine_IgnoresSpace_AndHeldSpaceIsNotAppliedToNextManualLine()
        {
            runner.Play(Seq(A("a", "가나"), M("b", "가나다라마바사아자차카타파하하하하하하하하하하하하하하하하하하하")), DialoguePlayMode.Cutscene);
            float started = Time.time;
            yield return Step(5);
            yield return Tap();
            Assert.That(runner.LineIndex, Is.Zero, "Space never skips an auto line");
            Press(Key.Space); // 자동 줄이 끝나는 동안 계속 누름
            while (runner.LineIndex == 0 && Time.time - started < 4f) yield return null;
            float t = Time.time - started;
            Assert.That(runner.LineIndex, Is.EqualTo(1), $"auto line ended by time ({t:F2}s)");
            Assert.That(t, Is.EqualTo(2f / 30f + 1.5f).Within(0.05f), "no-voice auto wait = clamp(1 + 2 x 0.05, 1.5, 4) after typing");
            yield return Step(3);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), "Space held across the switch does not complete the new manual line");
            Release(Key.Space);
            yield return Step();
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
        }

        [UnityTest]
        public IEnumerator Cutscene_BlocksMoveAndJump_WhileTyping()
        {
            Vector3 start = player.transform.position;
            runner.Play(Seq(M("a", "가나다라마바사아자차카타파하")), DialoguePlayMode.Cutscene);
            Press(Key.W, Key.LeftShift);
            yield return Step(30);
            Assert.That((player.transform.position - start).magnitude, Is.LessThan(0.01f), "no movement during cutscene dialogue");
            Assert.That(jumps, Is.Zero);
            Release(Key.W, Key.LeftShift);
            runner.Interrupt();
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator Gamepad_SouthAdvances_KeyboardAndGamepadTogetherCountOnce()
        {
            runner.Play(Seq(M("a", "가나다라마바사아자차카타파하"), M("b", "둘째"), M("c", "셋째")), DialoguePlayMode.Cutscene);
            yield return Step(3);
            Press(Key.Space);
            PadSouth(true);
            yield return Step();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), "simultaneous keyboard + gamepad press = one action");
            Assert.That(runner.LineIndex, Is.Zero);
            Release(Key.Space);
            PadSouth(false);
            yield return Step(2);
            PadSouth(true);
            yield return Step();
            PadSouth(false);
            yield return Step();
            Assert.That(runner.LineIndex, Is.EqualTo(1), "gamepad south advances");
            Assert.That(jumps, Is.Zero, "buttonSouth (also Jump) does not jump during the cutscene");
            runner.Interrupt();
            yield return Step(3);
        }

        [UnityTest]
        public IEnumerator FocusLost_IgnoresAdvance_AndRequiresReleaseAfterRegain()
        {
            runner.Play(Seq(M("a", "가나다라마바사아자차카타파하하하하하하하하하하하하하하하하하하하")), DialoguePlayMode.Cutscene);
            yield return Step(2);
            runner.FocusOverride = false;
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), "no advance without focus");
            Press(Key.Space);
            yield return Step();
            runner.FocusOverride = true; // 누른 채로 포커스 복귀
            yield return Step(3);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing), "input held through focus return is ignored");
            Release(Key.Space);
            yield return Step();
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
        }

        // ------------------------------------------------------------------ 게임플레이 방식

        [UnityTest]
        public IEnumerator Gameplay_AutoLine_KeepsMoveAndJump_SpaceDoesNotTouchDialogue()
        {
            Vector3 start = player.transform.position;
            Assert.That(runner.Play(Seq(A("fr", "어디로 도망간거야…")), DialoguePlayMode.Gameplay), Is.True);
            Assert.That(gate.IsBlocked, Is.False, "gameplay dialogue does not block input");
            Assert.That(runner.GateToken, Is.Null);
            Press(Key.W);
            yield return Step(20);
            Assert.That((player.transform.position - start).magnitude, Is.GreaterThan(0.3f), "player moves during gameplay dialogue");
            var state = runner.State;
            int line = runner.LineIndex;
            Press(Key.Space);
            yield return Step(2);
            Assert.That(jumps, Is.EqualTo(1), "Space still jumps");
            Assert.That(runner.LineIndex, Is.EqualTo(line));
            Release(Key.Space, Key.W);
            float t = 0f;
            while (runner.IsPlaying && t < 5f) { t += 1f / 60f; yield return null; }
            Assert.That(runner.IsPlaying, Is.False, "auto line ends by time");
            Assert.That(events[events.Count - 1], Is.EqualTo("seq-Completed"));
            yield return Step(40);
        }

        [UnityTest]
        public IEnumerator Gameplay_ManualLine_IsRejected_WithoutSideEffects()
        {
            Assert.That(runner.Play(Seq(M("m", "수동")), DialoguePlayMode.Gameplay), Is.False);
            Assert.That(runner.LastError, Does.Contain("manual"));
            Assert.That(events, Is.Empty);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(view.IsShown, Is.False);
            yield return Step();
        }

        // ------------------------------------------------------------------ 소유권·교체·재진입·생명주기

        [UnityTest]
        public IEnumerator Interrupt_ReleasesOnlyOwnBlock_EndsOnce()
        {
            var other = new object();
            gate.Block(other); // 예: 낙하 복구나 진행 관리자의 제한
            int ended = 0;
            runner.Play(Seq(M("a", "가나다")), DialoguePlayMode.Cutscene, r => ended++);
            var token = runner.GateToken;
            yield return Step(2);
            Assert.That(runner.Interrupt(), Is.True);
            Assert.That(runner.Interrupt(), Is.False);
            Assert.That(gate.IsBlockedBy(token), Is.False);
            Assert.That(gate.IsBlockedBy(other), Is.True, "another owner's block is kept");
            Assert.That(ended, Is.EqualTo(1));
            Assert.That(view.IsShown, Is.False);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "seq-Interrupted" }, events);
            gate.Unblock(other);
            Assert.That(runner.Interrupt(), Is.False, "interrupt while idle does nothing");
            yield return Step();
        }

        [UnityTest]
        public IEnumerator Replace_CutsceneToCutscene_HasNoUnblockedMoment()
        {
            int released = 0;
            void OnReleased() => released++;
            gate.Released += OnReleased;
            try
            {
                var endedFirst = new List<DialogueEndReason>();
                runner.Play(Seq(M("a", "첫째")), DialoguePlayMode.Cutscene, endedFirst.Add);
                var first = runner.GateToken;
                yield return Step(2);
                bool blockedInHandler = false;
                runner.SequenceEnded += (s, r) => blockedInHandler = gate.IsBlocked;
                Assert.That(runner.Play(Seq(M("b", "둘째")), DialoguePlayMode.Cutscene), Is.True);
                Assert.That(released, Is.Zero, "the new block is taken before the old one is released");
                Assert.That(blockedInHandler, Is.True, "input is blocked even while the old sequence's end is reported");
                Assert.That(gate.IsBlockedBy(first), Is.False);
                Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
                CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, endedFirst);
                CollectionAssert.AreEqual(new[] { "seq+", "start0", "seq-Interrupted", "seq+", "start0" }, events);
                runner.Interrupt();
                Assert.That(released, Is.EqualTo(1));
            }
            finally { gate.Released -= OnReleased; }
            yield return Step();
        }

        [UnityTest]
        public IEnumerator Replace_BetweenModes_TogglesBlock()
        {
            runner.Play(Seq(M("a", "첫째")), DialoguePlayMode.Cutscene);
            yield return Step();
            Assert.That(runner.Play(Seq(A("b", "자동")), DialoguePlayMode.Gameplay), Is.True);
            Assert.That(gate.IsBlocked, Is.False, "cutscene -> gameplay releases the block");
            Assert.That(runner.Play(Seq(M("c", "다시 컷신")), DialoguePlayMode.Cutscene), Is.True);
            Assert.That(gate.IsBlocked, Is.True, "gameplay -> cutscene blocks");
            runner.Interrupt();
            yield return Step();
        }

        [UnityTest]
        public IEnumerator InvalidReplacement_KeepsCurrentPlayback()
        {
            runner.Play(Seq(M("a", "가나다")), DialoguePlayMode.Cutscene);
            var token = runner.GateToken;
            events.Clear();
            var bad = Seq(M("x", ""));
            Assert.That(runner.Play(bad, DialoguePlayMode.Cutscene), Is.False);
            Assert.That(runner.IsPlaying, Is.True);
            Assert.That(gate.IsBlockedBy(token), Is.True);
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "rejected request leaves no extra block");
            Assert.That(events, Is.Empty);
            runner.Interrupt();
            yield return Step();
        }

        [UnityTest]
        public IEnumerator Reentrant_PlayFromOnEnded_StartsNext_WithoutUnblockedFrame()
        {
            int released = 0;
            void OnReleased() => released++;
            gate.Released += OnReleased;
            try
            {
                var second = Seq(M("b", "다음"));
                runner.Play(Seq(M("a", "가")), DialoguePlayMode.Cutscene, r => runner.Play(second, DialoguePlayMode.Cutscene));
                yield return Step(10);
                yield return Tap();
                Assert.That(runner.IsPlaying, Is.True);
                Assert.That(runner.CurrentSequence, Is.SameAs(second));
                Assert.That(gate.IsBlocked, Is.True);
                Assert.That(released, Is.EqualTo(1), "completion releases before the callback; the chained cutscene blocks again in the same frame");
                runner.Interrupt();
            }
            finally { gate.Released -= OnReleased; }
            yield return Step();
        }

        [UnityTest]
        public IEnumerator Reentrant_InterruptFromLineStarted_StopsCleanly()
        {
            runner.LineStarted += (s, i) => { if (i == 1) runner.Interrupt(); };
            runner.Play(Seq(M("a", "가"), M("b", "나")), DialoguePlayMode.Cutscene);
            yield return Step(10);
            yield return Tap();
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(view.IsShown, Is.False);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1", "seq-Interrupted" }, events);
        }

        [UnityTest]
        public IEnumerator Disable_CleansUpSilently_AndDoesNotResume()
        {
            int ended = 0;
            var other = new object();
            gate.Block(other);
            runner.Play(Seq(M("a", "가나다라마바사")), DialoguePlayMode.Cutscene, r => ended++);
            var token = runner.GateToken;
            yield return Step(3);
            events.Clear();
            runner.enabled = false;
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlockedBy(token), Is.False);
            Assert.That(gate.IsBlockedBy(other), Is.True);
            Assert.That(view.IsShown, Is.False);
            Assert.That(voice.clip, Is.Null);
            runner.enabled = true;
            yield return Step(5);
            Assert.That(runner.IsPlaying, Is.False, "re-enable does not resume");
            Assert.That(ended, Is.Zero, "lifecycle cleanup raises no external end callback");
            Assert.That(events, Is.Empty);
            Assert.That(runner.Play(Seq(M("b", "새로")), DialoguePlayMode.Cutscene), Is.True, "plays normally after re-enable");
            Object.Destroy(runner.gameObject);
            yield return Step();
            Assert.That(gate.IsBlockedBy(other), Is.True);
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "destroy releases the runner's block");
            Assert.That(ended, Is.Zero);
            gate.Unblock(other);
        }

        // ------------------------------------------------------------------ 외부 처리기 예외 격리와 입력 제한 소유권(R-1)

        static Regex Boom(string tag) => new("InvalidOperationException: " + tag);

        [UnityTest]
        public IEnumerator OnEndedThrows_WhenReplaced_NewPlaybackStarts_KeepsOnlyNewToken()
        {
            var second = Seq(M("b", "나"));
            runner.Play(Seq(M("a", "가")), DialoguePlayMode.Cutscene, r => throw new System.InvalidOperationException("boom-onEnded"));
            var first = runner.GateToken;
            yield return Step(2);
            LogAssert.Expect(LogType.Exception, Boom("boom-onEnded"));
            int secondEnded = 0;
            Assert.That(runner.Play(second, DialoguePlayMode.Cutscene, r => secondEnded++), Is.True);
            Assert.That(runner.CurrentSequence, Is.SameAs(second));
            Assert.That(gate.IsBlockedBy(first), Is.False);
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "only the new playback's block remains");
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
            yield return Step(10);
            yield return Tap();
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "ending the new playback releases input");
            Assert.That(secondEnded, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SequenceEndedSubscriberThrows_OnCompletion_OnEndedStillRunsOnce_AndCleansUp()
        {
            runner.SequenceEnded += (s, r) => throw new System.InvalidOperationException("boom-seqEnded");
            var clip = AudioClip.Create("voice", 44100 * 5, 1, 44100, false);
            extras.Add(clip);
            var line = M("a", "가");
            line.voiceClip = clip;
            var ended = new List<DialogueEndReason>();
            runner.Play(Seq(line), DialoguePlayMode.Cutscene, ended.Add);
            yield return Step(10);
            LogAssert.Expect(LogType.Exception, Boom("boom-seqEnded"));
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, ended);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(view.IsShown, Is.False);
            Assert.That(voice.isPlaying, Is.False);
            Assert.That(voice.clip, Is.Null);
            yield return Step(3);
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, ended, "no duplicate end");
        }

        [UnityTest]
        public IEnumerator FirstSubscriberThrows_LaterSubscribersAndCallbackStillRun()
        {
            int laterLineStarted = 0, laterEnded = 0, callback = 0;
            runner.LineStarted += (s, i) => throw new System.InvalidOperationException("boom-line-first");
            runner.LineStarted += (s, i) => laterLineStarted++;
            runner.SequenceEnded += (s, r) => throw new System.InvalidOperationException("boom-end-first");
            runner.SequenceEnded += (s, r) => laterEnded++;
            LogAssert.Expect(LogType.Exception, Boom("boom-line-first"));
            runner.Play(Seq(M("a", "가")), DialoguePlayMode.Cutscene, r => callback++);
            Assert.That(laterLineStarted, Is.EqualTo(1), "a later subscriber is not skipped");
            yield return Step(10);
            LogAssert.Expect(LogType.Exception, Boom("boom-end-first"));
            yield return Tap();
            Assert.That(laterEnded, Is.EqualTo(1));
            Assert.That(callback, Is.EqualTo(1));
            Assert.That(gate.IsBlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator StartSubscribersThrow_PlaybackStaysConsistent_AndCanFinish()
        {
            runner.SequenceStarted += s => throw new System.InvalidOperationException("boom-seqStarted");
            runner.LineStarted += (s, i) => throw new System.InvalidOperationException("boom-lineStarted" + i);
            int ended = 0;
            LogAssert.Expect(LogType.Exception, Boom("boom-seqStarted"));
            LogAssert.Expect(LogType.Exception, Boom("boom-lineStarted0"));
            Assert.That(runner.Play(Seq(M("a", "가"), M("b", "나")), DialoguePlayMode.Cutscene, r => ended++), Is.True);
            Assert.That(runner.IsPlaying, Is.True);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Typing));
            Assert.That(view.IsShown, Is.True);
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
            yield return Step(10);
            LogAssert.Expect(LogType.Exception, Boom("boom-lineStarted1"));
            yield return Tap();
            Assert.That(runner.LineIndex, Is.EqualTo(1));
            yield return Step(10);
            yield return Tap();
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "no input block leak");
            Assert.That(ended, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1", "done1", "end1", "seq-Completed" }, events);
        }

        [UnityTest]
        public IEnumerator LineCompletedAndEndedSubscribersThrow_TransitionsContinue_NoDuplicateEnd()
        {
            runner.LineCompleted += (s, i) => throw new System.InvalidOperationException("boom-done" + i);
            runner.LineEnded += (s, i) => throw new System.InvalidOperationException("boom-end" + i);
            int ended = 0;
            LogAssert.Expect(LogType.Exception, Boom("boom-done0"));
            runner.Play(Seq(M("a", "가"), A("b", "나")), DialoguePlayMode.Cutscene, r => ended++);
            yield return Step(10);
            LogAssert.Expect(LogType.Exception, Boom("boom-end0"));
            LogAssert.Expect(LogType.Exception, Boom("boom-done1"));
            LogAssert.Expect(LogType.Exception, Boom("boom-end1"));
            yield return Tap();
            for (int i = 0; i < 300 && runner.IsPlaying; i++) yield return null; // 자동 줄 대기(최대 5초)
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(ended, Is.EqualTo(1));
            Assert.That(gate.IsBlocked, Is.False);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1", "done1", "end1", "seq-Completed" }, events);
        }

        [UnityTest]
        public IEnumerator ReentrantPlayFromEndEvent_WithThrowingSubscriber_OldCallbackDoesNotDamageNewPlayback()
        {
            var first = Seq(M("a", "가"));
            var second = Seq(M("b", "나"));
            runner.SequenceEnded += (s, r) => { if (s == first) runner.Play(second, DialoguePlayMode.Cutscene); };
            runner.SequenceEnded += (s, r) => { if (s == first) throw new System.InvalidOperationException("boom-reentrant"); };
            var firstEnded = new List<DialogueEndReason>();
            runner.Play(first, DialoguePlayMode.Cutscene, firstEnded.Add);
            yield return Step(2);
            LogAssert.Expect(LogType.Exception, Boom("boom-reentrant"));
            Assert.That(runner.Interrupt(), Is.True);
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, firstEnded);
            Assert.That(runner.CurrentSequence, Is.SameAs(second), "the playback started from the end event survives");
            Assert.That(view.IsShown, Is.True, "the old playback's handlers do not hide the new playback's UI");
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
            yield return Step(10);
            yield return Tap();
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "no token leak after the new playback ends");
        }

        [UnityTest]
        public IEnumerator GateReleasedHandlerStartsNewPlayback_DuringInterrupt_NewPlaybackSurvives()
        {
            var second = Seq(M("b", "나"));
            var secondEnded = new List<DialogueEndReason>();
            var firstEnded = new List<DialogueEndReason>();
            bool fired = false;
            void OnReleased()
            {
                if (fired) return;
                fired = true;
                runner.Play(second, DialoguePlayMode.Cutscene, secondEnded.Add);
            }
            runner.Play(Seq(M("a", "가")), DialoguePlayMode.Cutscene, firstEnded.Add);
            yield return Step(2);
            gate.Released += OnReleased;
            try
            {
                Assert.That(runner.Interrupt(), Is.True);
                Assert.That(fired, Is.True);
                CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, firstEnded);
                Assert.That(runner.IsPlaying, Is.True, "the playback started from Released is not interrupted by the outer call");
                Assert.That(runner.CurrentSequence, Is.SameAs(second));
                Assert.That(gate.OwnerCount, Is.EqualTo(1));
                Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
                Assert.That(secondEnded, Is.Empty);
                yield return Step(10);
                yield return Tap();
                Assert.That(runner.IsPlaying, Is.False);
                Assert.That(gate.IsBlocked, Is.False);
                CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, secondEnded);
            }
            finally { gate.Released -= OnReleased; }
        }

        [UnityTest]
        public IEnumerator GateBlockStartedHandlerStartsPlayback_NestedCallWins()
        {
            var nested = Seq(M("n", "나"));
            bool fired = false;
            void OnBlockStarted()
            {
                if (fired) return;
                fired = true;
                runner.Play(nested, DialoguePlayMode.Cutscene);
            }
            gate.BlockStarted += OnBlockStarted;
            try
            {
                LogAssert.Expect(LogType.Warning, new Regex("Play rejected: superseded"));
                Assert.That(runner.Play(Seq(M("o", "가")), DialoguePlayMode.Cutscene), Is.False, "the outer request was superseded");
                Assert.That(runner.CurrentSequence, Is.SameAs(nested), "the later (nested) call wins");
                Assert.That(gate.OwnerCount, Is.EqualTo(1), "the outer request's block is released");
                Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
                runner.Interrupt();
                Assert.That(gate.IsBlocked, Is.False);
            }
            finally { gate.BlockStarted -= OnBlockStarted; }
            yield return Step();
        }

        [UnityTest]
        public IEnumerator RunnerDisabledInEndEventDuringReplacement_ReleasesAllOwnBlocks()
        {
            var first = Seq(M("a", "가"));
            runner.SequenceEnded += (s, r) => { if (s == first) runner.enabled = false; };
            runner.Play(first, DialoguePlayMode.Cutscene);
            yield return Step(2);
            LogAssert.Expect(LogType.Warning, new Regex("Play rejected: superseded"));
            Assert.That(runner.Play(Seq(M("b", "나")), DialoguePlayMode.Cutscene), Is.False);
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "neither the old nor the new token is left behind");
            Assert.That(view.IsShown, Is.False);
            runner.enabled = true;
            yield return Step();
        }

        // ------------------------------------------------------------------ 시작 내부 예외(기술 부채 A)
        // playback.Start 안(상태 Typing 이후)의 UI·음성 처리 예외를 테스트 전용 internal 주입 지점으로 재현한다.

        void FaultOnce(string tag, System.Action beforeThrow = null)
        {
            bool fired = false;
            runner.LineStartFaultForTests = line =>
            {
                if (fired) return;
                fired = true;
                beforeThrow?.Invoke();
                throw new System.InvalidOperationException(tag);
            };
        }

        void AssertFailedStartCleaned(string tag, List<DialogueEndReason> ended)
        {
            Assert.That(runner.IsPlaying, Is.False, "the failed request leaves no playback");
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Idle), "the state machine returns to Idle (not stuck in Typing)");
            Assert.That(runner.CurrentSequence, Is.Null);
            Assert.That(runner.LastError, Does.Contain(tag), "LastError explains the failure");
            Assert.That(view.IsShown, Is.False, "UI hidden");
            Assert.That(voice.isPlaying, Is.False, "voice stopped");
            Assert.That(voice.clip, Is.Null);
            Assert.That(ended, Is.Empty, "no callback for a request whose start failed");
        }

        [UnityTest]
        public IEnumerator StartFault_Cutscene_ReturnsFalse_CleansUp_ReleasesOnlyOwnBlock_ThenPlaysAgain()
        {
            var other = new object();
            gate.Block(other);
            var ended = new List<DialogueEndReason>();
            var line = M("a", "가나다라마바사");
            line.voiceClip = Clip(3f);
            FaultOnce("boom-start-cutscene");
            events.Clear();
            LogAssert.Expect(LogType.Exception, Boom("boom-start-cutscene"));
            Assert.That(runner.Play(Seq(line), DialoguePlayMode.Cutscene, ended.Add), Is.False);
            AssertFailedStartCleaned("boom-start-cutscene", ended);
            Assert.That(runner.GateToken, Is.Null);
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "the failed request's block is released");
            Assert.That(gate.IsBlockedBy(other), Is.True, "other owners are kept");
            yield return Step(10);
            Assert.That(runner.IsPlaying, Is.False, "Update does not tick a half-started playback");
            Assert.That(ended, Is.Empty);
            CollectionAssert.DoesNotContain(events, "seq-Completed");
            CollectionAssert.DoesNotContain(events, "seq-Interrupted");

            runner.LineStartFaultForTests = null;
            var again = new List<DialogueEndReason>();
            Assert.That(runner.Play(Seq(M("b", "나")), DialoguePlayMode.Cutscene, again.Add), Is.True, "plays normally after the failure");
            Assert.That(runner.LastError, Is.Null);
            yield return Step(10);
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, again);
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            gate.Unblock(other);
        }

        [UnityTest]
        public IEnumerator StartFault_Gameplay_ReturnsFalse_CleansUp_ThenPlaysAgain()
        {
            var ended = new List<DialogueEndReason>();
            var line = A("a", "가나다");
            line.voiceClip = Clip(3f);
            FaultOnce("boom-start-gameplay");
            LogAssert.Expect(LogType.Exception, Boom("boom-start-gameplay"));
            Assert.That(runner.Play(Seq(line), DialoguePlayMode.Gameplay, ended.Add), Is.False);
            AssertFailedStartCleaned("boom-start-gameplay", ended);
            Assert.That(gate.IsBlocked, Is.False);
            yield return Step(10);
            Assert.That(runner.IsPlaying, Is.False);

            runner.LineStartFaultForTests = null;
            var again = new List<DialogueEndReason>();
            Assert.That(runner.Play(Seq(A("b", "나")), DialoguePlayMode.Gameplay, again.Add), Is.True);
            float limit = Time.realtimeSinceStartup + 10f;
            while (runner.IsPlaying && Time.realtimeSinceStartup < limit) yield return null;
            if (runner.IsPlaying) Assert.Fail($"auto line did not end within the real-time cap (state {runner.State})");
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, again);
        }

        [UnityTest]
        public IEnumerator StartFault_AfterNestedGameplayPlay_NullTokens_NestedPlaybackSurvives()
        {
            // 바깥·중첩 요청 모두 Gameplay라 토큰이 둘 다 null이다. 바깥 요청의 정리가 토큰 비교만으로 중첩 재생의 sequence·onEnded를 지우면 안 된다.
            var outerEnded = new List<DialogueEndReason>();
            var nestedEnded = new List<DialogueEndReason>();
            var nested = Seq(A("n", "중첩"));
            bool nestedAccepted = false;
            FaultOnce("boom-after-nested", () => nestedAccepted = runner.Play(nested, DialoguePlayMode.Gameplay, nestedEnded.Add));
            LogAssert.Expect(LogType.Exception, Boom("boom-after-nested"));
            Assert.That(runner.Play(Seq(A("o", "바깥")), DialoguePlayMode.Gameplay, outerEnded.Add), Is.False, "the outer request failed");
            Assert.That(nestedAccepted, Is.True);
            Assert.That(runner.IsPlaying, Is.True, "the nested playback is not cancelled by the outer cleanup");
            Assert.That(runner.CurrentSequence, Is.SameAs(nested));
            Assert.That(runner.LineIndex, Is.Zero);
            Assert.That(view.IsShown, Is.True, "the nested playback's UI is not hidden");
            Assert.That(view.BodyText.text, Is.EqualTo("중첩"));
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, outerEnded, "the outer playback was replaced by the nested one (documented contract), never completed");
            float limit = Time.realtimeSinceStartup + 10f;
            while (runner.IsPlaying && Time.realtimeSinceStartup < limit) yield return null;
            if (runner.IsPlaying) Assert.Fail($"nested auto line did not end within the real-time cap (state {runner.State})");
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, nestedEnded, "the nested playback's onEnded survived");
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, outerEnded);
        }

        [UnityTest]
        public IEnumerator StartFault_AfterNestedCutscenePlay_NestedKeepsItsBlock()
        {
            var other = new object();
            gate.Block(other);
            var nestedEnded = new List<DialogueEndReason>();
            var nested = Seq(M("n", "중첩"));
            FaultOnce("boom-after-nested-cutscene", () => runner.Play(nested, DialoguePlayMode.Cutscene, nestedEnded.Add));
            LogAssert.Expect(LogType.Exception, Boom("boom-after-nested-cutscene"));
            Assert.That(runner.Play(Seq(M("o", "바깥")), DialoguePlayMode.Cutscene), Is.False);
            Assert.That(runner.CurrentSequence, Is.SameAs(nested));
            Assert.That(gate.OwnerCount, Is.EqualTo(2), "only the nested playback's block and the other owner remain");
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
            Assert.That(gate.IsBlockedBy(other), Is.True);
            Assert.That(runner.LastError, Is.Null, "the outer failure does not overwrite the winning nested request's diagnostic state");
            yield return Step(10);
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, nestedEnded);
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            gate.Unblock(other);
        }

        [UnityTest]
        public IEnumerator StartFault_ReleasedHandlerStartsNewPlay_DuringFailedCleanup_NewPlaybackSurvives()
        {
            var second = Seq(M("b", "둘째"));
            var secondEnded = new List<DialogueEndReason>();
            var failedEnded = new List<DialogueEndReason>();
            bool fired = false;
            bool secondAccepted = false;
            void OnReleased()
            {
                if (fired) return;
                fired = true;
                secondAccepted = runner.Play(second, DialoguePlayMode.Cutscene, secondEnded.Add);
            }
            FaultOnce("boom-released");
            gate.Released += OnReleased;
            try
            {
                LogAssert.Expect(LogType.Exception, Boom("boom-released"));
                Assert.That(runner.Play(Seq(M("a", "첫째")), DialoguePlayMode.Cutscene, failedEnded.Add), Is.False);
                Assert.That(fired, Is.True, "releasing the failed request's block raised Released");
                Assert.That(secondAccepted, Is.True);
                Assert.That(runner.IsPlaying, Is.True, "the playback started from Released survives the outer cleanup");
                Assert.That(runner.CurrentSequence, Is.SameAs(second));
                Assert.That(gate.OwnerCount, Is.EqualTo(1));
                Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True);
                Assert.That(view.IsShown, Is.True);
                Assert.That(view.BodyText.text, Is.EqualTo("둘째"));
                Assert.That(failedEnded, Is.Empty);
                yield return Step(10);
                Assert.That(runner.IsPlaying, Is.True);
                yield return Tap();
                CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, secondEnded);
                Assert.That(gate.IsBlocked, Is.False);
                Assert.That(failedEnded, Is.Empty);
            }
            finally { gate.Released -= OnReleased; }
        }

        // ------------------------------------------------------------------ 정리 중 UI·음성 예외(교차 검수 R-3)
        // 정리 경로의 음성 정리("voice")·UI 정리("view")에서 예외가 나도 토큰·참조·상태 기계 정리가 끝나야 한다(테스트 전용 internal 주입 지점).

        void CleanupFault(string stage, string tag, int times = 1)
        {
            int left = times;
            runner.CleanupFaultForTests = s =>
            {
                if (s != stage || left <= 0) return;
                left--;
                throw new System.InvalidOperationException(tag);
            };
        }

        [UnityTest]
        public IEnumerator CleanupFault_StartFaultThenViewHideThrows_PlayReturnsFalse_Idle_NoToken_ThenPlays()
        {
            var other = new object();
            gate.Block(other);
            var ended = new List<DialogueEndReason>();
            var line = M("a", "가나다라마바사");
            line.voiceClip = Clip(3f);
            FaultOnce("boom-start-r3a");
            CleanupFault("view", "boom-cleanup-view-r3a");
            LogAssert.Expect(LogType.Exception, Boom("boom-start-r3a"));
            LogAssert.Expect(LogType.Exception, Boom("boom-cleanup-view-r3a"));
            bool played = true;
            Assert.DoesNotThrow(() => played = runner.Play(Seq(line), DialoguePlayMode.Cutscene, ended.Add), "cleanup exceptions do not escape Play");
            Assert.That(played, Is.False);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Idle));
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(runner.CurrentSequence, Is.Null);
            Assert.That(runner.GateToken, Is.Null);
            Assert.That(gate.OwnerCount, Is.EqualTo(1), "the failed request's block is released even though UI cleanup threw: " + gate.DescribeOwners());
            Assert.That(gate.IsBlockedBy(other), Is.True, "other owners are kept");
            Assert.That(voice.clip, Is.Null, "voice cleanup still ran (independent of the UI failure)");
            Assert.That(ended, Is.Empty);
            yield return Step(5);
            Assert.That(runner.IsPlaying, Is.False);

            runner.LineStartFaultForTests = null;
            runner.CleanupFaultForTests = null;
            var again = new List<DialogueEndReason>();
            Assert.That(runner.Play(Seq(M("b", "나")), DialoguePlayMode.Cutscene, again.Add), Is.True, "plays normally afterwards");
            yield return Step(10);
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, again);
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            gate.Unblock(other);
        }

        [UnityTest]
        public IEnumerator CleanupFault_VoiceStopThrowsOnInterrupt_UiRefsAndTokenStillCleaned()
        {
            var ended = new List<DialogueEndReason>();
            var line = M("a", "가나다라마바사아자차카타파하");
            line.voiceClip = Clip(3f);
            Assert.That(runner.Play(Seq(line, M("b", "둘째")), DialoguePlayMode.Cutscene, ended.Add), Is.True);
            var token = runner.GateToken;
            yield return Step(2);
            Assert.That(view.IsShown, Is.True);
            CleanupFault("voice", "boom-cleanup-voice-r3b");
            LogAssert.Expect(LogType.Exception, Boom("boom-cleanup-voice-r3b"));
            bool interrupted = false;
            Assert.DoesNotThrow(() => interrupted = runner.Interrupt(), "a voice cleanup exception does not escape Interrupt");
            Assert.That(interrupted, Is.True);
            Assert.That(view.IsShown, Is.False, "UI cleanup still ran");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.Ended), "interrupted playback ends the state machine (existing Interrupt contract)");
            Assert.That(runner.CurrentSequence, Is.Null);
            Assert.That(runner.GateToken, Is.Null);
            Assert.That(gate.IsBlockedBy(token), Is.False, "the playback's block is released");
            Assert.That(gate.IsBlocked, Is.False);
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, ended, "end event and callback still delivered once");
            runner.CleanupFaultForTests = null;
            yield return Step(3);
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, ended);
        }

        [UnityTest]
        public IEnumerator CleanupFault_ShutdownVoiceAndViewThrow_ReleasesOwnBlockOnly()
        {
            var other = new object();
            gate.Block(other);
            var ended = new List<DialogueEndReason>();
            var line = M("a", "가나다라마바사");
            line.voiceClip = Clip(3f);
            Assert.That(runner.Play(Seq(line), DialoguePlayMode.Cutscene, ended.Add), Is.True);
            var token = runner.GateToken;
            yield return Step(2);
            // 음성·UI 정리가 모두 실패해도 서로의 정리를 막지 않고 토큰은 풀린다.
            runner.CleanupFaultForTests = s => throw new System.InvalidOperationException("boom-cleanup-" + s + "-r3c");
            LogAssert.Expect(LogType.Exception, Boom("boom-cleanup-voice-r3c"));
            LogAssert.Expect(LogType.Exception, Boom("boom-cleanup-view-r3c"));
            runner.enabled = false;
            Assert.That(gate.IsBlockedBy(token), Is.False, "the runner's block is released despite both cleanup exceptions: " + gate.DescribeOwners());
            Assert.That(gate.IsBlockedBy(other), Is.True, "other owners are kept");
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(runner.CurrentSequence, Is.Null);
            Assert.That(runner.GateToken, Is.Null);
            Assert.That(ended, Is.Empty, "Shutdown sends no end event (existing contract)");
            runner.CleanupFaultForTests = null;
            runner.enabled = true;
            yield return Step();
            var again = new List<DialogueEndReason>();
            Assert.That(runner.Play(Seq(M("b", "나")), DialoguePlayMode.Cutscene, again.Add), Is.True);
            yield return Step(10);
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, again);
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            gate.Unblock(other);
        }

        [UnityTest]
        public IEnumerator CleanupFault_ReplaceWhileViewHideThrows_OldTokenReleased_NewPlaybackStarts()
        {
            var firstEnded = new List<DialogueEndReason>();
            var secondEnded = new List<DialogueEndReason>();
            Assert.That(runner.Play(Seq(M("a", "가나다라마바사아자차카타파하")), DialoguePlayMode.Cutscene, firstEnded.Add), Is.True);
            var oldToken = runner.GateToken;
            yield return Step(2);
            events.Clear();
            CleanupFault("view", "boom-cleanup-view-r3d");
            LogAssert.Expect(LogType.Exception, Boom("boom-cleanup-view-r3d"));
            var second = Seq(M("b", "둘째"));
            bool played = false;
            Assert.DoesNotThrow(() => played = runner.Play(second, DialoguePlayMode.Cutscene, secondEnded.Add));
            Assert.That(played, Is.True, "the replacement starts: " + runner.LastError);
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Interrupted }, firstEnded, "the replaced playback ends once with Interrupted");
            Assert.That(gate.IsBlockedBy(oldToken), Is.False, "the old token is not leaked: " + gate.DescribeOwners());
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            Assert.That(gate.IsBlockedBy(runner.GateToken), Is.True, "the new playback holds its own block");
            Assert.That(runner.CurrentSequence, Is.SameAs(second));
            Assert.That(view.IsShown, Is.True);
            Assert.That(view.BodyText.text, Is.EqualTo("둘째"));
            int endIndex = events.IndexOf("seq-Interrupted"), startIndex = events.IndexOf("seq+");
            Assert.That(endIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(startIndex, Is.GreaterThan(endIndex), "existing order: old end event before the new start event: " + string.Join(",", events));
            runner.CleanupFaultForTests = null;
            yield return Step(10);
            yield return Tap();
            CollectionAssert.AreEqual(new[] { DialogueEndReason.Completed }, secondEnded);
            Assert.That(gate.IsBlocked, Is.False);
        }

        // ------------------------------------------------------------------ 음성·시간

        AudioClip Clip(float seconds)
        {
            var clip = AudioClip.Create("voice" + seconds, Mathf.RoundToInt(44100 * seconds), 1, 44100, false);
            extras.Add(clip);
            return clip;
        }

        [UnityTest]
        public IEnumerator Voice_PlaysOncePerLine_CompletingPressKeepsIt_AdvancingStopsIt()
        {
            var clip = Clip(3f);
            var a = M("a", "가나다라마바사아자차카타파하");
            a.voiceClip = clip;
            runner.Play(Seq(a, M("b", "둘째")), DialoguePlayMode.Cutscene);
            yield return Step();
            Assert.That(voice.clip, Is.SameAs(clip), "voice set at line start");
            Assert.That(voice.loop, Is.False);
            yield return Tap();
            Assert.That(runner.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
            Assert.That(voice.clip, Is.SameAs(clip), "completing press does not stop the voice");
            yield return Tap();
            Assert.That(runner.LineIndex, Is.EqualTo(1));
            Assert.That(voice.clip, Is.Null, "moving to the next manual line stops the voice (temporary rule Q-064)");
            runner.Interrupt();
            yield return Step();
        }

        [UnityTest]
        public IEnumerator VoicedAutoLine_EndsOneSecondAfterVoice()
        {
            var a = A("a", "짧다");
            a.voiceClip = Clip(2f);
            runner.Play(Seq(a), DialoguePlayMode.Cutscene);
            // 실제 AudioSource는 실시간으로 재생되므로(captureDeltaTime과 무관), 프레임이 실시간보다 빠르면 실제 음성이 끝날 때까지 더 기다린다(의도한 동작).
            // 그래서 대기 상한은 논리 시간이 아니라 실제 시간으로 둔다. 논리 시간은 단언을 위해 계속 누적한다.
            float t = 0f, start = Time.realtimeSinceStartup, voiceEndReal = -1f;
            int frames = 0;
            while (runner.IsPlaying && Time.realtimeSinceStartup - start < 8f)
            {
                t += 1f / 60f;
                frames++;
                yield return null;
                if (voiceEndReal < 0f && !voice.isPlaying) voiceEndReal = Time.realtimeSinceStartup - start;
            }
            float real = Time.realtimeSinceStartup - start;
            string state = $"logical {t:F2}s, real {real:F3}s, {frames} frames, state {runner.State}, voice playing {voice.isPlaying} at {voice.time:F2}/{a.voiceClip.length:F2}s, " +
                           $"voice stopped at {(voiceEndReal < 0f ? "-" : voiceEndReal.ToString("F3"))}s real";
            TestContext.WriteLine($"voiced auto line: {state}");
            if (runner.IsPlaying) Assert.Fail($"voiced auto line did not end within 8 s real time: {state}");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(t, Is.GreaterThanOrEqualTo(3f - 0.05f), "max(text, voice 2 s) + 1 s tail");
        }

        [UnityTest]
        public IEnumerator TimeScaleZero_PausesDialogue()
        {
            runner.Play(Seq(A("a", "가나다라마바사아자차카타파하")), DialoguePlayMode.Cutscene);
            yield return Step(5);
            int visible = runner.VisibleCharacters;
            Time.timeScale = 0f;
            yield return Step(60);
            Assert.That(runner.VisibleCharacters, Is.EqualTo(visible), "dialogue uses scaled time");
            Time.timeScale = 1f;
            yield return Step(10);
            Assert.That(runner.VisibleCharacters, Is.GreaterThan(visible));
            runner.Interrupt();
        }

        // ------------------------------------------------------------------ 표시

        [UnityTest]
        public IEnumerator View_ShowsSpeakerBodyTypewriterAndHint_AndClearsBetweenLines()
        {
            var first = new DialogueLine("q", "???", "“ㄴ..ㅜ…ㄴ…., 눈ㅇ…ㅡ…ㄹ……, 눈을 떠”", DialogueAdvanceMode.Manual) { showAdvanceHint = true };
            runner.Play(Seq(first, A("b", "하아아암. 세상은 참 지루한 곳이야….")), DialoguePlayMode.Cutscene);
            yield return Step(3);
            Assert.That(view.IsShown, Is.True);
            Assert.That(view.SpeakerText.text, Is.EqualTo("???"), "??? shown as written");
            Assert.That(view.BodyText.text, Is.EqualTo(first.displayText), "full text set once; typewriter uses maxVisibleCharacters");
            Assert.That(view.VisibleCharacters, Is.EqualTo(runner.VisibleCharacters));
            Assert.That(view.VisibleCharacters, Is.GreaterThan(0).And.LessThan(DialogueText.CountCharacters(first.displayText)));
            Assert.That(view.AdvanceHintVisible, Is.True);
            Assert.That(view.AdvanceMarkerVisible, Is.False, "(SPACE) only after completion");
            view.BodyText.ForceMeshUpdate();
            Assert.That(view.BodyText.textInfo.characterCount, Is.EqualTo(DialogueText.CountCharacters(first.displayText)), "TMP count == typewriter count");
            yield return Tap();
            Assert.That(view.AdvanceMarkerVisible, Is.True);
            yield return Tap();
            Assert.That(view.AdvanceHintVisible, Is.False, "hint follows the line flag");
            Assert.That(view.AdvanceMarkerVisible, Is.False);
            float t = 0f;
            while (runner.State == DialoguePlaybackState.Typing && t < 3f) { t += 1f / 60f; yield return null; }
            Assert.That(view.AdvanceMarkerVisible, Is.False, "auto lines never show (SPACE)");
            view.ExternallyHidden = true;
            Assert.That(runner.IsPlaying, Is.True, "external hide does not change progress");
            view.ExternallyHidden = false;
            runner.Interrupt();
            Assert.That(view.BodyText.text, Is.Empty);
        }
    }
}
#endif
