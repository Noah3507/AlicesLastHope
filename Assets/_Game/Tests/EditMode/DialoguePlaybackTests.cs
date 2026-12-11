using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>순수 C# 대사 상태 기계(DialoguePlayback)의 결정적 테스트(DD-035, TD-04).</summary>
    public sealed class DialoguePlaybackTests
    {
        DialogueTuning tuning;
        DialoguePlayback pb;
        List<string> log;

        [SetUp]
        public void SetUp()
        {
            tuning = DialogueTuning.CreateDefault(); // 30 cps, auto 1.0 + 0.05/char clamp [1.5, 4], voice tail 1
            pb = new DialoguePlayback();
            log = new List<string>();
            pb.SequenceStarted += () => log.Add("seq+");
            pb.LineStarted += i => log.Add("start" + i);
            pb.LineCompleted += i => log.Add("done" + i);
            pb.LineEnded += i => log.Add("end" + i);
            pb.SequenceEnded += r => log.Add("seq-" + r);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(tuning);

        static DialogueLine M(string id, string text) => new(id, "앨리스", text, DialogueAdvanceMode.Manual);
        static DialogueLine A(string id, string text) => new(id, "앨리스", text, DialogueAdvanceMode.Auto);

        void Start(DialoguePlayMode mode, params DialogueLine[] lines) => Start(mode, null, lines);

        void Start(DialoguePlayMode mode, System.Func<DialogueLine, float> voice, params DialogueLine[] lines)
        {
            Assert.That(pb.Start(lines, mode, tuning, voice, out string error), Is.True, error);
        }

        void Run(float seconds, float dt = 1f / 60f)
        {
            for (float t = 0f; t < seconds - 1e-6f; t += dt) pb.Tick(dt, false);
        }

        [Test]
        public void Typewriter_IsFrameRateIndependent_AndCountsSpacesAndPunctuation()
        {
            const string text = "하아아암. 세상은 참 지루한 곳이야…."; // 21 code points
            Assert.That(DialogueText.CountCharacters(text), Is.EqualTo(21));
            foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 144f })
            {
                pb.Cancel();
                Start(DialoguePlayMode.Cutscene, M("a", text));
                float elapsed = 0f;
                while (elapsed + dt <= 0.5f + 1e-5f) { pb.Tick(dt, false); elapsed += dt; }
                Assert.That(pb.VisibleCharacters, Is.EqualTo(Mathf.FloorToInt(elapsed * 30f + 1e-4f)).Within(1), "dt " + dt);
                Assert.That(pb.VisibleCharacters, Is.InRange(13, 15), "about 15 chars after 0.5 s at 30 cps, dt " + dt);
            }
        }

        [Test]
        public void CharacterCount_UsesCodePoints_LikeTextMeshPro()
        {
            Assert.That(DialogueText.CountCharacters("ㄴ..ㅜ…ㄴ…."), Is.EqualTo(8), "compatibility jamo and ellipsis are one char each");
            Assert.That(DialogueText.CountCharacters("꺠우러"), Is.EqualTo(3));
            Assert.That(DialogueText.CountCharacters("a\U0001F600b"), Is.EqualTo(3), "surrogate pair counts once");
            Assert.That(DialogueText.CountCharacters(""), Is.Zero);
            Assert.That(DialogueText.CountCharacters(null), Is.Zero);
        }

        [Test]
        public void Manual_FirstPressCompletes_SecondPressAdvances_NeverBoth()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다라마바사아자차"), M("b", "둘째 줄"));
            pb.Tick(0.1f, false);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Typing));
            pb.Tick(0.016f, true);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance), "press while typing completes only");
            Assert.That(pb.LineIndex, Is.Zero);
            Assert.That(pb.VisibleCharacters, Is.EqualTo(10));
            Run(5f);
            Assert.That(pb.LineIndex, Is.Zero, "a complete manual line waits for input forever");
            pb.Tick(0.016f, true);
            Assert.That(pb.LineIndex, Is.EqualTo(1));
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Typing));
            Assert.That(pb.VisibleCharacters, Is.Zero, "the press that switched lines gives the new line no time");
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1" }, log);
        }

        [Test]
        public void Manual_LastLineEndsNormally_WithCompletedOnce()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "끝"));
            Run(0.2f);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAdvance));
            pb.Tick(0.016f, true);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Ended));
            Assert.That(pb.EndReason, Is.EqualTo(DialogueEndReason.Completed));
            pb.Tick(0.016f, true);
            pb.Tick(0.016f, true);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "seq-Completed" }, log);
        }

        [Test]
        public void Auto_IgnoresAdvance_AndUsesClampedWait()
        {
            // 10 chars: type 0.333 s, wait clamp(1 + 0.5, 1.5, 4) = 1.5 s → ends at 1.833 s
            Start(DialoguePlayMode.Cutscene, A("a", "가나다라마바사아자차"), M("b", "다음"));
            Assert.That(pb.AutoEndTime, Is.EqualTo(10f / 30f + 1.5f).Within(1e-4f));
            for (int i = 0; i < 100; i++) pb.Tick(1f / 60f, true);
            Assert.That(pb.LineIndex, Is.Zero, "advance input never skips or completes an auto line");
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAuto));
            Run(0.25f);
            Assert.That(pb.LineIndex, Is.EqualTo(1));
        }

        [Test]
        public void Auto_WaitIsClampedToMax()
        {
            var longText = new string('가', 100); // 1 + 5 = 6 → 4
            Start(DialoguePlayMode.Cutscene, A("a", longText));
            Assert.That(pb.AutoEndTime, Is.EqualTo(100f / 30f + 4f).Within(1e-4f));
        }

        [Test]
        public void Voiced_Auto_EndsOneSecondAfterVoice_WhenVoiceIsLonger()
        {
            var line = A("a", "짧다"); // type 0.067 s
            Start(DialoguePlayMode.Cutscene, l => 3f, line);
            Assert.That(pb.AutoEndTime, Is.EqualTo(4f).Within(1e-4f), "max(type, voice) + 1 s tail (design rule)");
            Run(3.95f, 0.05f);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAuto));
            Run(0.1f, 0.05f);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Ended));
        }

        [Test]
        public void Voiced_Auto_EndsOneSecondAfterText_WhenTextIsLonger()
        {
            var line = A("a", new string('가', 60)); // type 2 s
            Start(DialoguePlayMode.Cutscene, l => 0.5f, line);
            Assert.That(pb.AutoEndTime, Is.EqualTo(3f).Within(1e-4f));
        }

        [Test]
        public void Voiced_Auto_WaitsWhileRuntimeVoiceIsStillPlaying()
        {
            Start(DialoguePlayMode.Cutscene, l => 1f, A("a", "가"));
            for (int i = 0; i < 300; i++) pb.Tick(1f / 60f, false, holdForVoice: true);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAuto), "a voice that is still playing (paused, late start) holds the line");
            pb.Tick(1f / 60f, false, holdForVoice: false);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Ended));
        }

        [Test]
        public void LargeDelta_NeverSkipsLines_AndDiscardsLeftover()
        {
            Start(DialoguePlayMode.Cutscene, A("a", "가"), A("b", "나"), A("c", "다"));
            pb.Tick(100f, false);
            Assert.That(pb.LineIndex, Is.Zero);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.WaitingAuto), "the completing tick never also ends the line");
            pb.Tick(100f, false);
            Assert.That(pb.LineIndex, Is.EqualTo(1), "one line transition per tick");
            Assert.That(pb.VisibleCharacters, Is.Zero, "leftover time is not carried into the next line");
            pb.Tick(100f, false);
            pb.Tick(100f, false);
            Assert.That(pb.LineIndex, Is.EqualTo(2));
        }

        [Test]
        public void ZeroAndNegativeDelta_DoNotAdvanceTime()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다"));
            pb.Tick(0f, false);
            pb.Tick(-1f, false);
            pb.Tick(float.NaN, false);
            Assert.That(pb.VisibleCharacters, Is.Zero);
            Assert.That(pb.LineElapsed, Is.Zero);
        }

        [Test]
        public void Interrupt_EndsOnce_WithoutLineEnded()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다"));
            pb.Tick(0.05f, false);
            Assert.That(pb.Interrupt(), Is.True);
            Assert.That(pb.Interrupt(), Is.False);
            pb.Tick(1f, true);
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "seq-Interrupted" }, log);
            Assert.That(pb.EndReason, Is.EqualTo(DialogueEndReason.Interrupted));
        }

        [Test]
        public void Interrupt_WhileIdle_DoesNothing()
        {
            Assert.That(pb.Interrupt(), Is.False);
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void Cancel_RaisesNoEvents_AndIsIdempotent()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다"));
            log.Clear();
            Assert.That(pb.Cancel(), Is.True);
            Assert.That(pb.Cancel(), Is.False);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Idle));
            pb.Tick(1f, true);
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void InvalidStart_ChangesNothing_AndKeepsCurrentPlayback()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다"));
            log.Clear();
            Assert.That(pb.Start(new[] { M("x", "") }, DialoguePlayMode.Cutscene, tuning, null, out string error), Is.False);
            Assert.That(error, Does.Contain("empty display text"));
            Assert.That(pb.IsPlaying, Is.True);
            Assert.That(log, Is.Empty, "a rejected request raises no events and does not end the current one");
        }

        [Test]
        public void Restart_InterruptsOldThenStartsNew()
        {
            Start(DialoguePlayMode.Cutscene, M("a", "가나다"));
            log.Clear();
            Start(DialoguePlayMode.Cutscene, M("b", "라마"));
            CollectionAssert.AreEqual(new[] { "seq-Interrupted", "seq+", "start0" }, log);
            Assert.That(pb.CurrentLine.id, Is.EqualTo("b"));
        }

        [Test]
        public void Reentrant_StartFromSequenceEnded_IsNotOverriddenByStaleWork()
        {
            var next = new[] { M("n", "새 대사") };
            bool once = false;
            pb.SequenceEnded += r =>
            {
                if (once) return;
                once = true;
                Assert.That(pb.Start(next, DialoguePlayMode.Cutscene, tuning, null, out _), Is.True);
            };
            Start(DialoguePlayMode.Cutscene, M("a", "가"));
            Run(0.1f);
            pb.Tick(0.016f, true);
            Assert.That(pb.IsPlaying, Is.True);
            Assert.That(pb.CurrentLine.id, Is.EqualTo("n"));
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Typing));
        }

        [Test]
        public void Reentrant_InterruptFromLineStarted_StopsBeforeAnythingElse()
        {
            pb.LineStarted += i => { if (i == 1) pb.Interrupt(); };
            Start(DialoguePlayMode.Cutscene, M("a", "가"), M("b", "나"));
            Run(0.1f);
            pb.Tick(0.016f, true);
            Assert.That(pb.State, Is.EqualTo(DialoguePlaybackState.Ended));
            CollectionAssert.AreEqual(new[] { "seq+", "start0", "done0", "end0", "start1", "seq-Interrupted" }, log);
        }

        [Test]
        public void Reentrant_StartFromInterruptedHandler_SupersedesOuterStart()
        {
            var inner = new[] { M("inner", "안쪽") };
            pb.SequenceEnded += r =>
            {
                if (r == DialogueEndReason.Interrupted && pb.State == DialoguePlaybackState.Ended)
                    pb.Start(inner, DialoguePlayMode.Cutscene, tuning, null, out _);
            };
            Start(DialoguePlayMode.Cutscene, M("a", "가"));
            bool outer = pb.Start(new[] { M("outer", "바깥") }, DialoguePlayMode.Cutscene, tuning, null, out string error);
            Assert.That(outer, Is.False, error);
            Assert.That(pb.CurrentLine.id, Is.EqualTo("inner"), "the call made last wins");
        }

        [Test]
        public void Validation_RejectsBadSequences()
        {
            string e;
            Assert.That(DialogueSequence.Validate(null, DialoguePlayMode.Cutscene, out e), Is.False);
            Assert.That(DialogueSequence.Validate(new DialogueLine[0], DialoguePlayMode.Cutscene, out e), Is.False);
            Assert.That(DialogueSequence.Validate(new DialogueLine[] { null }, DialoguePlayMode.Cutscene, out e), Is.False);
            Assert.That(DialogueSequence.Validate(new[] { M("a", "가"), M("a", "나") }, DialoguePlayMode.Cutscene, out e), Is.False);
            Assert.That(e, Does.Contain("duplicate"));
            Assert.That(DialogueSequence.Validate(new[] { new DialogueLine("a", "x", "가", (DialogueAdvanceMode)7) }, DialoguePlayMode.Cutscene, out e), Is.False);
            Assert.That(DialogueSequence.Validate(new[] { M("a", "가") }, (DialoguePlayMode)5, out e), Is.False);
            Assert.That(DialogueSequence.Validate(new[] { M("a", "가") }, DialoguePlayMode.Gameplay, out e), Is.False, "gameplay dialogue rejects manual lines (Q-065)");
            Assert.That(DialogueSequence.Validate(new[] { A("a", "가") }, DialoguePlayMode.Gameplay, out e), Is.True, e);
            Assert.That(DialogueSequence.Validate(new[] { M("a", "가"), A("b", "나") }, DialoguePlayMode.Cutscene, out e), Is.True, e);
        }

        [Test]
        public void Tuning_DefaultsAndValidation()
        {
            Assert.That(tuning.charactersPerSecond, Is.EqualTo(30f));
            Assert.That(tuning.autoBaseSeconds, Is.EqualTo(1f));
            Assert.That(tuning.autoPerCharacterSeconds, Is.EqualTo(0.05f));
            Assert.That(tuning.autoMinSeconds, Is.EqualTo(1.5f));
            Assert.That(tuning.autoMaxSeconds, Is.EqualTo(4f));
            Assert.That(tuning.voiceTailSeconds, Is.EqualTo(1f));
            Assert.That(tuning.Validate(out string e), Is.True, e);
            tuning.charactersPerSecond = 0f;
            Assert.That(tuning.Validate(out e), Is.False);
            Assert.That(pb.Start(new[] { M("a", "가") }, DialoguePlayMode.Cutscene, tuning, null, out e), Is.False, "invalid tuning is rejected before playback");
            tuning.charactersPerSecond = 30f;
            tuning.autoMinSeconds = 5f;
            Assert.That(tuning.Validate(out e), Is.False);
            tuning.autoMinSeconds = 1.5f;
            tuning.voiceTailSeconds = -1f;
            Assert.That(tuning.Validate(out e), Is.False);
        }
    }
}
