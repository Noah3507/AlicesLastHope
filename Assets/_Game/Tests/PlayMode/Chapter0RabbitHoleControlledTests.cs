#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 6단계 토끼굴 진입 연출(Chapter0RabbitHoleEntry)과 숲 진입 대사(Chapter0ForestEntryTrigger)를 통제된 구성으로 검증한다
    /// (실제 Player·카메라 리그·GameHud 프리팹, FallRecovery+FallRecoveryFade, DialogueRunner, 테스트 디렉터, 실제 토끼굴 대사 에셋).
    /// 대사는 빠른 DialogueTuning, 암전·유지 시간은 짧게 바꾼다. 디렉터의 재시작 경로는 Build Settings에 없는 경로라 실제 로드는 일어나지 않는다
    /// (실제 로드·RabbitHoleEntered 기록은 Chapter0RabbitHoleSceneTests). 대기는 완료 상태를 기다리고 실제 시간 상한에서 상태를 남긴다(PR #15 원칙).
    /// </summary>
    public sealed class Chapter0RabbitHoleControlledTests : LockOnFixture
    {
        const string NotInBuild = "Assets/_Game/Scenes/Levels/NotInBuild.unity";
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string RabbitHolePath = "Assets/_Game/Data/Dialogue/Chapter0_RabbitHole.asset";
        const float FadeSeconds = 0.25f;
        const float HoldSeconds = 0.5f;

        GameplayInputGate gate;
        FallRecovery recovery;
        ScreenFader fader;
        FadeTuning tuning;
        DialogueRunner runner;
        Chapter0Director director;
        Chapter0RabbitHoleEntry entry;
        Interactable target;
        DialogueSequence sequence, otherGameplay, otherCutscene;
        int restartStarted;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            yield return SetUpWorld();
            gate = player.AddComponent<GameplayInputGate>();
            reader.Gate = gate;
            var hudGo = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/GameHud.prefab"));
            extras.Add(hudGo);
            var hud = hudGo.GetComponent<GameHud>();
            fader = hud.ScreenFader;
            var settings = ScriptableObject.CreateInstance<FallRecoverySettings>();
            tuning = FadeTuning.CreateDefault();
            tuning.fadeInSeconds = 0.2f;
            extras.Add(settings);
            extras.Add(tuning);
            var spawn = new GameObject("Spawn").transform;
            spawn.position = new Vector3(0f, 0f, -5f);
            extras.Add(spawn.gameObject);

            var recoveryGo = new GameObject("FallRecovery");
            recoveryGo.SetActive(false);
            recovery = recoveryGo.AddComponent<FallRecovery>();
            recovery.Configure(pc, cam, spawn, settings);
            var adapter = recoveryGo.AddComponent<FallRecoveryFade>();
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
            FastDialogue();

            sequence = UnityEditor.AssetDatabase.LoadAssetAtPath<DialogueSequence>(RabbitHolePath);
            Assert.That(sequence, Is.Not.Null, RabbitHolePath);
            otherGameplay = MakeSequence("TEST-GAMEPLAY", "g1");
            otherCutscene = MakeSequence("TEST-CUTSCENE", "c1");

            var directorGo = new GameObject("Director");
            directorGo.SetActive(false);
            director = directorGo.AddComponent<Chapter0Director>();
            director.SetInputGate(gate);
            director.ScenePathOverride = NotInBuild; // 실제 로드는 일어나지 않는다(전환 실패 경로)
            director.SetNextStageScenePath(GiantRoomPath); // 7단계: 등록된 다음 스테이지(사전 검사 통과)
            director.SceneLoaderForTests = _ => StageSceneLoader.LoadSingle(NotInBuild); // 로드 시작은 실패시킨다(실제 로드 없음, 기존 실패 경로와 같은 오류)
            director.RestartStarted += () => restartStarted++;
            directorGo.SetActive(true);
            extras.Add(directorGo);

            var targetGo = new GameObject("RabbitHoleTarget");
            target = targetGo.AddComponent<Interactable>();
            target.Configure(targetGo.transform, targetGo.transform);
            target.SetInteractable(false); // 씬 기본값과 같다(처리기를 등록한 뒤에만 켠다)
            target.RequireCameraAim = false;
            target.RequireLineOfSight = false;
            target.SingleUse = false;
            extras.Add(targetGo);

            var entryGo = new GameObject("RabbitHoleEntry");
            entryGo.SetActive(false);
            entry = entryGo.AddComponent<Chapter0RabbitHoleEntry>();
            entry.Configure(target, runner, sequence, fader, tuning, gate, recovery, lockOn, director);
            entry.FallFadeOutSeconds = FadeSeconds;
            entry.BlackoutHoldSeconds = HoldSeconds;
            entryGo.SetActive(true);
            extras.Add(entryGo);
            director.SetRabbitHoleEntry(entry);

            restartStarted = 0;
            pc.ManualSimulation = false;
            Time.captureDeltaTime = 1f / 60f;
            yield return WaitUntil(() => director.HasGameplayStarted, 5f, "director gameplay start");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            if (entry != null) entry.AcceptFaultForTests = null;
            TearDownWorld();
            GameSessionState.ResetForTests();
            yield return null;
        }

        void FastDialogue()
        {
            var t = runner.Tuning;
            t.charactersPerSecond = 400f;
            t.autoBaseSeconds = 0.1f;
            t.autoPerCharacterSeconds = 0f;
            t.autoMinSeconds = 0.2f;
            t.autoMaxSeconds = 0.3f;
        }

        DialogueSequence MakeSequence(string id, string lineId)
        {
            var seq = ScriptableObject.CreateInstance<DialogueSequence>();
            seq.sequenceId = id;
            seq.lines = new List<DialogueLine> { new(lineId, "앨리스", "가나다", DialogueAdvanceMode.Auto) };
            extras.Add(seq);
            return seq;
        }

        static string H(FadeHandle h) => h == null ? "none" : $"#{h.Id}->{h.TargetAlpha} {h.Status}";

        string Diag() =>
            $"entry={entry.State}/{entry.Result} issue='{entry.LastIssue}' blackout={H(entry.Blackout)} restore={H(entry.RestoreHandle)} begins={entry.BeginCount} transitions={entry.TransitionRequestCount}, " +
            $"dialogue={runner.State} seq={(runner.CurrentSequence != null ? runner.CurrentSequence.sequenceId : "-")} line {runner.LineIndex}, alpha={fader.Alpha:F3} current={H(fader.Current)}, " +
            $"gate=[{gate.DescribeOwners()}], recovering={recovery.IsRecovering} suspensions={recovery.SuspensionCount}, " +
            $"director restarting={director.IsRestarting} load={director.IsLoadRequested} error='{director.LastRestartError}' progress=({director.Progress}), " +
            $"target available={target.IsAvailable} success={target.SuccessCount} reject={target.RejectCount}, real={Time.realtimeSinceStartup:F2}s";

        IEnumerator WaitUntil(Func<bool> done, float realCap, string what, Action eachFrame = null)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time: {(entry != null ? Diag() : "no entry")}");
                eachFrame?.Invoke();
                yield return null;
            }
        }

        void AssertReleased(string when)
        {
            Assert.That(gate.IsBlockedBy(entry), Is.False, when + ": entry input block released: " + Diag());
            Assert.That(recovery.IsSuspendedBy(entry), Is.False, when + ": entry recovery suspend released: " + Diag());
            Assert.That(entry.HoldsInputBlock || entry.HoldsRecoverySuspend, Is.False, when);
        }

        void AssertIdleAfterAbnormal(string when)
        {
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle), when + ": " + Diag());
            Assert.That(entry.Result, Is.EqualTo(Chapter0RabbitHoleResult.Abnormal), when);
            Assert.That(entry.LastIssue, Is.Not.Null.And.Not.Empty, when);
            AssertReleased(when);
            Assert.That(target.IsAvailable, Is.True, when + ": target offered again for a retry (D-4)");
        }

        IEnumerator WaitAbnormalRestored(string when) =>
            WaitUntil(() => entry.State == Chapter0RabbitHoleState.Idle && entry.Result == Chapter0RabbitHoleResult.Abnormal, 10f, when + " restored");

        IEnumerator Accept()
        {
            Assert.That(target.TryInteract(), Is.True, "F request accepted: " + Diag());
            yield return WaitUntil(() => entry.OwnsCurrentDialogue, 5f, "rabbit hole dialogue started");
        }

        static void ExpectRestartFailure()
        {
            LogAssert.Expect(LogType.Error, new Regex("not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex("Restart failed"));
        }

        // ------------------------------------------------------------------ 1·2. 수락 프레임과 거절

        [UnityTest]
        public IEnumerator Accept_TakesOwnershipSynchronously_DisablesTarget_DialogueStartsNextFrame()
        {
            Assert.That(target.IsAvailable, Is.True, "entry registered its handler and offered the target");
            Assert.That(target.RequestHandler, Is.Not.Null);
            Assert.That(target.TryInteract(), Is.True);
            // 수락 프레임: 입력 제한·자동 복구 중지 소유, 대상 꺼짐, 대사는 아직(상호작용 호출 스택 밖에서 시작)
            Assert.That(gate.IsBlockedBy(entry), Is.True, Diag());
            Assert.That(recovery.IsSuspendedBy(entry), Is.True);
            Assert.That(entry.HoldsInputBlock && entry.HoldsRecoverySuspend, Is.True);
            Assert.That(target.IsAvailable, Is.False, "target off once accepted");
            Assert.That(target.SuccessCount, Is.EqualTo(1));
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Dialogue));
            Assert.That(entry.IsRunning, Is.True);
            Assert.That(runner.IsPlaying, Is.False, "dialogue starts outside the interaction call stack");
            Assert.That(target.TryInteract(), Is.False, "second request while running does nothing");
            yield return null;
            yield return null;
            Assert.That(runner.CurrentSequence, Is.SameAs(sequence), Diag());
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(entry.OwnsCurrentDialogue, Is.True);
            Assert.That(entry.TryBegin(target), Is.False, "not idle");
            Assert.That(entry.LastIssue, Does.Contain("not idle"));
            Assert.That(entry.BeginCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Refusals_DirectorInactive_Restarting_NoRunner_LeaveStateTargetAndInputUnchanged()
        {
            void AssertRefused(string why)
            {
                Assert.That(target.TryInteract(), Is.False, why + ": " + Diag());
                Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle), why);
                Assert.That(entry.LastIssue, Does.Contain(why));
                Assert.That(target.SuccessCount, Is.Zero, why + ": no Interacted / tutorial completion");
                Assert.That(gate.IsBlockedBy(entry) || recovery.IsSuspendedBy(entry), Is.False, why);
                Assert.That(entry.BeginCount, Is.Zero);
            }

            director.enabled = false;
            AssertRefused("director inactive");
            Assert.That(target.IsAvailable, Is.True, "refusal leaves the target as it was");
            director.enabled = true;
            yield return null;

            ExpectRestartFailure();
            Assert.That(director.RequestRestart(), Is.True);
            AssertRefused("director restarting or loading");
            yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");

            // 필수 참조가 없으면 대상을 켜지 않는다(안내 없음). 처리기를 직접 불러도 거절한다.
            entry.Configure(target, null, sequence, fader, tuning, gate, recovery, lockOn, director);
            Assert.That(target.IsAvailable, Is.False, "not offered without a DialogueRunner");
            Assert.That(entry.TryBegin(target), Is.False);
            Assert.That(entry.LastIssue, Does.Contain("no DialogueRunner"));
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle));
            Assert.That(gate.IsBlockedBy(entry) || recovery.IsSuspendedBy(entry), Is.False);
            entry.Configure(target, runner, sequence, fader, tuning, gate, recovery, lockOn, director);
            Assert.That(target.IsAvailable, Is.True, "offered again once the references are back");

            Assert.That(target.RejectCount, Is.EqualTo(2));
            Assert.That(target.TryInteract(), Is.True, "accepted once the conditions hold");
        }

        // ------------------------------------------------------------------ 3. 수락 처리 중 예외

        [UnityTest]
        public IEnumerator AcceptFault_RollsBackOwnership_NoLeak_RetrySucceeds()
        {
            entry.AcceptFaultForTests = () => throw new InvalidOperationException("injected accept fault");
            LogAssert.Expect(LogType.Exception, new Regex("injected accept fault"));
            Assert.That(target.TryInteract(), Is.False, "exception inside the handler is a refusal, never thrown out");
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle));
            AssertReleased("after the fault");
            Assert.That(target.IsAvailable, Is.True, "target offered again");
            Assert.That(entry.BeginCount, Is.Zero);
            yield return null;
            Assert.That(runner.IsPlaying, Is.False, "no coroutine from the failed accept");

            entry.AcceptFaultForTests = null;
            yield return Accept();
        }

        // ------------------------------------------------------------------ 4. 정상 흐름

        [UnityTest]
        public IEnumerator Normal_FadeOnlyFromRh02_HoldAfterDialogueAndFade_TransitionOnce([Values(60, 12)] int fps)
        {
            Time.captureDeltaTime = 1f / fps;
            float endAt = -1f, fadeStartAt = -1f, transitionAt = -1f;
            var fadeHandles = new HashSet<FadeHandle>();
            bool sawLine0 = false;
            runner.SequenceEnded += (s, r) => { if (s == sequence && endAt < 0f) endAt = Time.unscaledTime; };
            runner.LineStarted += (s, i) => { if (s == sequence && i == 1 && fadeStartAt < 0f) fadeStartAt = Time.unscaledTime; };
            director.RestartStarted += () => transitionAt = Time.unscaledTime;
            ExpectRestartFailure();
            yield return Accept();
            yield return WaitUntil(() => transitionAt >= 0f, 20f, "transition request", () =>
            {
                if (runner.CurrentSequence == sequence && runner.LineIndex == 0)
                {
                    sawLine0 = true;
                    Assert.That(entry.Blackout, Is.Null, "no fade during RH-01: " + Diag());
                    Assert.That(fader.Alpha, Is.EqualTo(0f), "screen clear during RH-01");
                }
                if (entry.Blackout != null) fadeHandles.Add(entry.Blackout);
                if (fader.Current != null && fader.Current.TargetAlpha > 0f) fadeHandles.Add(fader.Current);
            });
            Assert.That(sawLine0, Is.True, "RH-01 was shown");
            Assert.That(fadeStartAt, Is.GreaterThanOrEqualTo(0f), "RH-02 started");
            Assert.That(fadeHandles.Count, Is.EqualTo(1), "exactly one fade-out request (RH-02 start, no duplicate)");
            Assert.That(entry.TransitionRequestCount, Is.EqualTo(1));
            Assert.That(restartStarted, Is.EqualTo(1), "exactly one restart request");
            Assert.That(entry.Result, Is.EqualTo(Chapter0RabbitHoleResult.TransitionRequested));
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.TransitionPending));
            Assert.That(fader.Alpha, Is.EqualTo(1f), "fully black when the transition is requested");
            Assert.That(gate.IsBlockedBy(entry) && recovery.IsSuspendedBy(entry), Is.True, "ownership kept while the transition is pending");
            // 유지 시간은 대사 정상 종료와 암전 완료가 모두 끝난 뒤부터 센다.
            float frame = 1f / fps;
            float bothDone = Mathf.Max(endAt, fadeStartAt + FadeSeconds);
            Assert.That(transitionAt - endAt, Is.GreaterThanOrEqualTo(HoldSeconds - 1e-4f), "hold counted after the dialogue end");
            Assert.That(transitionAt - (fadeStartAt + FadeSeconds), Is.GreaterThanOrEqualTo(HoldSeconds - 1e-4f), "hold counted after the fade end");
            Assert.That(transitionAt - bothDone, Is.LessThanOrEqualTo(HoldSeconds + 3f * frame + 1e-4f), "no extra wait beyond the hold");
            // 실제 로드 전 실패(이 구성): 진행 기록 불변, 복원 후 재시도 가능
            yield return WaitAbnormalRestored("restart failure");
            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "not recorded without a load request");
            Assert.That(fader.Alpha, Is.EqualTo(0f), "own blackout faded back in");
            AssertIdleAfterAbnormal("after restart failure");
        }

        // ------------------------------------------------------------------ 5. 숲 게임플레이 대사 중 F

        [UnityTest]
        public IEnumerator GameplayDialoguePlaying_InterruptedInAcceptFrame_ThenRabbitHoleDialogue()
        {
            DialogueEndReason? reason = null;
            Assert.That(runner.Play(otherGameplay, DialoguePlayMode.Gameplay, r => reason = r), Is.True);
            yield return null;
            Assert.That(target.TryInteract(), Is.True);
            Assert.That(reason, Is.EqualTo(DialogueEndReason.Interrupted), "gameplay dialogue ended in the accept frame (DD-037)");
            Assert.That(runner.IsPlaying, Is.False);
            yield return WaitUntil(() => entry.OwnsCurrentDialogue, 5f, "rabbit hole dialogue");
        }

        // ------------------------------------------------------------------ 6. 대사 비정상 종료

        [UnityTest]
        public IEnumerator DialogueAbnormal_RejectedDisabledReplaced_RestoresOwnOnly_ProgressKept_RetrySucceeds(
            [Values("rejected", "runnerDisabled", "replacedBeforeFade", "replacedDuringFade")] string kind)
        {
            bool enteredBefore = kind == "runnerDisabled";
            if (enteredBefore) director.Progress.MarkRabbitHoleEntered(); // 개발 도구로 이미 true인 값도 그대로
            if (kind == "rejected")
            {
                runner.Tuning.charactersPerSecond = 0f; // Play 거부(invalid tuning)
                LogAssert.Expect(LogType.Warning, new Regex("Play rejected"));
                Assert.That(target.TryInteract(), Is.True);
                yield return WaitAbnormalRestored(kind);
                Assert.That(entry.LastIssue, Does.Contain("rejected"));
                FastDialogue();
            }
            else
            {
                yield return Accept();
                if (kind == "replacedDuringFade")
                    yield return WaitUntil(() => entry.Blackout != null && fader.Alpha > 0.05f, 5f, "blackout started");
                if (kind == "runnerDisabled")
                {
                    runner.enabled = false;
                    yield return WaitAbnormalRestored(kind);
                    runner.enabled = true;
                }
                else
                {
                    DialogueEndReason? otherEnd = null;
                    Assert.That(runner.Play(otherCutscene, DialoguePlayMode.Cutscene, r => otherEnd = r), Is.True);
                    yield return WaitUntil(() => entry.State != Chapter0RabbitHoleState.Dialogue, 5f, "entry noticed the replacement");
                    Assert.That(runner.CurrentSequence, Is.SameAs(otherCutscene), "the other owner's dialogue is not interrupted by the restore");
                    Assert.That(entry.OwnsCurrentDialogue, Is.False);
                    yield return WaitAbnormalRestored(kind);
                    Assert.That(otherEnd, Is.Null.Or.EqualTo(DialogueEndReason.Completed), "other dialogue never interrupted by the entry");
                    yield return WaitUntil(() => !runner.IsPlaying, 5f, "other dialogue end");
                }
            }
            Assert.That(fader.Alpha, Is.EqualTo(0f), "own blackout restored to clear: " + Diag());
            AssertIdleAfterAbnormal(kind);
            Assert.That(entry.TransitionRequestCount, Is.Zero);
            Assert.That(director.Progress.RabbitHoleEntered, Is.EqualTo(enteredBefore), "progress unchanged");
            yield return null; // 게이트 해제 프레임을 넘긴다
            yield return Accept();
        }

        // ------------------------------------------------------------------ 7. 암전 대체·취소

        [UnityTest]
        public IEnumerator Blackout_ReplacedOrCancelled_Abnormal_KeepsOtherOwnersScreen([Values("replaced", "faderDisabledWhileHolding")] string kind)
        {
            yield return Accept();
            if (kind == "replaced")
            {
                yield return WaitUntil(() => entry.Blackout != null, 5f, "blackout started");
                var other = fader.FadeOut(0.05f); // 다른 소유자의 화면
                yield return WaitAbnormalRestored(kind);
                yield return WaitUntil(() => other.IsDone, 2f, "other owner's fade done");
                Assert.That(fader.Current, Is.SameAs(other), "other owner's screen kept: " + Diag());
                Assert.That(fader.Alpha, Is.EqualTo(1f));
                Assert.That(entry.RestoreHandle, Is.Null);
                fader.ReleaseIfCurrent(other);
            }
            else
            {
                yield return WaitUntil(() => entry.State == Chapter0RabbitHoleState.Holding, 10f, "holding");
                fader.enabled = false; // 완료된 암전의 상태는 그대로지만 화면이 투명해진다
                yield return WaitAbnormalRestored(kind);
                Assert.That(entry.LastIssue, Does.Contain("inactive"));
                fader.enabled = true;
            }
            AssertIdleAfterAbnormal(kind);
            Assert.That(entry.TransitionRequestCount, Is.Zero, "no transition after a lost blackout");
        }

        // ------------------------------------------------------------------ 8. 외부 낙하 복구

        [UnityTest]
        public IEnumerator ExternalRecovery_DuringDialogue_InterruptsOwnDialogue_WaitsForRecovery_ThenAbnormal()
        {
            yield return Accept();
            Assert.That(recovery.RequestRecovery(), Is.True, "external RequestRecovery is allowed while suspended");
            yield return WaitUntil(() => !entry.OwnsCurrentDialogue, 5f, "own dialogue interrupted");
            Assert.That(recovery.IsRecovering, Is.True, "recovery still running when the dialogue is cut");
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Restoring), "waits for the recovery");
            Assert.That(gate.IsBlockedBy(entry), Is.True, "input stays blocked until the recovery ends");
            yield return WaitUntil(() => !recovery.IsRecovering, 10f, "recovery end");
            yield return WaitAbnormalRestored("external recovery");
            Assert.That(entry.LastIssue, Does.Contain("recovery"));
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            Assert.That(fader.Alpha, Is.EqualTo(0f));
            AssertIdleAfterAbnormal("after the recovery");
        }

        // ------------------------------------------------------------------ 9. 전환 실패·취소

        [UnityTest]
        public IEnumerator Transition_RefusedCancelledFailed_RestoreAndRetry_ProgressAndSessionUnchanged([Values("refused", "cancelled", "failed")] string kind)
        {
            bool enteredBefore = kind == "cancelled";
            if (enteredBefore) director.Progress.MarkRabbitHoleEntered();
            if (kind == "failed") GameSessionState.StartNewGame(); // 비정상 오프닝 세션처럼 시청 기록이 없는 세션
            bool seenBefore = GameSessionState.OpeningSeen;
            Action onRestart = kind switch
            {
                "refused" => () => director.enabled = false, // 요청 안에서 취소 → RequestRestart false
                "cancelled" => () => extras.Add(FrameHook.Create(-300, () => director.enabled = false).gameObject), // 다음 프레임 로드 요청 전(코루틴 재개 전) 취소
                _ => null,
            };
            if (onRestart != null) director.RestartStarted += onRestart;
            if (kind == "failed") ExpectRestartFailure();
            yield return Accept();
            yield return WaitAbnormalRestored(kind);
            if (onRestart != null) director.RestartStarted -= onRestart;
            Assert.That(entry.TransitionRequestCount, Is.EqualTo(1));
            Assert.That(restartStarted, Is.EqualTo(1));
            Assert.That(director.IsLoadRequested, Is.False);
            Assert.That(entry.LastIssue, Does.Contain(kind == "refused" ? "refused" : "before loading"));
            Assert.That(director.Progress.RabbitHoleEntered, Is.EqualTo(enteredBefore), "progress unchanged before a load request");
            Assert.That(GameSessionState.OpeningSeen, Is.EqualTo(seenBefore), "session (opening seen) unchanged");
            Assert.That(fader.Alpha, Is.EqualTo(0f), "blackout restored");
            Assert.That(gate.IsBlocked, Is.False, "no input block left: " + Diag());
            AssertIdleAfterAbnormal(kind);
            director.enabled = true;
            yield return null;
            yield return Accept();
        }

        [UnityTest]
        public IEnumerator RequestRabbitHoleTransition_WhileAlreadyRestarting_ReturnsTrue_NoSecondRestart()
        {
            ExpectRestartFailure();
            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "already leaving the stage");
            Assert.That(restartStarted, Is.EqualTo(1), "no duplicate restart");
            yield return WaitUntil(() => !director.IsRestarting, 5f, "restart failure");
        }

        // ------------------------------------------------------------------ 10. 비활성화·파괴

        [UnityTest]
        public IEnumerator DisableOrDestroy_Aborts_ReleasesOwnOnly_NoCallbacks_ReenableAllowsNewAttempt(
            [Values("disableWhileHolding", "disableWhileRestoring", "disableKeepsOtherScreen", "destroyDuringDialogue")] string kind)
        {
            if (kind == "disableWhileRestoring")
            {
                runner.Tuning.autoMinSeconds = 2f; // RH-02가 암전 완료 뒤에도 재생 중이도록
                runner.Tuning.autoMaxSeconds = 2f;
            }
            yield return Accept();
            FadeHandle other = null;
            if (kind == "disableWhileHolding")
                yield return WaitUntil(() => entry.State == Chapter0RabbitHoleState.Holding, 10f, "holding");
            if (kind == "disableWhileRestoring")
            {
                yield return WaitUntil(() => entry.Blackout != null && entry.Blackout.IsDone && entry.OwnsCurrentDialogue, 10f, "blackout done during RH-02");
                runner.Interrupt(); // 자기 대사 중단 → 비정상 종료 → 복원 페이드
                yield return WaitUntil(() => entry.RestoreHandle != null, 5f, "restore fade");
                Assert.That(entry.RestoreHandle.IsDone, Is.False, "restore fade still running");
            }
            if (kind == "disableKeepsOtherScreen")
                other = fader.FadeOut(0.05f);

            if (kind == "destroyDuringDialogue")
            {
                Object.Destroy(entry);
                yield return null;
                Assert.That(runner.IsPlaying, Is.False, "own dialogue interrupted on destroy");
                Assert.That(gate.IsBlocked, Is.False, "no input block left: " + gate.DescribeOwners());
                Assert.That(recovery.SuspensionCount, Is.Zero);
                Assert.That(target.IsAvailable, Is.False, "target off without its handler");
                Assert.That(target.RequestHandler, Is.Null, "own handler removed");
                Assert.That(restartStarted, Is.Zero);
                yield break;
            }

            entry.gameObject.SetActive(false);
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Aborted));
            Assert.That(entry.Result, Is.EqualTo(Chapter0RabbitHoleResult.Aborted));
            AssertReleased("aborted");
            Assert.That(gate.IsBlocked, Is.False, gate.DescribeOwners());
            Assert.That(target.IsAvailable, Is.False);
            Assert.That(runner.IsPlaying, Is.False, "own dialogue interrupted");
            if (other != null)
            {
                Assert.That(fader.Current, Is.SameAs(other), "other owner's fade kept");
                fader.ReleaseIfCurrent(other);
            }
            else
            {
                Assert.That(fader.Alpha, Is.EqualTo(0f), "own blackout / restore fade released at once");
            }
            Assert.That(restartStarted, Is.Zero, "no director callback");
            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "no progress record");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Aborted), "stale routines do not resume");

            entry.gameObject.SetActive(true);
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle), "new idle in the same scene");
            Assert.That(target.IsAvailable, Is.True);
            yield return null;
            yield return Accept();
        }

        // ------------------------------------------------------------------ 11. 재진입

        [UnityTest]
        public IEnumerator Reentry_BlockStartedHandlerDisablesEntry_AcceptRefusedAndReleased()
        {
            Action h = null;
            h = () => { gate.BlockStarted -= h; entry.enabled = false; };
            gate.BlockStarted += h;
            Assert.That(target.TryInteract(), Is.False, "superseded while blocking: " + Diag());
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Aborted));
            AssertReleased("aborted in BlockStarted");
            Assert.That(gate.IsBlocked, Is.False);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(runner.IsPlaying, Is.False, "stale accept started nothing");
            entry.enabled = true;
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Idle));
            yield return Accept();
        }

        [UnityTest]
        public IEnumerator Reentry_TransitionHandlerDisablesEntry_StaysAborted_NotOverwritten()
        {
            Action h = () => entry.enabled = false;
            director.RestartStarted += h;
            ExpectRestartFailure();
            yield return Accept();
            yield return WaitUntil(() => entry.State == Chapter0RabbitHoleState.Aborted, 20f, "aborted inside the transition request");
            director.RestartStarted -= h;
            Assert.That(entry.Result, Is.EqualTo(Chapter0RabbitHoleResult.Aborted), "not overwritten by TransitionRequested");
            AssertReleased("aborted in the transition handler");
            Assert.That(fader.Alpha, Is.EqualTo(0f), "own blackout released");
            yield return WaitUntil(() => !director.IsRestarting, 5f, "director restart failure");
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Aborted), "stale TransitionPending loop does not restore");
        }

        [UnityTest]
        public IEnumerator Reentry_ReleasedHandlerStartsNewAttempt_OldRestoreDoesNotOverwrite()
        {
            yield return Accept();
            int attempts = 0;
            Action h = null;
            h = () =>
            {
                if (gate.IsBlocked || attempts > 0) return;
                attempts++;
                gate.Released -= h;
                Assert.That(target.TryInteract(), Is.True, "new attempt from the Released handler: " + Diag());
            };
            gate.Released += h;
            runner.Interrupt(); // 비정상 종료 → 복원 → 마지막 Unblock에서 Released
            yield return WaitUntil(() => attempts > 0, 10f, "released handler ran");
            Assert.That(entry.State, Is.EqualTo(Chapter0RabbitHoleState.Dialogue), "new attempt kept: " + Diag());
            Assert.That(entry.Result, Is.EqualTo(Chapter0RabbitHoleResult.None), "old restore did not overwrite the new attempt");
            Assert.That(gate.IsBlockedBy(entry) && recovery.IsSuspendedBy(entry), Is.True, "new attempt owns input and recovery");
            Assert.That(entry.BeginCount, Is.EqualTo(2));
            yield return WaitUntil(() => entry.OwnsCurrentDialogue, 5f, "new attempt dialogue");
        }

        [UnityTest]
        public IEnumerator Reentry_InterruptedGameplayDialogueStartsAnother_AcceptStillWins()
        {
            Assert.That(runner.Play(otherGameplay, DialoguePlayMode.Gameplay, _ => runner.Play(otherGameplay, DialoguePlayMode.Gameplay)), Is.True);
            yield return null;
            Assert.That(target.TryInteract(), Is.True);
            yield return WaitUntil(() => entry.OwnsCurrentDialogue, 5f, "rabbit hole dialogue replaced the restarted gameplay dialogue");
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Cutscene));
        }

        // ------------------------------------------------------------------ 11. 숲 대사(통제)

        GameObject volumeGo;
        Chapter0ForestEntryTrigger forest;
        DialogueSequence forestSequence;

        IEnumerator MakeForest()
        {
            volumeGo = new GameObject("TestForestVolume");
            volumeGo.SetActive(false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = false;
            volume.blendDistance = 2f;
            var box = volumeGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(12f, 1f, 0f);
            box.size = new Vector3(2f, 2f, 2f);
            volumeGo.SetActive(true);
            extras.Add(volumeGo);
            forestSequence = MakeSequence("TEST-FOREST", "f1");
            forestSequence.defaultMode = DialoguePlayMode.Gameplay;
            var go = new GameObject("ForestTrigger");
            go.SetActive(false);
            forest = go.AddComponent<Chapter0ForestEntryTrigger>();
            forest.Configure(director, player.transform, volumeGo, runner, forestSequence, entry);
            go.SetActive(true);
            extras.Add(go);
            yield return null;
            Assert.That(forest.ColliderCount, Is.EqualTo(1));
            Assert.That(forest.EntryThreshold, Is.EqualTo(2f), "blendDistance read from the Volume at runtime");
        }

        IEnumerator TeleportTo(float x)
        {
            pc.Teleport(new Vector3(x, 0.05f, 0f), 90f);
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Forest_RejectedThenRetriesAfterDelay_WarnsOnce_MarksDoneOnAccept()
        {
            yield return MakeForest();
            yield return TeleportTo(0f);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(forest.PlayAttempts, Is.Zero, "outside the threshold: " + forest.CurrentDistance);
            runner.Tuning.charactersPerSecond = 0f;
            LogAssert.Expect(LogType.Warning, new Regex("Play rejected"));
            LogAssert.Expect(LogType.Warning, new Regex("forest line Play rejected"));
            yield return TeleportTo(9.5f); // 상자 가장자리 x=11에서 1.5m
            yield return WaitUntil(() => forest.PlayAttempts == 1, 5f, "first attempt");
            Assert.That(director.Progress.ForestLineDone, Is.False, "not recorded on rejection");
            float rejectedAt = Time.unscaledTime;
            yield return WaitUntil(() => Time.unscaledTime - rejectedAt >= 0.5f, 5f, "half the retry delay");
            Assert.That(forest.PlayAttempts, Is.EqualTo(1), "no retry before the delay");
            FastDialogue();
            yield return WaitUntil(() => director.Progress.ForestLineDone, 5f, "retry after the delay");
            Assert.That(forest.PlayAttempts, Is.EqualTo(2));
            Assert.That(Time.unscaledTime - rejectedAt, Is.GreaterThanOrEqualTo(forest.RetryDelaySeconds - 1f / 60f - 1e-4f), "retried only after the delay (observation may lag one frame)");
            Assert.That(forest.DistanceAtPlay, Is.LessThanOrEqualTo(forest.EntryThreshold));
            Assert.That(runner.CurrentSequence, Is.SameAs(forestSequence));
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Gameplay));
            Assert.That(gate.IsBlocked, Is.False, "gameplay dialogue keeps control");
            yield return WaitUntil(() => !runner.IsPlaying, 5f, "forest line end");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(forest.PlayAttempts, Is.EqualTo(2), "never replayed");
        }

        [UnityTest]
        public IEnumerator Forest_SynchronousEndInsidePlay_MarksDone_NoReplay()
        {
            yield return MakeForest();
            Action<DialogueSequence> cut = s => { if (s == forestSequence) runner.Interrupt(); };
            runner.SequenceStarted += cut;
            yield return TeleportTo(10f);
            yield return WaitUntil(() => director.Progress.ForestLineDone, 5f, "done by the synchronous end callback");
            runner.SequenceStarted -= cut;
            Assert.That(forest.PlayAttempts, Is.EqualTo(1));
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(forest.PlayAttempts, Is.EqualTo(1), "an interrupted forest line is not replayed");
        }

        [UnityTest]
        public IEnumerator Forest_WaitsForGateDialogueAndRabbitHole_ThenPlaysIfStillInRange()
        {
            yield return MakeForest();
            var owner = new object();
            gate.Block(owner);
            yield return TeleportTo(10f);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(forest.PlayAttempts, Is.Zero, "waits while input is blocked");
            gate.Unblock(owner);

            Assert.That(runner.Play(otherGameplay, DialoguePlayMode.Gameplay), Is.True);
            yield return null;
            Assert.That(forest.PlayAttempts, Is.Zero, "does not cut another dialogue");
            Assert.That(runner.CurrentSequence, Is.SameAs(otherGameplay));
            yield return WaitUntil(() => director.Progress.ForestLineDone, 5f, "played after the other dialogue ended (position state)");
            Assert.That(forest.PlayAttempts, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Forest_DoesNotStartWhileRabbitHoleRuns_AndDisableDoesNotCutForestLine()
        {
            yield return MakeForest();
            yield return Accept();
            yield return TeleportTo(10f);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(forest.PlayAttempts, Is.Zero, "rabbit hole sequence running");
            entry.gameObject.SetActive(false); // 중단 → Aborted(IsRunning false)
            yield return WaitUntil(() => director.Progress.ForestLineDone, 5f, "forest line after the rabbit hole stopped");
            Assert.That(runner.CurrentSequence, Is.SameAs(forestSequence));
            forest.enabled = false;
            yield return null;
            Assert.That(runner.CurrentSequence, Is.SameAs(forestSequence), "disabling the trigger does not cut its line");
        }
    }
}
#endif
