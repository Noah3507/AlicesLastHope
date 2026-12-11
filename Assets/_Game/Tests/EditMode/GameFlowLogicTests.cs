using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>챕터 0 1단계 게임 진행 기반의 순수 로직: 소유자 목록, 입력 제한 게이트, 점프 억제, 진행·세션 상태, 낙하 복구 판정.</summary>
    public sealed class GameFlowLogicTests
    {
        // ------------------------------------------------------------------ OwnerSet

        [Test]
        public void OwnerSet_SingleAndNested_ActiveUntilLastRemoved_AnyOrder()
        {
            var set = new OwnerSet();
            object a = new object(), b = new object();
            Assert.That(set.IsActive, Is.False);
            Assert.That(set.Add(a), Is.True);
            Assert.That(set.Add(b), Is.True);
            Assert.That(set.Remove(a), Is.True);
            Assert.That(set.IsActive, Is.True, "b still holds it");
            Assert.That(set.Remove(b), Is.True);
            Assert.That(set.IsActive, Is.False);

            set.Add(a); set.Add(b);
            set.Remove(b);
            Assert.That(set.IsActive, Is.True, "reverse order");
            set.Remove(a);
            Assert.That(set.IsActive, Is.False);
        }

        [Test]
        public void OwnerSet_DuplicateAdd_UnregisteredRemove_Null()
        {
            var set = new OwnerSet();
            object a = new object();
            Assert.That(set.Add(a), Is.True);
            Assert.That(set.Add(a), Is.False, "same owner registers once");
            Assert.That(set.Count, Is.EqualTo(1));
            Assert.That(set.Remove(new object()), Is.False, "unregistered owner is ignored");
            Assert.That(set.Remove(null), Is.False);
            Assert.That(set.Add(null), Is.False, "null owner is rejected");
            Assert.That(set.Remove(a), Is.True, "one remove releases a duplicated add");
            Assert.That(set.IsActive, Is.False);
        }

        [Test]
        public void OwnerSet_DestroyedUnityOwner_RejectedAndPruned()
        {
            var set = new OwnerSet();
            var dead = ScriptableObject.CreateInstance<FallRecoverySettings>();
            Object.DestroyImmediate(dead);
            Assert.That(set.Add(dead), Is.False, "already destroyed owner is rejected");

            var owner = ScriptableObject.CreateInstance<FallRecoverySettings>();
            var keep = new object();
            set.Add(owner); set.Add(keep);
            Object.DestroyImmediate(owner);
            Assert.That(set.PruneDestroyed(), Is.EqualTo(1));
            Assert.That(set.Count, Is.EqualTo(1));
            Assert.That(set.Contains(keep), Is.True);
        }

        // ------------------------------------------------------------------ GameplayInputGate

        GameObject gateObject;
        GameplayInputGate gate;
        int started, released;

        [SetUp]
        public void SetUp()
        {
            gateObject = new GameObject("GateTest");
            gate = gateObject.AddComponent<GameplayInputGate>();
            started = released = 0;
            gate.BlockStarted += () => started++;
            gate.Released += () => released++;
            GameSessionState.StartNewGame();
        }

        [TearDown]
        public void TearDown()
        {
            if (gateObject != null) Object.DestroyImmediate(gateObject);
        }

        [Test]
        public void Gate_NestedOwners_EventsOnFirstBlockAndLastRelease()
        {
            object dialogue = new object(), recovery = new object();
            Assert.That(gate.Block(dialogue), Is.True);
            Assert.That(gate.Block(recovery), Is.True);
            Assert.That(gate.Block(dialogue), Is.False, "duplicate");
            Assert.That(started, Is.EqualTo(1));
            Assert.That(gate.OwnerCount, Is.EqualTo(2));

            Assert.That(gate.Unblock(dialogue), Is.True);
            Assert.That(gate.IsBlocked, Is.True, "partial release keeps the block");
            Assert.That(released, Is.Zero);
            Assert.That(gate.Unblock(new object()), Is.False, "unregistered");
            Assert.That(gate.Unblock(recovery), Is.True);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(released, Is.EqualTo(1));
            Assert.That(gate.Unblock(recovery), Is.False, "second unblock does nothing");
            Assert.That(released, Is.EqualTo(1));
        }

        [Test]
        public void Gate_NullOrDestroyedOwner_Ignored()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Block ignored"));
            Assert.That(gate.Block(null), Is.False);
            var dead = new GameObject("dead");
            Object.DestroyImmediate(dead);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Block ignored"));
            Assert.That(gate.Block(dead), Is.False);
            Assert.That(gate.IsBlocked, Is.False);
            Assert.That(started, Is.Zero);
        }

        [Test]
        public void Gate_DestroyedLastOwner_ReleasesLikeNormalUnblock()
        {
            var owner = new GameObject("CutsceneOwner");
            var other = new GameObject("OtherOwner");
            gate.Block(owner);
            gate.Block(other);
            Object.DestroyImmediate(owner);
            Assert.That(gate.IsBlocked, Is.True, "other owner remains");
            Assert.That(gate.OwnerCount, Is.EqualTo(1));
            Object.DestroyImmediate(other);
            Assert.That(gate.IsBlocked, Is.False, "destroyed owners never leave a permanent block");
            Assert.That(released, Is.EqualTo(1), "same Released event as a normal last unblock");
        }

        [Test]
        public void Gate_SameComponentDifferentReasons_UseSeparateTokens()
        {
            object cutsceneReason = new object(), transitionReason = new object();
            gate.Block(cutsceneReason);
            gate.Block(transitionReason);
            gate.Unblock(cutsceneReason);
            Assert.That(gate.IsBlocked, Is.True);
            gate.Unblock(transitionReason);
            Assert.That(gate.IsBlocked, Is.False);
        }

        [Test]
        public void Gate_Destroyed_ClearsState()
        {
            gate.Block(new object());
            Object.DestroyImmediate(gateObject);
            var fresh = new GameObject("GateTest2").AddComponent<GameplayInputGate>();
            Assert.That(fresh.IsBlocked, Is.False, "a new scene's gate starts unblocked");
            Object.DestroyImmediate(fresh.gameObject);
        }

        // ------------------------------------------------------------------ JumpReleaseGuard

        [Test]
        public void JumpGuard_Unarmed_PassesNewPressOnly()
        {
            var g = new JumpReleaseGuard();
            Assert.That(g.Filter(pressed: true, pressedThisFrame: true), Is.True);
            Assert.That(g.Filter(pressed: true, pressedThisFrame: false), Is.False, "holding is not a new press (DD-008)");
        }

        [Test]
        public void JumpGuard_ReleaseFramePress_Ignored()
        {
            var g = new JumpReleaseGuard();
            g.Arm();
            Assert.That(g.Filter(true, true), Is.False, "press on the release frame");
            Assert.That(g.Filter(false, false), Is.False);
            Assert.That(g.Armed, Is.False);
            Assert.That(g.Filter(true, true), Is.True, "fresh press after letting go");
        }

        [Test]
        public void JumpGuard_TapWithinOneFrame_Ignored()
        {
            var g = new JumpReleaseGuard();
            g.Arm();
            Assert.That(g.Filter(pressed: false, pressedThisFrame: true), Is.False, "pressed and released in the same frame");
            Assert.That(g.Armed, Is.True);
            Assert.That(g.Filter(false, false), Is.False);
            Assert.That(g.Armed, Is.False);
        }

        [Test]
        public void JumpGuard_HeldAcrossRelease_WaitsForLetGo()
        {
            var g = new JumpReleaseGuard();
            g.Arm();
            for (int i = 0; i < 30; i++) Assert.That(g.Filter(true, false), Is.False, "still holding");
            Assert.That(g.Armed, Is.True);
            Assert.That(g.Filter(false, false), Is.False);
            Assert.That(g.Filter(true, true), Is.True);
        }

        // ------------------------------------------------------------------ Progress / session

        [Test]
        public void Progress_InitialState_AllFalseNoObjective()
        {
            var p = new Chapter0MeadowProgress();
            Assert.That(p.MoveTutorialDone || p.ForestLineDone || p.RabbitHoleEntered, Is.False);
            Assert.That(p.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
        }

        [Test]
        public void Progress_NewInstanceForRestart_ClearsEverything_SessionKeepsOpening()
        {
            var p = new Chapter0MeadowProgress();
            p.MarkMoveTutorialDone(); p.MarkForestLineDone(); p.MarkRabbitHoleEntered(); p.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            GameSessionState.MarkOpeningSeen();
            var restarted = new Chapter0MeadowProgress();
            Assert.That(restarted.MoveTutorialDone || restarted.ForestLineDone || restarted.RabbitHoleEntered, Is.False);
            Assert.That(restarted.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
            Assert.That(GameSessionState.OpeningSeen, Is.True, "stage restart keeps the session's opening flag");
            p.SetObjective(null);
            Assert.That(p.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.None));
        }

        [Test]
        public void Session_StartNewGame_ResetsOpening()
        {
            GameSessionState.MarkOpeningSeen();
            int serial = GameSessionState.SessionSerial;
            GameSessionState.StartNewGame();
            Assert.That(GameSessionState.OpeningSeen, Is.False);
            Assert.That(GameSessionState.SessionSerial, Is.EqualTo(serial + 1));
        }

        // ------------------------------------------------------------------ Fall recovery decisions

        static FallRecoverySettings Settings()
        {
            var s = ScriptableObject.CreateInstance<FallRecoverySettings>();
            s.hideFlags = HideFlags.DontSave;
            return s;
        }

        static readonly float[] FrameTimes = { 1f / 30f, 1f / 60f, 1f / 144f };

        [Test]
        public void Monitor_StableGround_RequiresContinuousWalkableGround([ValueSource(nameof(FrameTimes))] float dt)
        {
            var s = Settings();
            var m = new FallRecoveryMonitor();
            float t = 0f;
            while (t < 0.25f) { m.Tick(s, dt, 0f, true, true, false); t += dt; }
            Assert.That(m.IsStableGround(s), Is.False, "0.25s < 0.3s");
            m.Tick(s, dt, 0f, false, true, false); // 한 프레임 지면을 잃음(받쳐짐만 있음)
            Assert.That(m.StableGroundTimer, Is.Zero, "supported-but-not-grounded resets the timer");
            t = 0f;
            while (t < 0.31f) { m.Tick(s, dt, 0f, true, true, false); t += dt; }
            Assert.That(m.IsStableGround(s), Is.True);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Monitor_KillHeight_And_FreeFall([ValueSource(nameof(FrameTimes))] float dt)
        {
            var s = Settings();
            var m = new FallRecoveryMonitor();
            Assert.That(m.Tick(s, dt, -9.9f, false, false, false), Is.EqualTo(FallRecoveryReason.None));
            Assert.That(m.Tick(s, dt, -10.1f, false, false, false), Is.EqualTo(FallRecoveryReason.BelowKillHeight));

            m.ResetTimers();
            float t = 0f;
            var reason = FallRecoveryReason.None;
            while (reason == FallRecoveryReason.None && t < 10f) { reason = m.Tick(s, dt, 50f, false, false, false); t += dt; }
            Assert.That(reason, Is.EqualTo(FallRecoveryReason.FreeFallTimeout));
            Assert.That(t, Is.EqualTo(4f).Within(dt + 1e-4f), "frame-rate independent 4s");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Monitor_SlidingOrSupported_NotCountedAsFreeFall()
        {
            var s = Settings();
            var m = new FallRecoveryMonitor();
            for (int i = 0; i < 600; i++) // 10초 동안 지면은 아니지만 면에 닿아 있음(경사 미끄러짐, 뿌리 사이)
                Assert.That(m.Tick(s, 1f / 60f, 1f, false, true, false), Is.EqualTo(FallRecoveryReason.None));
            Assert.That(m.FreeFallTimer, Is.Zero);
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Monitor_Hitch_SingleLongFrameCountsRealTime()
        {
            var s = Settings();
            var m = new FallRecoveryMonitor();
            float t = 0f;
            while (t < 3.85f) { m.Tick(s, 1f / 60f, 50f, false, false, false); t += 1f / 60f; }
            Assert.That(m.Tick(s, 0.1f, 50f, false, false, false), Is.EqualTo(FallRecoveryReason.None).Or.EqualTo(FallRecoveryReason.FreeFallTimeout));
            Assert.That(m.FreeFallTimer, Is.EqualTo(t + 0.1f).Within(1e-3f), "0.1s hitch adds 0.1s, no more");
            Object.DestroyImmediate(s);
        }

        [Test]
        public void Monitor_Suspended_NoDecision_TimersRestartAfterResume()
        {
            var s = Settings();
            var m = new FallRecoveryMonitor();
            for (int i = 0; i < 600; i++)
                Assert.That(m.Tick(s, 1f / 60f, -50f, false, false, true), Is.EqualTo(FallRecoveryReason.None), "suspended: no recovery even below kill height");
            Assert.That(m.FreeFallTimer, Is.Zero, "no air time accumulates while suspended");
            s.killHeight = -1000f;
            Assert.That(m.Tick(s, 1f / 60f, -50f, false, false, false), Is.EqualTo(FallRecoveryReason.None), "resume does not recover from stale air time");
            Assert.That(m.FreeFallTimer, Is.EqualTo(1f / 60f).Within(1e-5f));
            Object.DestroyImmediate(s);
        }

        [Test]
        public void History_CountsRecentSamePoint()
        {
            var h = new RecoveryHistory();
            var a = new Vector3(1f, 0f, 1f);
            h.Record(a, 0f);
            h.Record(a + Vector3.right * 0.2f, 1f);
            h.Record(new Vector3(10f, 0f, 0f), 1.5f);
            Assert.That(h.CountRecent(a, 2f, 5f, 0.5f), Is.EqualTo(2));
            Assert.That(h.CountRecent(a, 6f, 5f, 0.5f), Is.EqualTo(1), "older than the window drops out");
            for (int i = 0; i < 20; i++) h.Record(a, 2f + i * 0.01f);
            Assert.That(h.CountRecent(a, 2.5f, 5f, 0.5f), Is.EqualTo(8), "ring buffer keeps the last 8");
            h.Clear();
            Assert.That(h.CountRecent(a, 2.5f, 5f, 0.5f), Is.Zero);
        }
    }
}
