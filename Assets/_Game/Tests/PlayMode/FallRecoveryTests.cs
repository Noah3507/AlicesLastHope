#if UNITY_EDITOR
using System.Collections;
using System.Text.RegularExpressions;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 비정상 낙하 복구(DD-038, Q-012 임시 T-11)를 실제 Player·PlayerCameraRig 프리팹으로 검증한다. 바닥은 원점 200×200m 상자(윗면 y=0),
    /// 그 밖은 허공이다. 이동·복구는 실제 Update 순서로 돌고 프레임 시간은 1/60초로 고정한다.
    /// </summary>
    public sealed class FallRecoveryTests : LockOnFixture
    {
        GameplayInputGate gate;
        FallRecovery recovery;
        FallRecoverySettings settings;
        Transform spawn, hazard;
        GroundStepSmoother smoother;
        readonly object cutscene = new object();
        static readonly Vector3 Void = new(150f, 2f, 0f);
        static readonly Vector3 SpawnPos = new(0f, 0f, -5f);

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SetUpWorld();
            gate = player.AddComponent<GameplayInputGate>();
            reader.Gate = gate;
            smoother = player.GetComponent<GroundStepSmoother>();
            settings = ScriptableObject.CreateInstance<FallRecoverySettings>();
            extras.Add(settings);
            spawn = new GameObject("Spawn").transform;
            spawn.SetPositionAndRotation(SpawnPos, Quaternion.Euler(0f, 90f, 0f));
            hazard = new GameObject("Hazard").transform;
            hazard.position = new Vector3(30f, 0f, 30f);
            extras.Add(spawn.gameObject);
            extras.Add(hazard.gameObject);
            var go = new GameObject("FallRecovery");
            go.SetActive(false);
            recovery = go.AddComponent<FallRecovery>();
            recovery.Configure(pc, cam, spawn, settings);
            recovery.SetHazards(hazard);
            go.SetActive(true);
            extras.Add(go);
            finishedEvents = teleportedEvents = 0; // NUnit은 같은 픽스처 인스턴스를 테스트마다 재사용한다
            pc.ManualSimulation = false;
            Time.captureDeltaTime = 1f / 60f;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            TearDownWorld();
            yield return null;
        }

        static IEnumerator Frames60(float seconds)
        {
            int n = Mathf.RoundToInt(seconds * 60f);
            for (int i = 0; i < n; i++) yield return null;
        }

        IEnumerator StandAt(Vector3 feet, float yaw)
        {
            pc.Teleport(feet, yaw);
            pc.SetCommand(default);
            yield return Frames60(0.6f);
            Assert.That(pc.IsGrounded, Is.True);
        }

        IEnumerator WaitRecovered(int count, float timeout = 6f)
        {
            float t = 0f;
            while ((recovery.RecoveryCount < count || recovery.IsRecovering) && t < timeout) { t += 1f / 60f; yield return null; }
        }

        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator BelowKillHeight_RecoversToSafePosition_ResetsMotion_ReleasesLock()
        {
            yield return StandAt(new Vector3(2f, 0f, 1f), 30f);
            Assert.That(recovery.HasSafePosition, Is.True, "0.3s on walkable ground records a safe position");
            Assert.That(Vector3.Distance(recovery.SafePosition, new Vector3(2f, 0f, 1f)), Is.LessThan(0.05f));
            var target = MakeTarget("T", new Vector3(2f, 0f, 7f));
            cam.SnapBehind(0f);
            yield return Frames(3);
            lockOn.TryAcquire();
            Assert.That(lockOn.IsLocked, Is.True);

            pc.Teleport(Void, 0f);
            bool blockedDuringHold = false;
            float t = 0f;
            while (recovery.RecoveryCount < 1 && t < 5f) { t += 1f / 60f; yield return null; }
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            Measure($"kill height recovery after {t:F2}s, reason {recovery.LastReason}");
            Assert.That(recovery.LastReason, Is.EqualTo(FallRecoveryReason.BelowKillHeight));
            blockedDuringHold = gate.IsBlockedBy(recovery);
            Vector3 flat = player.transform.position - recovery.SafePosition; flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.05f), "back at the safe position");
            Assert.That(pc.HorizontalSpeed, Is.LessThan(0.01f), "horizontal velocity reset");
            Assert.That(pc.VerticalVelocity, Is.GreaterThan(-2f), "fall speed reset");
            Assert.That(smoother == null || Mathf.Approximately(smoother.Offset, 0f), Is.True, "GroundStepSmoother offset cleared");
            Assert.That(lockOn.IsLocked, Is.False, "existing lock released");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(pc.FacingYaw, recovery.SafeYaw)), Is.LessThan(1f), "facing restored to the recorded safe yaw");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, recovery.SafeYaw)), Is.LessThan(1f), "camera snapped behind the recovery yaw");
            Assert.That(blockedDuringHold, Is.True, "input blocked during the stabilize hold");
            yield return Frames60(0.3f);
            Assert.That(gate.IsBlocked, Is.False, "recovery releases its own block");
            Assert.That(recovery.IsRecovering, Is.False);
            Assert.That(pc.IsGrounded, Is.True);
            Object.Destroy(target.gameObject);
        }

        [UnityTest]
        public IEnumerator NormalJump_AndLedgeFall_NoRecovery()
        {
            var platform = Wall(new Vector3(10f, 2.5f, 0f), new Vector3(4f, 5f, 4f));
            yield return StandAt(new Vector3(10f, 5f, 0f), 90f);
            float maxFree = 0f;
            pc.SetCommand(new PlayerCommand { jumpPressed = true });
            for (int i = 0; i < 90; i++) { maxFree = Mathf.Max(maxFree, recovery.Monitor.FreeFallTimer); yield return null; }
            pc.SetCommand(new PlayerCommand { move = Vector3.right, sprint = true });
            for (int i = 0; i < 180; i++) { maxFree = Mathf.Max(maxFree, recovery.Monitor.FreeFallTimer); yield return null; }
            pc.SetCommand(default);
            yield return Frames60(0.5f);
            Measure($"jump + 5m ledge fall: max free fall {maxFree:F2}s, landed y {player.transform.position.y:F2}");
            Assert.That(player.transform.position.y, Is.LessThan(0.5f), "walked off the 5m ledge and landed on the ground");
            Assert.That(recovery.RecoveryCount, Is.Zero, "normal jump and fall never trigger recovery");
            Assert.That(maxFree, Is.LessThan(settings.freeFallRecoveryTime * 0.5f));
            Object.Destroy(platform);
        }

        [UnityTest]
        public IEnumerator SupportedInSteepCrease_NoRecovery_NotRecordedAsSafe()
        {
            yield return StandAt(Vector3.zero, 0f);
            Vector3 safeBefore = recovery.SafePosition;
            // 60° 가파른 판 두 장으로 만든 V자 틈(지면 아님). 꼭짓점 (40, 3, 0). 뿌리 사이 끼임과 같은 "받쳐짐" 상태를 만든다.
            Vector3 v = new Vector3(40f, 3f, 0f);
            var right = Wall(v + new Vector3(1.673f, 2.498f, 0f), new Vector3(6f, 0.4f, 6f));
            right.transform.rotation = Quaternion.Euler(0f, 0f, 60f);
            var left = Wall(v + new Vector3(-1.673f, 2.498f, 0f), new Vector3(6f, 0.4f, 6f));
            left.transform.rotation = Quaternion.Euler(0f, 0f, -60f);
            Physics.SyncTransforms();
            pc.Teleport(v + Vector3.up * 2f, 0f);
            int supported = 0, frames = 0;
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                if (i >= 60) { frames++; if (pc.HasSupport && !pc.IsGrounded) supported++; }
            }
            Measure($"steep crease: supported {supported}/{frames} frames, grounded {pc.IsGrounded}, y {player.transform.position.y:F2}, free fall {recovery.Monitor.FreeFallTimer:F2}");
            Assert.That(pc.IsGrounded, Is.False, "steep crease is not walkable ground");
            Assert.That(supported, Is.GreaterThan(frames / 2), "player rests supported in the crease");
            Assert.That(recovery.RecoveryCount, Is.Zero, "supported state never triggers recovery");
            Assert.That(recovery.SafePosition, Is.EqualTo(safeBefore), "supported-but-not-grounded is not recorded as safe");
        }

        [UnityTest]
        public IEnumerator BlockedSafePosition_FallsBackToSpawn()
        {
            yield return StandAt(new Vector3(3f, 0f, 3f), 0f);
            Assert.That(recovery.HasSafePosition, Is.True);
            pc.Teleport(Void, 0f);
            Wall(new Vector3(3f, 1f, 3f), new Vector3(1.5f, 2f, 1.5f)); // 기록된 안전 위치를 막는다
            yield return WaitRecovered(1);
            Assert.That(recovery.LastUsedSpawn, Is.True);
            Assert.That(recovery.LastFallbackReason, Does.Contain("blocked"));
            Vector3 flat = player.transform.position - SpawnPos; flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.05f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(pc.FacingYaw, 90f)), Is.LessThan(1f), "spawn yaw");
            Assert.That(recovery.HasSafePosition, Is.False, "blocked safe position is discarded");
        }

        [UnityTest]
        public IEnumerator SafeAndSpawnInvalid_FailsOnce_NoLoop()
        {
            Wall(SpawnPos + Vector3.up, new Vector3(1.5f, 2f, 1.5f)); // 스폰도 막힘
            recovery.ClearSafePosition();
            LogAssert.Expect(LogType.Error, new Regex("No usable recovery position"));
            pc.Teleport(Void, 0f);
            yield return Frames60(3f);
            Assert.That(recovery.HasFailed, Is.True);
            Assert.That(recovery.RecoveryCount, Is.Zero);
            Assert.That(gate.IsBlocked, Is.False, "failure does not leave input blocked");
            Measure("failure: " + recovery.LastFailure);
            yield return Frames60(2f); // 추가 오류가 나오면 LogAssert가 실패시킨다(반복 시도 없음)
        }

        [UnityTest]
        public IEnumerator OtherInputOwner_StaysBlockedAfterRecovery()
        {
            yield return StandAt(Vector3.zero, 0f);
            gate.Block(cutscene);
            pc.Teleport(Void, 0f);
            yield return WaitRecovered(1);
            yield return Frames60(0.3f);
            Assert.That(gate.IsBlockedBy(recovery), Is.False);
            Assert.That(gate.IsBlockedBy(cutscene), Is.True, "another system's block is kept");
            Assert.That(gate.IsBlocked, Is.True);
            gate.Unblock(cutscene);
        }

        [UnityTest]
        public IEnumerator Suspended_NoRecovery_ResumeDetectsAgain()
        {
            yield return StandAt(Vector3.zero, 0f);
            Vector3 safe = recovery.SafePosition;
            object token = new object(), token2 = new object();
            recovery.Suspend(token);
            recovery.Suspend(token2);
            pc.Teleport(Void, 0f);
            yield return Frames60(2.5f);
            Assert.That(player.transform.position.y, Is.LessThan(settings.killHeight));
            Assert.That(recovery.RecoveryCount, Is.Zero, "suspended (intended fall / cutscene)");
            Assert.That(recovery.SafePosition, Is.EqualTo(safe));
            recovery.Resume(token);
            yield return Frames60(0.5f);
            Assert.That(recovery.RecoveryCount, Is.Zero, "one resume does not cancel the other suspension");
            recovery.Resume(token2);
            yield return WaitRecovered(1, 1f);
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1), "detected again after the last resume");
        }

        [UnityTest]
        public IEnumerator Suspension_OwnerDestroyed_DoesNotStayPermanent()
        {
            yield return StandAt(Vector3.zero, 0f);
            var owner = new GameObject("IntendedFallOwner");
            recovery.Suspend(owner);
            Object.Destroy(owner);
            yield return null;
            pc.Teleport(Void, 0f);
            yield return WaitRecovered(1);
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Recovery_DoesNotTouchStageProgress()
        {
            var flow = new GameObject("Director");
            extras.Add(flow);
            var director = flow.AddComponent<Chapter0Director>();
            director.SetInputGate(gate);
            director.Progress.MarkMoveTutorialDone();
            director.Progress.MarkForestLineDone();
            director.Progress.SetObjective(Chapter0ObjectiveIds.ChaseRabbit);
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            var before = director.Progress;
            yield return StandAt(Vector3.zero, 0f);
            pc.Teleport(Void, 0f);
            yield return WaitRecovered(1);
            Assert.That(director.Progress, Is.SameAs(before));
            Assert.That(before.MoveTutorialDone && before.ForestLineDone && !before.RabbitHoleEntered, Is.True);
            Assert.That(before.CurrentObjectiveId, Is.EqualTo(Chapter0ObjectiveIds.ChaseRabbit));
            Assert.That(GameSessionState.OpeningSeen, Is.True);
        }

        [UnityTest]
        public IEnumerator RepeatedRecovery_SwitchesToSpawn_ThenFails()
        {
            settings.repeatWindow = 60f;
            yield return StandAt(new Vector3(4f, 0f, 4f), 0f);
            var used = new System.Collections.Generic.List<string>();
            for (int i = 1; i <= 4; i++)
            {
                pc.Teleport(Void, 0f);
                yield return WaitRecovered(i);
                used.Add(recovery.LastUsedSpawn ? "spawn" : "safe");
            }
            Measure("repeat sequence: " + string.Join(", ", used));
            Assert.That(used, Is.EqualTo(new[] { "safe", "safe", "spawn", "spawn" }));
            LogAssert.Expect(LogType.Error, new Regex("No usable recovery position"));
            pc.Teleport(Void, 0f);
            yield return Frames60(3f);
            Assert.That(recovery.HasFailed, Is.True, "spawn repeating too -> clear failure state, no infinite loop");
            Assert.That(recovery.RecoveryCount, Is.EqualTo(4));
        }

        // ------------------------------------------------------------------ 비활성화 중 취소(교차 검토 1-1)

        /// <summary>BeforeTeleport를 외부에서 풀 때까지 기다리는 테스트용 연출.</summary>
        sealed class HoldTransition : IFallRecoveryTransition
        {
            public bool ReleaseBefore;
            public int BeforeCalls, AfterCalls;
            public IEnumerator BeforeTeleport(FallRecoveryReason reason)
            {
                BeforeCalls++;
                while (!ReleaseBefore) yield return null;
            }
            public IEnumerator AfterTeleport() { AfterCalls++; yield break; }
        }

        int finishedEvents, teleportedEvents;
        void CountFinished() => finishedEvents++;
        void CountTeleported(Vector3 _) => teleportedEvents++;

        [UnityTest]
        public IEnumerator DisabledWhileWaitingBeforeTeleport_CancelsRecovery_NoResumeOnEnable()
        {
            yield return StandAt(new Vector3(3f, 0f, 3f), 0f);
            var transition = new HoldTransition();
            recovery.SetTransition(transition);
            recovery.RecoveryFinished += CountFinished;
            recovery.RecoveryTeleported += CountTeleported;
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return Frames(3);
            Assert.That(transition.BeforeCalls, Is.EqualTo(1));
            Assert.That(gate.IsBlockedBy(recovery), Is.True, "recovery blocks input while the transition runs");
            Vector3 before = player.transform.position;

            recovery.enabled = false;
            Assert.That(recovery.IsRecovering, Is.False, "disable cancels the pending recovery");
            Assert.That(gate.IsBlocked, Is.False, "the recovery's own block is released");
            transition.ReleaseBefore = true; // 취소된 루틴이 남아 있다면 여기서 순간 이동하게 된다
            yield return Frames(10);
            Assert.That(recovery.RecoveryCount, Is.Zero, "no count after cancel");
            Assert.That(teleportedEvents, Is.Zero, "no teleport after cancel");
            Assert.That(finishedEvents, Is.Zero, "no RecoveryFinished after cancel");
            Assert.That(Vector3.Distance(player.transform.position, before), Is.LessThan(0.05f));

            recovery.enabled = true;
            yield return Frames(10);
            Assert.That(transition.BeforeCalls, Is.EqualTo(1), "old routine does not restart on enable");
            Assert.That(recovery.IsRecovering, Is.False);
            Assert.That(recovery.RecoveryCount, Is.Zero);
            Assert.That(gate.IsBlocked, Is.False);

            // 다시 켠 뒤에는 새 복구가 정상 동작한다.
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return WaitRecovered(1);
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1));
            Assert.That(finishedEvents, Is.EqualTo(1));
            Assert.That(gate.IsBlocked, Is.False);
            recovery.RecoveryFinished -= CountFinished;
            recovery.RecoveryTeleported -= CountTeleported;
        }

        [UnityTest]
        public IEnumerator DisabledDuringPostTeleportHold_KeepsTeleport_NoFinish()
        {
            settings.postRecoveryInputHold = 0.5f;
            yield return StandAt(new Vector3(3f, 0f, 3f), 0f);
            recovery.RecoveryFinished += CountFinished;
            recovery.RecoveryTeleported += CountTeleported;
            pc.Teleport(Void, 0f);
            float t = 0f;
            while (recovery.RecoveryCount < 1 && t < 5f) { t += 1f / 60f; yield return null; }
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1), "teleported");
            Assert.That(recovery.IsRecovering, Is.True, "still in the post-teleport hold");
            Assert.That(gate.IsBlockedBy(recovery), Is.True);
            Vector3 recovered = player.transform.position;

            recovery.enabled = false;
            Assert.That(gate.IsBlocked, Is.False, "hold block released on disable");
            yield return Frames60(1f);
            Assert.That(finishedEvents, Is.Zero, "no RecoveryFinished after cancel");
            Assert.That(recovery.RecoveryCount, Is.EqualTo(1), "earlier teleport is kept, nothing more counted");
            // 복구 위치는 바닥 위 teleportLift(0.05m)라 그 뒤 착지로 높이만 조금 내려간다. 수평 위치와 순간 이동 이벤트 수로 판정한다.
            Vector3 flat = player.transform.position - recovered; flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.05f), "no second teleport (horizontal)");
            Assert.That(teleportedEvents, Is.EqualTo(1), "no second teleport event");
            recovery.enabled = true;
            yield return Frames60(1f);
            Assert.That(finishedEvents, Is.Zero, "old routine does not resume on enable");
            Assert.That(teleportedEvents, Is.EqualTo(1));
            Assert.That(recovery.IsRecovering, Is.False);
            recovery.RecoveryFinished -= CountFinished;
            recovery.RecoveryTeleported -= CountTeleported;
        }

        [UnityTest]
        public IEnumerator DisabledDuringRecovery_OtherOwnerBlockKept()
        {
            yield return StandAt(new Vector3(3f, 0f, 3f), 0f);
            var transition = new HoldTransition();
            recovery.SetTransition(transition);
            gate.Block(cutscene);
            Assert.That(recovery.RequestRecovery(), Is.True);
            yield return Frames(2);
            Assert.That(gate.OwnerCount, Is.EqualTo(2));
            recovery.enabled = false;
            Assert.That(gate.IsBlockedBy(recovery), Is.False, "only the recovery's block is released");
            Assert.That(gate.IsBlockedBy(cutscene), Is.True, "another system's block is kept");
            Assert.That(gate.IsBlocked, Is.True);
            transition.ReleaseBefore = true;
            yield return Frames(5);
            Assert.That(gate.IsBlockedBy(cutscene), Is.True);
            Assert.That(recovery.RecoveryCount, Is.Zero);
            gate.Unblock(cutscene);
            Assert.That(gate.IsBlocked, Is.False);
        }
    }
}
#endif
