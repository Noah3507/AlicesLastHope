#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 7-1 통제 테스트: 디렉터의 다음 스테이지 로드(RequestLoad·RequestRabbitHoleTransition)와 도입 정책, 도착 연출(대사 전 페이드 인).
    /// 실제 씬 로드는 하지 않는다(로드 시작은 테스트 주입으로 실패시킨다). 실제 거인의 방 로드는 Chapter0GiantRoomSceneTests·Chapter0RabbitHoleSceneTests가 본다.
    /// </summary>
    public sealed class Chapter0StageLoadControlledTests : LockOnFixture
    {
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string NotInBuild = "Assets/_Game/Scenes/Levels/NotInBuild.unity";

        GameplayInputGate gate;
        FallRecovery recovery;
        ScreenFader fader;
        DialogueRunner runner;
        DialogueSequence sequence;
        FadeTuning tuning;
        int loaderCalls, restartStarted, restartFailed;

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
            tuning = FadeTuning.CreateDefault();
            tuning.fadeInSeconds = 0.25f;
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
            runner.Tuning.autoMinSeconds = 0.3f;

            sequence = ScriptableObject.CreateInstance<DialogueSequence>();
            sequence.sequenceId = "TEST-ARRIVAL";
            sequence.lines = new List<DialogueLine> { new("a1", "앨리스", "가나", DialogueAdvanceMode.Auto), new("a2", "앨리스", "다라", DialogueAdvanceMode.Auto) };
            extras.Add(sequence);
            loaderCalls = restartStarted = restartFailed = 0;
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

        Chapter0Opening MakeArrival(bool fadeInFirst, AudioClip clip = null, AudioSource source = null)
        {
            var go = new GameObject("Arrival");
            go.SetActive(false);
            var arrival = go.AddComponent<Chapter0Opening>();
            arrival.Configure(runner, sequence, fader, tuning, gate, recovery, cam, pc, lockOn);
            arrival.ConfigureArrival(fadeInFirst, clip, source);
            go.SetActive(true);
            extras.Add(go);
            return arrival;
        }

        /// <summary>디렉터를 만들고 Awake·Start를 실행한다. 로드 시작은 실패하도록 주입한다(실제 씬 로드 없음).</summary>
        Chapter0Director MakeDirector(Chapter0IntroPolicy policy, bool tutorialsDone, Chapter0Opening intro, string next = GiantRoomPath)
        {
            var go = new GameObject("Director");
            go.SetActive(false);
            var director = go.AddComponent<Chapter0Director>();
            director.SetInputGate(gate);
            director.ConfigureStage(policy, tutorialsDone, intro);
            director.SetNextStageScenePath(next);
            director.SceneLoaderForTests = _ => { loaderCalls++; return StageSceneLoader.LoadSingle(NotInBuild); };
            director.RestartStarted += () => restartStarted++;
            director.RestartFailed += _ => restartFailed++;
            go.SetActive(true);
            extras.Add(go);
            return director;
        }

        IEnumerator WaitUntil(System.Func<bool> done, float realCap, string what)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s real time (gate=[{gate.DescribeOwners()}] alpha={fader.Alpha:F2})");
                yield return null;
            }
        }

        static void ExpectLoadStartFailure()
        {
            LogAssert.Expect(LogType.Error, new Regex("not in Build Settings"));
            LogAssert.Expect(LogType.Error, new Regex("Restart failed"));
        }

        // ------------------------------------------------------------------ RequestLoad / RequestRabbitHoleTransition

        [UnityTest]
        public IEnumerator RabbitHoleTransition_EmptyOrUnregisteredPath_Refused_NoStateChange([Values("", NotInBuild)] string path)
        {
            var director = MakeDirector(Chapter0IntroPolicy.OpeningOncePerSession, false, null, path);
            yield return WaitUntil(() => director.HasGameplayStarted, 3f, "gameplay start");
            LogAssert.Expect(LogType.Error, new Regex("Stage load refused"));
            Assert.That(director.RequestRabbitHoleTransition(), Is.False, "refused");
            Assert.That(director.IsRestarting || director.IsLoadRequested, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "no input block taken");
            Assert.That(restartStarted, Is.Zero, "nothing started");
            Assert.That(loaderCalls, Is.Zero);
            Assert.That(director.LastRestartError, Is.Not.Empty);
        }

        [UnityTest]
        public IEnumerator RabbitHoleTransition_LoadStartFails_RestoresGate_RetryAllowed_SessionUnchanged()
        {
            var director = MakeDirector(Chapter0IntroPolicy.OpeningOncePerSession, false, null);
            yield return WaitUntil(() => director.HasGameplayStarted, 3f, "gameplay start");
            GameSessionState.MarkOpeningSeen();
            ExpectLoadStartFailure();
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "accepted (leaving)");
            Assert.That(director.LeaveTargetPath, Is.EqualTo(GiantRoomPath), "loads the next stage, not this scene");
            Assert.That(gate.IsBlockedBy(director), Is.True);
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "duplicate request while leaving: true, no second load");
            yield return WaitUntil(() => !director.IsRestarting, 3f, "load failure");
            Assert.That(loaderCalls, Is.EqualTo(1), "one load attempt");
            Assert.That(restartFailed, Is.EqualTo(1));
            Assert.That(gate.IsBlocked, Is.False, "input restored");
            Assert.That(director.IsLoadRequested, Is.False);
            Assert.That(GameSessionState.OpeningSeen, Is.True, "session unchanged");
            ExpectLoadStartFailure();
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "retry allowed");
            yield return WaitUntil(() => !director.IsRestarting, 3f, "second failure");
            Assert.That(loaderCalls, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator RabbitHoleTransition_CancelledBeforeLoad_ByDisable_NoLoad_GateReleased_ReenableRetry()
        {
            var director = MakeDirector(Chapter0IntroPolicy.OpeningOncePerSession, false, null);
            yield return WaitUntil(() => director.HasGameplayStarted, 3f, "gameplay start");
            Assert.That(director.RequestRabbitHoleTransition(), Is.True);
            director.enabled = false; // 다음 프레임 로드 요청 전에 취소
            Assert.That(director.IsRestarting, Is.False);
            Assert.That(gate.IsBlocked, Is.False, "the director's block was released");
            yield return null;
            yield return null;
            Assert.That(loaderCalls, Is.Zero, "no load after cancel");
            Assert.That(director.RequestRabbitHoleTransition(), Is.False, "inactive director refuses");
            director.enabled = true;
            yield return null;
            ExpectLoadStartFailure();
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "re-enabled director accepts again");
            yield return WaitUntil(() => !director.IsRestarting, 3f, "failure");
            Assert.That(loaderCalls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RabbitHoleTransition_WhileRestarting_ReturnsTrue_NoLoad_RestartKeepsItsTarget()
        {
            var director = MakeDirector(Chapter0IntroPolicy.OpeningOncePerSession, false, null);
            director.ScenePathOverride = NotInBuild;
            yield return WaitUntil(() => director.HasGameplayStarted, 3f, "gameplay start");
            ExpectLoadStartFailure();
            Assert.That(director.RequestRestart(), Is.True);
            Assert.That(director.RequestRabbitHoleTransition(), Is.True, "already leaving");
            Assert.That(director.LeaveTargetPath, Is.EqualTo(NotInBuild), "the restart target is not replaced");
            Assert.That(restartStarted, Is.EqualTo(1));
            yield return WaitUntil(() => !director.IsRestarting, 3f, "restart failure");
            Assert.That(loaderCalls, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ 도입 정책·튜토리얼 완료 시작

        [UnityTest]
        public IEnumerator ArrivalPolicy_NotSeen_PlaysArrival_MarksArrivalSeenOnly_TutorialsDone()
        {
            GameSessionState.MarkOpeningSeen(); // 초원 오프닝은 이미 봤다(세션 유지)
            var arrival = MakeArrival(true);
            var director = MakeDirector(Chapter0IntroPolicy.ArrivalOncePerSession, true, arrival);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening), "arrival not seen yet");
            Assert.That(director.Progress.MoveTutorialDone && director.Progress.InteractTutorialDone, Is.True, "tutorials done from the start");
            Assert.That(fader.Alpha, Is.EqualTo(1f), "blacked out in Awake (before the first render)");
            yield return WaitUntil(() => director.HasGameplayStarted, 15f, "gameplay after arrival");
            Assert.That(arrival.Result, Is.EqualTo(Chapter0OpeningResult.Completed));
            Assert.That(GameSessionState.GiantRoomArrivalSeen, Is.True);
            Assert.That(GameSessionState.OpeningSeen, Is.True);
        }

        [UnityTest]
        public IEnumerator ArrivalPolicy_Seen_StartsDirect_NewGameResetsBoth()
        {
            GameSessionState.MarkGiantRoomArrivalSeen();
            var arrival = MakeArrival(true);
            var director = MakeDirector(Chapter0IntroPolicy.ArrivalOncePerSession, true, arrival);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Direct), "same-stage restart skips the arrival");
            Assert.That(fader.Alpha, Is.EqualTo(0f), "no blackout");
            yield return WaitUntil(() => director.HasGameplayStarted, 3f, "direct start");
            Assert.That(arrival.State, Is.EqualTo(Chapter0OpeningState.Idle));
            GameSessionState.MarkOpeningSeen();
            GameSessionState.StartNewGame();
            Assert.That(GameSessionState.GiantRoomArrivalSeen || GameSessionState.OpeningSeen, Is.False, "new game resets both records");
        }

        [UnityTest]
        public IEnumerator OpeningPolicy_Unchanged_ArrivalRecordIgnored()
        {
            GameSessionState.MarkGiantRoomArrivalSeen();
            var opening = MakeArrival(false);
            var director = MakeDirector(Chapter0IntroPolicy.OpeningOncePerSession, false, opening);
            Assert.That(director.StartMode, Is.EqualTo(Chapter0StartMode.Opening), "meadow looks at the opening record only");
            Assert.That(director.Progress.MoveTutorialDone || director.Progress.InteractTutorialDone, Is.False, "meadow tutorials not pre-completed");
            yield return WaitUntil(() => director.HasGameplayStarted, 15f, "gameplay after opening");
            Assert.That(GameSessionState.OpeningSeen, Is.True);
        }

        // ------------------------------------------------------------------ 도착 연출 순서

        [UnityTest]
        public IEnumerator Arrival_FadesInBeforeDialogue_DialogueOnClearScreen_LandingClipAtBegin()
        {
            var clip = AudioClip.Create("landing", 441, 1, 44100, false);
            extras.Add(clip);
            var sourceGo = new GameObject("Sfx");
            var source = sourceGo.AddComponent<AudioSource>();
            extras.Add(sourceGo);
            var arrival = MakeArrival(true, clip, source);
            var results = new List<Chapter0OpeningResult>();
            Assert.That(arrival.Prepare(), Is.True);
            Assert.That(fader.Alpha, Is.EqualTo(1f));
            Assert.That(arrival.Begin(results.Add), Is.True);
            Assert.That(arrival.LandingClipPlayed, Is.True, "landing sound slot fires at Begin");
            Assert.That(runner.IsPlaying, Is.False);
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.FadingIn, 2f, "fade-in first");
            Assert.That(runner.IsPlaying, Is.False, "no dialogue while fading in");
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.Dialogue, 3f, "dialogue after the fade-in");
            Assert.That(fader.Alpha, Is.EqualTo(0f), "dialogue plays on the game view");
            Assert.That(gate.IsBlockedBy(arrival), Is.True, "input still blocked during the arrival dialogue");
            Assert.That(runner.CurrentMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.Completed, 10f, "completion");
            CollectionAssert.AreEqual(new[] { Chapter0OpeningResult.Completed }, results);
            Assert.That(gate.IsBlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator Arrival_RecoveryDuringDialogue_EndsAbnormal_NoBlackLeft_OwnershipReleased()
        {
            var arrival = MakeArrival(true);
            var results = new List<Chapter0OpeningResult>();
            Assert.That(arrival.Prepare(), Is.True);
            Assert.That(arrival.Begin(results.Add), Is.True);
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.Dialogue, 3f, "dialogue");
            Assert.That(recovery.RequestRecovery(), Is.True, "external recovery ignores the suspend");
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.Completed, 10f, "abnormal end");
            Assert.That(arrival.Result, Is.EqualTo(Chapter0OpeningResult.Abnormal));
            yield return WaitUntil(() => !recovery.IsRecovering && fader.Alpha == 0f, 5f, "screen clear");
            Assert.That(gate.IsBlockedBy(arrival) || recovery.IsSuspendedBy(arrival), Is.False);
        }

        [UnityTest]
        public IEnumerator Arrival_DisabledDuringFadeIn_Aborts_NoDialogue_NoBlackLeft()
        {
            var arrival = MakeArrival(true);
            var results = new List<Chapter0OpeningResult>();
            Assert.That(arrival.Prepare(), Is.True);
            Assert.That(arrival.Begin(results.Add), Is.True);
            yield return WaitUntil(() => arrival.State == Chapter0OpeningState.FadingIn, 2f, "fade-in");
            arrival.enabled = false;
            Assert.That(arrival.State, Is.EqualTo(Chapter0OpeningState.Aborted));
            yield return null;
            Assert.That(results, Is.Empty, "no callback on abort");
            Assert.That(runner.IsPlaying, Is.False);
            Assert.That(fader.Alpha, Is.EqualTo(0f), "own fade released");
            Assert.That(gate.IsBlocked, Is.False);
        }
    }
}
#endif
