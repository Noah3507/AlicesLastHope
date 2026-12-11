using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.LockOn;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>락온 대상 선택·전환·자동 해제·즉시 해제와 가운데 버튼·휠 입력 경로(DD-022).</summary>
    public sealed class LockOnTargetingTests : LockOnFixture
    {
        readonly List<string> events = new();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SetUpWorld();
            events.Clear();
            lockOn.LockAcquired += t => events.Add("acquired:" + t.name);
            lockOn.TargetChanged += (a, b) => events.Add("changed:" + b.name);
            lockOn.LockReleased += (t, r) => events.Add("released:" + r);
        }

        [TearDown]
        public void TearDown() => TearDownWorld();

        // ---------------------------------------------------------------- selection

        [UnityTest]
        public IEnumerator MiddleButton_LocksTargetClosestToScreenCenter()
        {
            MakeTarget("L", new Vector3(-3f, 0f, 6f));
            var center = MakeTarget("C", new Vector3(0.6f, 0f, 7f));
            MakeTarget("R", new Vector3(3.5f, 0f, 6f));
            yield return Frames();
            bool recenter = reader.ProcessLockOnInput(true, 0, true);
            Assert.That(recenter, Is.False, "middle button used by lock-on, no recenter");
            Assert.That(lockOn.CurrentTarget, Is.SameAs(center));
            Assert.That(events, Is.EqualTo(new[] { "acquired:C" }));
            Assert.That(cam.IsRecentering, Is.False);
        }

        [UnityTest]
        public IEnumerator MiddleButton_NoTarget_PassesToRecenter_LockedReleases()
        {
            yield return Frames();
            Assert.That(reader.ProcessLockOnInput(true, 0, true), Is.True, "no candidate -> recenter");
            Assert.That(lockOn.IsLocked, Is.False);
            var t = MakeTarget("T", new Vector3(0f, 0f, 5f));
            yield return Frames();
            Assert.That(reader.ProcessLockOnInput(true, 0, true), Is.False);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(t));
            Assert.That(reader.ProcessLockOnInput(true, 0, true), Is.False, "release does not recenter");
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.Manual));
            Assert.That(events, Is.EqualTo(new[] { "acquired:T", "released:Manual" }), "one action per press");
        }

        [UnityTest]
        public IEnumerator InitialLock_RespectsTenMeterLimit()
        {
            var far = MakeTarget("Far", new Vector3(0f, 0f, 10.5f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.False, "10.5 m is beyond 10 m");
            var near = MakeTarget("Near", new Vector3(1.5f, 0f, Mathf.Sqrt(9.5f * 9.5f - 2.25f)));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(near));
            Assert.That(far.IsTargetable, Is.True);
        }

        [UnityTest]
        public IEnumerator InitialLock_IgnoresBehindCameraAndOffscreen()
        {
            MakeTarget("Behind", new Vector3(0f, 0f, -6.5f));
            MakeTarget("Side", new Vector3(8f, 0f, -1f));
            yield return Frames();
            Assert.That(unityCamera.WorldToViewportPoint(new Vector3(0f, 1f, -6.5f)).z, Is.LessThan(0f), "behind camera");
            Assert.That(lockOn.TryAcquire(), Is.False);
        }

        [UnityTest]
        public IEnumerator InitialLock_WallBlocks_SelfAndTargetCollidersDoNot()
        {
            Wall(new Vector3(0f, 1.5f, 3f), new Vector3(3f, 3f, 0.3f));
            MakeTarget("Hidden", new Vector3(0f, 0f, 6f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.False, "occluded target is not a candidate");
            var boss = MakeBoss(new Vector3(6f, 0f, 9f)); // 큰 자기 콜라이더가 기준점을 감싼다
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True, "own collider and player collider do not occlude");
            Assert.That(lockOn.CurrentTarget, Is.SameAs(boss));
        }

        [UnityTest]
        public IEnumerator InitialLock_OtherEnemyDoesNotOcclude()
        {
            var front = MakeTarget("Front", new Vector3(0f, 0f, 3f));
            var back = MakeTarget("Back", new Vector3(0f, 0f, 7f));
            front.SetTargetable(false);
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(back));
        }

        [UnityTest]
        public IEnumerator Visibility_UsesAliceChest_NotCamera()
        {
            // 낮은 벽: 앨리스 가슴(1.0m)은 막히고 카메라(약 2m)는 보인다 -> 락온 불가
            Wall(new Vector3(0f, 0.65f, 2.5f), new Vector3(2f, 1.3f, 0.3f));
            var t = MakeTarget("T", new Vector3(0f, 0f, 7f));
            yield return Frames();
            Assert.That(Physics.Linecast(unityCamera.transform.position, t.TargetPosition, out var hit) && hit.collider.transform.parent != t.transform,
                Is.False, "camera sees the target");
            Assert.That(lockOn.TryAcquire(), Is.False, "camera sees, Alice occluded -> not lockable");
            Measure("camera sees / Alice occluded -> not lockable");
        }

        [UnityTest]
        public IEnumerator Visibility_AliceSeesCameraOccluded_IsLockable()
        {
            // 머리 위 판: 앨리스 가슴 높이 시선은 통과, 카메라 시선은 막힌다 -> 락온 가능
            var slab = Wall(new Vector3(0f, 1.9f, 1.5f), new Vector3(2.5f, 1.2f, 0.6f));
            var t = MakeTarget("T", new Vector3(0f, 0f, 7f));
            yield return Frames();
            bool camBlocked = Physics.Linecast(unityCamera.transform.position, t.TargetPosition, out var hit) && hit.collider.gameObject == slab;
            Assert.That(camBlocked, Is.True, "camera line is blocked by the slab");
            Assert.That(lockOn.TryAcquire(), Is.True, "Alice sees -> lockable even if camera is occluded");
            Measure("Alice sees / camera occluded -> lockable");
        }

        // ---------------------------------------------------------------- switching

        [UnityTest]
        public IEnumerator Wheel_SwitchesRightAndLeft_NoWrap_ResetsTimers()
        {
            var row = new LockOnTarget[5];
            for (int i = 0; i < 5; i++) row[i] = MakeTarget("E" + i, new Vector3(-4f + 2f * i, 0f, 7f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(row[2]));
            lockOn.ManualTick = true;
            reader.ProcessLockOnInput(false, +1, true);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(row[3]), "wheel up = right");
            reader.ProcessLockOnInput(false, +1, true);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(row[4]));
            reader.ProcessLockOnInput(false, +1, true);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(row[4]), "no candidate on the right -> keep, no wrap");
            reader.ProcessLockOnInput(false, -1, true);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(row[3]), "wheel down = left");
            Assert.That(lockOn.DistanceTimer, Is.Zero);
            Assert.That(lockOn.OcclusionTimer, Is.Zero);
            Assert.That(events, Is.EqualTo(new[] { "acquired:E2", "changed:E3", "changed:E4", "changed:E3" }));
        }

        [UnityTest]
        public IEnumerator Wheel_MiddleButtonWinsInSameFrame_AndWheelNeedsLock()
        {
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            MakeTarget("B", new Vector3(2.5f, 0f, 6f));
            yield return Frames();
            reader.ProcessLockOnInput(false, +1, true);
            Assert.That(lockOn.IsLocked, Is.False, "wheel does nothing when not locked");
            reader.ProcessLockOnInput(true, +1, true);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a), "middle acquires, wheel ignored this frame");
            Assert.That(events, Is.EqualTo(new[] { "acquired:A" }));
        }

        [UnityTest]
        public IEnumerator Wheel_SwitchSkipsOccludedAndFarCandidates()
        {
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            MakeTarget("FarRight", new Vector3(3f, 0f, 11f));
            MakeTarget("HiddenRight", new Vector3(1.5f, 0f, 6f));
            Wall(new Vector3(1.2f, 1.5f, 4.5f), new Vector3(0.6f, 3f, 0.3f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a));
            Assert.That(lockOn.TrySwitch(+1), Is.False);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a));
        }

#if UNITY_EDITOR // InputFixtureActions(GameplayInputGateTests.cs)와 같은 Editor 전용 격리
        /// <summary>
        /// 실제 Player/RecenterCamera·Player/SwitchTarget 액션을 거치는 가운데 버튼·휠 경로.
        /// 실제 장치와 OS 포커스에서 격리한다(기술 부채 B): Editor가 포커스를 잃으면 기본 설정에서는 새 장치가 비활성화되고
        /// 마우스 이벤트가 Editor 갱신으로 가서 락온이 입력을 받지 못했다. GameplayInputGateTests와 같은 방식으로
        /// InputTestFixture 가상 마우스를 쓰고, 이 테스트 동안에만 포커스와 무관하게 모든 입력을 Game View로 보낸다.
        /// 실패·예외 경로에서도 finally에서 Fixture와 전역 actions·설정을 되돌린다.
        /// </summary>
        [UnityTest]
        public IEnumerator RealInputActions_MiddleButtonAndWheel_DriveLockOn()
        {
            var input = new InputTestFixture();
            bool fixtureActive = false;
            InputFixtureActions.Remember(); // Fixture 이전의 전역 actions와 InputSystem.settings 값
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                var mouse = InputSystem.AddDevice<Mouse>("LockOnTestMouse");
                InputFixtureActions.Ensure(); // 전역 actions를 다시 켜 가상 마우스에 바인딩한다

                var center = MakeTarget("C", new Vector3(0f, 0f, 6f));
                var right = MakeTarget("R", new Vector3(2.5f, 0f, 6f));
                reader.InputAllowedOverride = true;
                reader.enabled = true;
                yield return Frames();

                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Middle, true));
                yield return null;
                Assert.That(lockOn.CurrentTarget, Is.SameAs(center), "middle button via Player/RecenterCamera acquires");
                Assert.That(reader.RecenterPressed, Is.False, "consumed by lock-on");
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;

                InputSystem.QueueStateEvent(mouse, new MouseState { scroll = new Vector2(0f, 120f) });
                yield return null;
                Assert.That(reader.SwitchDirection, Is.EqualTo(1));
                Assert.That(lockOn.CurrentTarget, Is.SameAs(right), "wheel up via Player/SwitchTarget switches right");
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { scroll = new Vector2(0f, -120f) });
                yield return null;
                Assert.That(reader.SwitchDirection, Is.EqualTo(-1));
                Assert.That(lockOn.CurrentTarget, Is.SameAs(center), "wheel down switches left");
                Assert.That(events, Is.EqualTo(new[] { "acquired:C", "changed:R", "changed:C" }), "one switch per notch");
            }
            finally
            {
                reader.enabled = false;
                reader.InputAllowedOverride = null;
                try
                {
                    // 가상 장치 제거와 실제 장치·Input System 상태 복원
                    if (fixtureActive) input.TearDown();
                }
                finally
                {
                    InputFixtureActions.Restore(); // input.TearDown()이 예외를 던져도 전역 actions·설정을 되돌린다
                }
            }
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, "Input System global state restored after the test: " + problem);
        }
#endif

        [UnityTest]
        public IEnumerator InputNotAllowed_KeepsLock_BlocksNewInput()
        {
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            MakeTarget("B", new Vector3(2.5f, 0f, 6f));
            yield return Frames();
            Assert.That(reader.ProcessLockOnInput(true, 0, false), Is.True, "not allowed + not locked: recenter as before");
            Assert.That(lockOn.IsLocked, Is.False);
            lockOn.TryAcquire();
            Assert.That(reader.ProcessLockOnInput(true, +1, false), Is.False, "middle consumed without effect");
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a), "lock kept, no switch");
        }

        // ---------------------------------------------------------------- auto release

        [UnityTest]
        public IEnumerator DistanceRelease_After3sBeyond15m_ResetsWhenBack()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 8f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            lockOn.ManualTick = true;
            t.transform.position = new Vector3(0f, 0f, 16f);
            Physics.SyncTransforms();
            for (int i = 0; i < 29; i++) lockOn.Tick(0.1f);
            t.transform.position = new Vector3(0f, 0f, 14f);
            Physics.SyncTransforms();
            lockOn.Tick(0.1f);
            Assert.That(lockOn.DistanceTimer, Is.Zero, "back under 15 m resets");
            t.transform.position = new Vector3(0f, 0f, 16f);
            Physics.SyncTransforms();
            for (int i = 0; i < 30; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.IsLocked, Is.True, "exactly 3 s beyond is not a release");
            lockOn.Tick(0.1f);
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.Distance));
            Assert.That(lockOn.IsLocked, Is.False, "no auto-switch");
        }

        [UnityTest]
        public IEnumerator OcclusionRelease_After2s_ResetsWhenVisible_IndependentOfDistance()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 7f));
            MakeTarget("Other", new Vector3(2f, 0f, 6f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            lockOn.ManualTick = true;
            var wall = Wall(new Vector3(0f, 1.5f, 4f), new Vector3(3f, 3f, 0.3f));
            for (int i = 0; i < 15; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.OcclusionTimer, Is.EqualTo(1.5f).Within(1e-3f));
            Assert.That(lockOn.DistanceTimer, Is.Zero, "distance timer untouched");
            wall.SetActive(false);
            lockOn.Tick(0.1f);
            Assert.That(lockOn.OcclusionTimer, Is.Zero, "visible again resets");
            wall.SetActive(true);
            for (int i = 0; i < 19; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.IsLocked, Is.True);
            lockOn.Tick(0.1f);
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.Occluded));
            Assert.That(events.FindAll(e => e.StartsWith("released")).Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OffScreen_IsNotAReleaseCondition()
        {
            var t = MakeTarget("T", new Vector3(0f, 0f, 6f));
            yield return Frames();
            lockOn.TryAcquire();
            lockOn.ManualTick = true;
            t.transform.position = new Vector3(0f, 0f, -6f); // 카메라 뒤(벽 없음, 6m)
            Physics.SyncTransforms();
            for (int i = 0; i < 50; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(t));
        }

        // ---------------------------------------------------------------- immediate release

        [UnityTest]
        public IEnumerator ImmediateRelease_DefeatedDisabledDestroyedUntargetable()
        {
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            var b = MakeTarget("B", new Vector3(1.5f, 0f, 6f));
            yield return Frames();

            lockOn.TryAcquire();
            a.NotifyDefeated();
            Assert.That(lockOn.IsLocked, Is.False, "defeat releases immediately, no auto-switch to B");
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.TargetDefeated));
            Assert.That(a.IsTargetable, Is.False);

            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(b));
            b.SetTargetable(false);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.TargetUntargetable));
            b.SetTargetable(true);

            lockOn.TryAcquire();
            b.gameObject.SetActive(false);
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.TargetUnavailable));

            b.gameObject.SetActive(true);
            lockOn.TryAcquire();
            Object.Destroy(b.gameObject);
            yield return null;
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.CurrentTarget, Is.Null);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.TargetUnavailable));
            Assert.That(events.FindAll(e => e.StartsWith("released")).Count, Is.EqualTo(4), "one release event each, no duplicates");
        }

        [UnityTest]
        public IEnumerator ReleaseLock_Twice_RaisesOneEvent()
        {
            MakeTarget("A", new Vector3(0f, 0f, 6f));
            yield return Frames();
            lockOn.TryAcquire();
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            Assert.That(events, Is.EqualTo(new[] { "acquired:A", "released:Manual" }));
        }

        [UnityTest]
        public IEnumerator Cutscene_BlocksAndReleases_NoRestoreAfter()
        {
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            yield return Frames();
            lockOn.TryAcquire();
            lockOn.SetLockOnBlocked(true);
            Assert.That(lockOn.IsLocked, Is.False);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.Blocked));
            Assert.That(reader.ProcessLockOnInput(true, 0, true), Is.True, "blocked: middle button falls back to recenter");
            Assert.That(lockOn.IsLocked, Is.False);
            lockOn.SetLockOnBlocked(false);
            yield return Frames();
            Assert.That(lockOn.IsLocked, Is.False, "previous target is not restored");
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a));
        }

        // ---------------------------------------------------------------- boss profile

        [UnityTest]
        public IEnumerator Boss_OffscreenAndFar_PickedOnlyWithoutOnscreenCandidate()
        {
            var boss = MakeBoss(new Vector3(25f, 0f, -5f)); // 화면 밖, 25m
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True, "off-screen boss with no distance limit (temp Q-026)");
            Assert.That(lockOn.CurrentTarget, Is.SameAs(boss));
            lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            var normal = MakeTarget("Normal", new Vector3(2f, 0f, 6f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(normal), "on-screen candidate wins, no forced boss priority");
        }

        [UnityTest]
        public IEnumerator Boss_NoDistanceRelease_ButOcclusionReleaseApplies()
        {
            var boss = MakeBoss(new Vector3(0f, 0f, 20f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.True, "boss beyond 10 m on screen");
            lockOn.ManualTick = true;
            boss.transform.position = new Vector3(0f, 0f, 40f);
            Physics.SyncTransforms();
            for (int i = 0; i < 60; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.IsLocked, Is.True, "no 15 m / 3 s release for the boss");
            Wall(new Vector3(0f, 2f, 10f), new Vector3(8f, 8f, 0.5f));
            for (int i = 0; i < 20; i++) lockOn.Tick(0.1f);
            Assert.That(lockOn.LastReleaseReason, Is.EqualTo(LockOnReleaseReason.Occluded));
        }

        [UnityTest]
        public IEnumerator Boss_Occluded_IsNotInitiallyLockable_NormalLimitsKept()
        {
            MakeBoss(new Vector3(0f, 0f, 20f));
            Wall(new Vector3(0f, 3f, 10f), new Vector3(10f, 6f, 0.5f));
            MakeTarget("FarNormal", new Vector3(3f, 0f, 30f));
            yield return Frames();
            Assert.That(lockOn.TryAcquire(), Is.False, "occluded boss is not lockable (temp Q-026); far normal stays limited");
        }
    }
}
