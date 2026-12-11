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
            GameSessionState.ResetForTests();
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

        // ------------------------------------------------------------------ Prepare 재진입(교차 검수 R-1)
        // Prepare 안의 동기 이벤트(게이트 BlockStarted, 락온 LockReleased) 처리기가 오프닝을 꺼도 자기 소유권이 남지 않고,
        // 중단된 오프닝이 암전·대사·게임플레이 시작을 진행하지 않아야 한다.

        int gameplayStarts;

        /// <summary>실제 디렉터(Awake에서 Prepare, Start에서 Begin)를 붙인다. 활성화 순간 Awake가 동기로 실행된다.</summary>
        Chapter0Director MakeDirector()
        {
            var go = new GameObject("GameFlow");
            go.SetActive(false);
            var director = go.AddComponent<Chapter0Director>();
            director.SetInputGate(gate);
            typeof(Chapter0Director).GetField("opening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(director, opening);
            director.GameplayStarted += () => gameplayStarts++;
            extras.Add(go);
            go.SetActive(true);
            return director;
        }

        void AssertAbortedDuringPrepare(string why)
        {
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted), why + ": " + Diag());
            Assert.That(opening.Result, Is.EqualTo(Chapter0OpeningResult.Aborted));
            Assert.That(gate.IsBlockedBy(opening), Is.False, why + ": the opening's input block is not left behind: " + Diag());
            Assert.That(recovery.IsSuspendedBy(opening), Is.False, why + ": the opening's suspend is not left behind: " + Diag());
            Assert.That(opening.HoldsInputBlock || opening.HoldsRecoverySuspend, Is.False, "ownership flags match the real state");
            Assert.That(fader.Alpha, Is.Zero, why + ": the aborted opening leaves no black screen: " + Diag());
            Assert.That(opening.Blackout == null || fader.Current != opening.Blackout, Is.True, "no blackout owned by the aborted opening");
            Assert.That(runner.IsPlaying, Is.False, "no dialogue");
        }

        IEnumerator AssertNoGameplayStart(Chapter0Director director)
        {
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(gameplayStarts, Is.Zero, "no GameplayStarted after an aborted opening");
            Assert.That(director.HasGameplayStarted, Is.False);
            Assert.That(director.IsGameplayStartPending, Is.False);
            Assert.That(GameSessionState.OpeningSeen, Is.False, "no opening-seen record");
            Assert.That(results, Is.Empty);
            Assert.That(opening.State, Is.EqualTo(Chapter0OpeningState.Aborted), "still aborted (not resumed)");
            Assert.That(fader.Alpha, Is.Zero);
            Assert.That(runner.IsPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator R1_BlockStartedHandlerDisablesOpening_DuringPrepare_NoLeak_NoBlackout_NoGameplayStart()
        {
            GameSessionState.StartNewGame();
            gameplayStarts = 0;
            void OnBlockStarted() => opening.enabled = false;
            gate.BlockStarted += OnBlockStarted;
            Chapter0Director director;
            try { director = MakeDirector(); }
            finally { gate.BlockStarted -= OnBlockStarted; }
            AssertAbortedDuringPrepare("BlockStarted re-entry");
            Assert.That(gate.IsBlocked, Is.False, "nothing else blocks input: " + gate.DescribeOwners());
            Assert.That(recovery.IsSuspended, Is.False);
            yield return AssertNoGameplayStart(director);
        }

        [UnityTest]
        public IEnumerator R1_LockReleasedHandlerDisablesOpening_DuringPrepare_NoBlackoutRequested()
        {
            MakeTarget("Target", new Vector3(0f, 0f, 6f));
            yield return null;
            Assert.That(lockOn.TryAcquire(), Is.True, "precondition: a real lock exists");
            int released = 0;
            void OnLockReleased(AlicesLastHope.LockOn.LockOnTarget t, AlicesLastHope.LockOn.LockOnReleaseReason r) { released++; opening.enabled = false; }
            lockOn.LockReleased += OnLockReleased;
            bool prepared;
            try { prepared = opening.Prepare(); }
            finally { lockOn.LockReleased -= OnLockReleased; }
            Assert.That(released, Is.EqualTo(1), "the lock was released inside Prepare");
            Assert.That(prepared, Is.False, "an opening aborted inside Prepare is not reported as prepared");
            AssertAbortedDuringPrepare("LockReleased re-entry");
            Assert.That(fader.Current, Is.Null, "the aborted opening never requested a blackout");
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(opening.Begin(results.Add), Is.False, "an aborted opening cannot begin");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(fader.Alpha, Is.Zero);
            Assert.That(results, Is.Empty);
        }

        [UnityTest]
        public IEnumerator R1_AbortDuringPrepare_KeepsOtherOwnersBlockAndSuspend()
        {
            GameSessionState.StartNewGame();
            gameplayStarts = 0;
            var otherBlock = new object();
            var otherSuspend = new object();
            gate.Block(otherBlock);       // 이미 막혀 있어 오프닝의 Block은 BlockStarted를 보내지 않는다
            recovery.Suspend(otherSuspend);
            MakeTarget("Target", new Vector3(0f, 0f, 6f));
            yield return null;
            Assert.That(lockOn.TryAcquire(), Is.True, "precondition: a real lock exists");
            void OnLockReleased(AlicesLastHope.LockOn.LockOnTarget t, AlicesLastHope.LockOn.LockOnReleaseReason r) => opening.enabled = false;
            lockOn.LockReleased += OnLockReleased;
            Chapter0Director director;
            try { director = MakeDirector(); }
            finally { lockOn.LockReleased -= OnLockReleased; }
            AssertAbortedDuringPrepare("abort with other owners");
            Assert.That(gate.IsBlockedBy(otherBlock), Is.True, "another owner's block is kept");
            Assert.That(gate.OwnerCount, Is.EqualTo(1), gate.DescribeOwners());
            Assert.That(recovery.IsSuspendedBy(otherSuspend), Is.True, "another owner's suspend is kept");
            Assert.That(recovery.SuspensionCount, Is.EqualTo(1));
            yield return AssertNoGameplayStart(director);
            Assert.That(gate.IsBlockedBy(otherBlock), Is.True);
            Assert.That(recovery.IsSuspendedBy(otherSuspend), Is.True);
            gate.Unblock(otherBlock);
            recovery.Resume(otherSuspend);
        }
    }
}
#endif
