#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Chapter0Opening을 실제 씬 로드로 만들기 어려운 조건(시작 때 이미 진행 중인 낙하 복구 Q-067, Play 거부, 암전 실패)에서
    /// 통제된 구성(실제 Player·카메라 리그·GameHud 프리팹, FallRecovery+FallRecoveryFade, DialogueRunner)으로 검증한다.
    /// 디렉터 대신 테스트가 Prepare·Begin을 직접 부른다. 대사는 짧은 자동 줄 하나라 입력 없이 끝난다.
    /// 대기는 완료 상태를 기다리고 실제 시간 상한에서 Assert.Fail로 상태를 남긴다(PR #15 원칙).
    /// </summary>
    public sealed class Chapter0OpeningControlledTests : LockOnFixture
    {
        GameplayInputGate gate;
        FallRecovery recovery;
        FallRecoveryFade adapter;
        ScreenFader fader;
        DialogueRunner runner;
        Chapter0Opening opening;
        DialogueSequence sequence;
        readonly List<Chapter0OpeningResult> results = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SetUpWorld();
            gate = player.AddComponent<GameplayInputGate>();
            reader.Gate = gate;
            var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
            extras.Add(hudGo);
            var hud = hudGo.GetComponent<GameHud>();
            fader = hud.ScreenFader;
            var settings = ScriptableObject.CreateInstance<FallRecoverySettings>();
            var tuning = FadeTuning.CreateDefault();
            extras.Add(settings);
            extras.Add(tuning);
            var spawn = new GameObject("Spawn").transform;
            spawn.position = new Vector3(0f, 0f, -5f);
            extras.Add(spawn.gameObject);

            var recoveryGo = new GameObject("FallRecovery");
            recoveryGo.SetActive(false);
            recovery = recoveryGo.AddComponent<FallRecovery>();
            recovery.Configure(pc, cam, spawn, settings);
            adapter = recoveryGo.AddComponent<FallRecoveryFade>();
            adapter.Fader = fader;
            adapter.Recovery = recovery;
            recoveryGo.SetActive(true);
            extras.Add(recoveryGo);

            var runnerGo = new GameObject("DialogueRunner");
            runnerGo.SetActive(false);
            var voice = runnerGo.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            runner = runnerGo.AddComponent<DialogueRunner>();
            runner.InputGate = gate;
            runner.View = hud.DialogueView;
            runner.VoiceSource = voice;
            runner.FocusOverride = true;
            runnerGo.SetActive(true);
            extras.Add(runnerGo);

            sequence = ScriptableObject.CreateInstance<DialogueSequence>();
            sequence.sequenceId = "TEST-OPENING";
            sequence.lines = new List<DialogueLine> { new("t1", "앨리스", "가나", DialogueAdvanceMode.Auto) };
            extras.Add(sequence);

            var openingGo = new GameObject("Opening");
            openingGo.SetActive(false);
            opening = openingGo.AddComponent<Chapter0Opening>();
            opening.Configure(runner, sequence, fader, tuning, gate, recovery, cam, pc, lockOn);
            openingGo.SetActive(true);
            extras.Add(openingGo);

            results.Clear();
            pc.ManualSimulation = false;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            TearDownWorld();
            yield return null;
        }

        static string H(FadeHandle h) => h == null ? "none" : $"#{h.Id}->{h.TargetAlpha} {h.Status}";

        string Diag() =>
            $"opening={opening.State}/{opening.Result} issue='{opening.LastIssue}' blackout={H(opening.Blackout)} fadeIn={H(opening.FadeInHandle)}, " +
            $"dialogue={runner.State} line {runner.LineIndex}, alpha={fader.Alpha:F3} current={H(fader.Current)}, gate=[{gate.DescribeOwners()}], " +
            $"recovering={recovery.IsRecovering} count={recovery.RecoveryCount} suspensions={recovery.SuspensionCount}, results=[{string.Join(",", results)}], " +
            $"real={Time.realtimeSinceStartup:F2}s logical={Time.time:F2}s";

        IEnumerator WaitUntil(System.Func<bool> done, float realCap, string what, System.Action eachFrame = null)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {Diag()}");
                eachFrame?.Invoke();
                yield return null;
            }
        }

        void AssertOwnershipReleased()
        {
            Assert.That(gate.IsBlockedBy(opening), Is.False, "opening input block released: " + Diag());
            Assert.That(recovery.IsSuspendedBy(opening), Is.False, "opening recovery suspend released: " + Diag());
            Assert.That(opening.HoldsInputBlock || opening.HoldsRecoverySuspend, Is.False);
        }

        // ------------------------------------------------------------------ Q-067: 시작 때 이미 진행 중인 복구

        [UnityTest]
        public IEnumerator InitialRecoveryInProgress_OpeningWaits_KeepsRecoveryScreen_ThenBlacksOutAndPlays()
        {
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return null;
            var recoveryFade = fader.Current;
            Assert.That(recoveryFade, Is.Not.Null, "the recovery owns a fade");

            Assert.That(opening.Prepare(), Is.True);
            Assert.That(gate.IsBlockedBy(opening), Is.True, "opening takes its input block at once");
            Assert.That(recovery.IsSuspendedBy(opening), Is.True, "opening takes its suspend at once");
            Assert.That(opening.Blackout, Is.Null, "no blackout while the recovery owns the screen");
            Assert.That(fader.Current, Is.SameAs(recoveryFade), "the recovery's fade is not overwritten");

            Assert.That(opening.Begin(results.Add), Is.True);
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.WaitingInitialRecovery));
            yield return WaitUntil(() => !recovery.IsRecovering, 5f, "initial recovery end", () =>
            {
                Assert.That(runner.IsPlaying, Is.False, "no dialogue before the recovery ends: " + Diag());
                Assert.That(opening.Blackout, Is.Null, "no blackout before the recovery ends: " + Diag());
                Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.WaitingInitialRecovery), Diag());
            });
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Dialogue, 2f, "dialogue after recovery");
            Assert.That(opening.Blackout, Is.Not.Null);
            Assert.That(fader.Current, Is.SameAs(opening.Blackout), "the opening blacks out only after the recovery");
            Assert.That(fader.Alpha, Is.EqualTo(1f));
            Assert.That(opening.OwnsCurrentDialogue, Is.True);
            Assert.That(runner.CurrentSequence, Is.SameAs(sequence));

            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 10f, "opening completion");
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), Diag());
            CollectionAssert.AreEqual(new[] { Chapter0OpeningResult.Completed }, results);
            Assert.That(fader.Alpha, Is.Zero);
            AssertOwnershipReleased();
            Assert.That(gate.IsBlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator InitialRecovery_FromDisabledFallRecoveryComponent_IsStillWaitedFor()
        {
            // 꺼진 FallRecovery도 외부 RequestRecovery로 복구할 수 있다. isActiveAndEnabled가 아니라 IsRecovering으로 판단해야 한다.
            recovery.enabled = false;
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return null;
            Assert.That(recovery.isActiveAndEnabled, Is.False);
            Assert.That(recovery.IsRecovering, Is.True, "a disabled component still recovers on an external request");
            Assert.That(opening.Prepare(), Is.True);
            Assert.That(opening.Begin(results.Add), Is.True);
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.WaitingInitialRecovery));
            yield return WaitUntil(() => !recovery.IsRecovering, 5f, "recovery end", () =>
                Assert.That(runner.IsPlaying, Is.False, "still waiting for the disabled component's recovery: " + Diag()));
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 10f, "opening completion");
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Completed), Diag());
            recovery.enabled = true;
        }

        [UnityTest]
        public IEnumerator DisabledWhileWaitingInitialRecovery_ReleasesOnlyOwnOwnership_AndDoesNotResume()
        {
            var other = new object();
            gate.Block(other);
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return null;
            var recoveryFade = fader.Current;
            opening.Prepare();
            opening.Begin(results.Add);
            yield return null;
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.WaitingInitialRecovery));

            opening.enabled = false;
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted));
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Aborted));
            AssertOwnershipReleased();
            Assert.That(gate.IsBlockedBy(recovery), Is.True, "the recovery's block is kept");
            Assert.That(gate.IsBlockedBy(other), Is.True, "another owner's block is kept");
            Assert.That(fader.Current, Is.SameAs(recoveryFade), "the recovery's fade is not touched");
            opening.enabled = false; // 중복 정리
            opening.enabled = true;

            yield return WaitUntil(() => !recovery.IsRecovering, 5f, "recovery end");
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1), "the recovery completed normally");
            yield return WaitUntil(() => fader.Alpha <= 0f, 2f, "recovery fade-in");
            for (int i = 0; i < 30; i++) yield return null;
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted), "re-enabling does not resume");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(results, Is.Empty, "no completion callback after an abort");
            Assert.That(opening.Begin(results.Add), Is.False);
            Assert.That(opening.Prepare(), Is.False);
            Assert.That(gate.IsBlockedBy(other), Is.True);
            gate.Unblock(other);
        }

        // ------------------------------------------------------------------ 비정상 종료

        [UnityTest]
        public IEnumerator PlayRejected_EndsAbnormal_FadesBackIn_ReleasesOwnership()
        {
            runner.enabled = false;
            Assert.That(opening.Prepare(), Is.True);
            Assert.That(fader.Alpha, Is.EqualTo(1f));
            Assert.That(opening.Begin(results.Add), Is.True);
            yield return WaitUntil(() => opening.State == Chapter0OpeningState.Completed, 5f, "abnormal end");
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Abnormal), Diag());
            Assert.That(opening.LastIssue, Does.Contain("rejected"));
            CollectionAssert.AreEqual(new[] { Chapter0OpeningResult.Abnormal }, results);
            Assert.That(fader.Alpha, Is.Zero, "no permanent black screen");
            AssertOwnershipReleased();
            runner.enabled = true;
        }

        [UnityTest]
        public IEnumerator BlackoutFails_FaderInactive_EndsAbnormal_WithoutDialogue_NoPermanentBlock()
        {
            fader.enabled = false;
            Assert.That(opening.Prepare(), Is.True);
            Assert.That(opening.Blackout, Is.Null, "an inactive fader refuses the blackout");
            Assert.That(opening.Begin(results.Add), Is.True);
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Completed), "ends at once");
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Abnormal));
            Assert.That(opening.LastIssue, Does.Contain("blackout"));
            CollectionAssert.AreEqual(new[] { Chapter0OpeningResult.Abnormal }, results);
            Assert.That(runner.IsPlaying, Is.False, "no dialogue without the blackout");
            AssertOwnershipReleased();
            fader.enabled = true;
            yield return null;
            Assert.That(fader.Alpha, Is.Zero, "the screen stays clear after re-enabling the fader");
        }

        [UnityTest]
        public IEnumerator Prepare_ReleasesExistingLock()
        {
            var target = MakeTarget("Target", new Vector3(0f, 0f, 6f));
            yield return null;
            reader.enabled = false;
            Assert.That(lockOn.TryAcquire(), Is.True, "precondition: a lock exists");
            Assert.That(opening.Prepare(), Is.True);
            Assert.That(lockOn.IsLocked, Is.False, "Prepare releases the existing lock (Blocked)");
            opening.enabled = false;
            Assert.That(target != null, Is.True);
        }
    }
}
#endif
