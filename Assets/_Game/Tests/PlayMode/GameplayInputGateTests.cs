#if UNITY_EDITOR
using System;
using System.Collections;
using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 게임플레이 입력 제한(TD-01)을 실제 Player·PlayerCameraRig 프리팹과 가상 키보드·마우스(InputTestFixture, DD-041)로 검증한다.
    /// 실제 장치와 격리하고, 코루틴에서 넣은 입력 이벤트를 Input System의 매 프레임 갱신이 처리하게 한다(실제 게임과 같은 경로).
    /// 다음 프레임의 Update들이 그 입력을 "이번 프레임" 입력으로 본다. PlayerController는 Update에서 실제 실행 순서
    /// (게이트 -200 → 입력 -100 → 이동 -50)로 돈다. 프레임 시간은 Time.captureDeltaTime으로 고정한다(렌더링 FPS 측정 아님).
    /// </summary>
    public sealed class GameplayInputGateTests : LockOnFixture
    {
        readonly InputTestFixture input = new();
        Keyboard keyboard;
        Mouse mouse;
        GameplayInputGate gate;
        int jumps;
        readonly object cutscene = new object(), dialogue = new object();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            InputFixtureActions.Remember();
            input.Setup();
            // 배치 모드 Editor는 포커스가 없다. 실제 게임처럼 모든 장치 입력을 플레이어(Game View) 갱신으로 보내고 포커스와 무관하게 받는다.
            // 입력 갱신은 기본(매 프레임 시작, Dynamic Update)을 그대로 쓴다: 코루틴에서 넣은 이벤트는 다음 프레임 시작에 처리되고
            // 그 프레임의 Update들이 "이번 프레임" 입력으로 본다. 설정은 InputTestFixture.TearDown이 되돌린다.
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            InputFixtureActions.Ensure();
            yield return SetUpWorld();
            gate = player.AddComponent<GameplayInputGate>();
            reader.Gate = gate;
            reader.InputAllowedOverride = true;
            reader.enabled = true;
            pc.ManualSimulation = false;
            jumps = 0;
            held.Clear();
            pc.Jumped += OnJumped;
            Time.captureDeltaTime = 1f / 60f;
            yield return Step();
            yield return Step();
        }

        void OnJumped() => jumps++;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (pc != null) pc.Jumped -= OnJumped;
            if (reader != null) { reader.enabled = false; reader.InputAllowedOverride = null; }
            TearDownWorld();
            yield return null;
            input.TearDown();
            InputFixtureActions.Restore();
        }

        /// <summary>한 프레임 진행한다. 그 사이에 넣은 입력 이벤트는 다음 프레임 시작의 입력 갱신에서 처리된다.</summary>
        static IEnumerator Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        // 키보드 상태 이벤트는 전체 상태 스냅숏이다. 같은 프레임에 여러 키를 바꿔도 앞의 키가 지워지지 않게 눌린 키 집합으로 한 번에 보낸다.
        readonly System.Collections.Generic.HashSet<Key> held = new();
        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        /// <summary>정지 상태로 만든다(이전 테스트 동작 제거).</summary>
        IEnumerator Idle()
        {
            Release(Key.W, Key.LeftShift, Key.Space);
            yield return Step(40);
            Assert.That(pc.IsGrounded, Is.True);
            Assert.That(pc.HorizontalSpeed, Is.LessThan(0.01f));
        }

        // ------------------------------------------------------------------ 환경

        [UnityTest]
        public IEnumerator Fixture_VirtualDevices_DriveProjectWideActions()
        {
            Assert.That(InputSystem.actions, Is.Not.Null, "project-wide actions available under InputTestFixture");
            Assert.That(reader.isActiveAndEnabled, Is.True, "PlayerInputReader.Awake found its actions");
            Press(Key.W);
            yield return Step(20);
            Assert.That(pc.HorizontalSpeed, Is.GreaterThan(0.5f), "virtual W moves the player");
            Release(Key.W);
            yield return Step(40);
            Press(Key.Space);
            yield return Step();
            yield return Step();
            Assert.That(jumps, Is.EqualTo(1), "virtual Space jumps");
            Release(Key.Space);
            yield return Step(60);
        }

        // ------------------------------------------------------------------ 제한 중 입력 차단

        [UnityTest]
        public IEnumerator Blocked_WSpaceShiftMouse_HaveNoEffect()
        {
            yield return Idle();
            Vector3 start = player.transform.position;
            float yaw = cam.Yaw;
            gate.Block(cutscene);
            Press(Key.W, Key.LeftShift, Key.Space);
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(300f, 80f) });
            yield return Step();
            Assert.That(reader.LookDelta, Is.EqualTo(Vector2.zero));
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step(30);
            Assert.That(jumps, Is.Zero, "Space blocked");
            Assert.That((player.transform.position - start).magnitude, Is.LessThan(0.01f), "W/Shift blocked while standing still");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, yaw)), Is.LessThan(0.5f), "mouse look blocked");
            Assert.That(reader.GameplayBlocked, Is.True);
            Release(Key.W, Key.LeftShift, Key.Space);
            gate.Unblock(cutscene);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator Blocked_MiddleButtonAndWheel_KeepLock_NoSwitchOrRecenter()
        {
            yield return Idle();
            var a = MakeTarget("A", new Vector3(0f, 0f, 6f));
            MakeTarget("B", new Vector3(2.5f, 0f, 6f));
            Assert.That(lockOn.TryAcquire(), Is.True);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a));
            yield return Step(10);
            gate.Block(cutscene);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Middle, true));
            yield return Step();
            Assert.That(reader.RecenterPressed, Is.False);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step();
            InputSystem.QueueStateEvent(mouse, new MouseState { scroll = new Vector2(0f, 120f) });
            yield return Step();
            Assert.That(reader.SwitchDirection, Is.Zero);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step(10);
            Assert.That(lockOn.CurrentTarget, Is.SameAs(a), "general block keeps the existing lock (DD-022); middle button and wheel neither release nor switch it");
            gate.Unblock(cutscene);
            yield return Step();
            InputSystem.QueueStateEvent(mouse, new MouseState { scroll = new Vector2(0f, 120f) });
            yield return Step();
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step(3);
            Assert.That(lockOn.CurrentTarget, Is.Not.SameAs(a), "after release the wheel switches targets again");
        }

        [UnityTest]
        public IEnumerator Blocked_CursorNotAllowed_MiddleButtonDoesNotRecenter()
        {
            yield return Idle();
            reader.InputAllowedOverride = false; // 커서 해제 상태: 기존 규칙상 가운데 버튼은 시점 정리로 넘어간다(InputNotAllowed_KeepsLock_BlocksNewInput)
            gate.Block(cutscene);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Middle, true));
            yield return Step();
            Assert.That(reader.RecenterPressed, Is.False, "blocked: lock-on/recenter path does not run at all");
            Assert.That(cam.IsRecentering, Is.False);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step();
            gate.Unblock(cutscene);
            yield return Step();
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Middle, true));
            yield return Step();
            Assert.That(reader.RecenterPressed, Is.True, "after release the existing cursor-unlocked rule is unchanged");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step(15);
        }

        [UnityTest]
        public IEnumerator Release_MoveAndCameraWorkAgain()
        {
            yield return Idle();
            gate.Block(cutscene);
            yield return Step(5);
            gate.Unblock(cutscene);
            float yaw = cam.Yaw;
            Press(Key.W);
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(200f, 0f) });
            yield return Step();
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Step(20);
            Assert.That(pc.HorizontalSpeed, Is.GreaterThan(0.5f), "W moves after release");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(cam.Yaw, yaw)), Is.GreaterThan(1f), "mouse look after release");
            Release(Key.W);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator HeldWAndShift_AcrossRelease_MoveWithCurrentInput()
        {
            yield return Idle();
            gate.Block(cutscene);
            Press(Key.W, Key.LeftShift);
            yield return Step(20);
            Assert.That(pc.HorizontalSpeed, Is.LessThan(0.01f));
            gate.Unblock(cutscene);
            yield return Step(40);
            Assert.That(pc.HorizontalSpeed, Is.EqualTo(pc.Tuning.runSpeed).Within(0.05f), "held W+Shift runs as current input after release");
            Release(Key.W, Key.LeftShift);
            yield return Step(5);
        }

        // ------------------------------------------------------------------ 점프 누수

        [UnityTest]
        public IEnumerator PendingJump_BeforeBlock_IsDropped()
        {
            yield return Idle();
            // 입력 판독(-100) 뒤, 이동(-50) 전에 점프 명령이 들어오고 같은 프레임에 제한이 걸린다.
            var hook = FrameHook.Create(-75, () =>
            {
                pc.SetCommand(new AlicesLastHope.Player.PlayerCommand { jumpPressed = true });
                gate.Block(cutscene);
            });
            yield return Step();
            UnityEngine.Object.Destroy(hook.gameObject);
            yield return Step(10);
            Assert.That(jumps, Is.Zero, "jump queued right before the block must not run");
            gate.Unblock(cutscene);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator SpacePressedWhileBlocked_NotStoredAsJump()
        {
            yield return Idle();
            gate.Block(cutscene);
            Press(Key.Space);
            yield return Step();
            Release(Key.Space);
            yield return Step(10);
            gate.Unblock(cutscene);
            yield return Step(20);
            Assert.That(jumps, Is.Zero);
        }

        /// <summary>마지막 대사를 넘기는 Space와 제한 해제가 같은 프레임. 해제가 입력 판독 앞(-300)·사이(-75)·뒤(+100) 어디서 일어나도 점프하지 않는다.</summary>
        [UnityTest]
        public IEnumerator ReleaseOnSpaceFrame_AnyExecutionOrder_NoJump([Values(-300, -75, 100)] int order, [Values(false, true)] bool tapWithinFrame)
        {
            yield return Idle();
            gate.Block(dialogue);
            yield return Step(3);
            var hook = FrameHook.Create(order, () => gate.Unblock(dialogue));
            Press(Key.Space);
            if (tapWithinFrame) Release(Key.Space); // 같은 프레임에 눌렀다 뗌(이벤트 두 개가 한 번의 입력 갱신에서 처리됨)
            yield return Step();
            UnityEngine.Object.Destroy(hook.gameObject);
            Assert.That(gate.IsBlocked, Is.False);
            yield return Step(3);
            Assert.That(jumps, Is.Zero, $"release at order {order}, tap {tapWithinFrame}");
            if (!tapWithinFrame) Release(Key.Space);
            yield return Step(5);
            Assert.That(jumps, Is.Zero, "letting go does not jump");
            Press(Key.Space);
            yield return Step();
            yield return Step();
            Assert.That(jumps, Is.EqualTo(1), "a fresh press after letting go jumps");
            Release(Key.Space);
            yield return Step(60);
        }

        [UnityTest]
        public IEnumerator SpaceHeldAcrossRelease_NoJumpUntilReleasedAndPressedAgain()
        {
            yield return Idle();
            gate.Block(dialogue);
            Press(Key.Space);
            yield return Step(5);
            gate.Unblock(dialogue);
            yield return Step(30);
            Assert.That(jumps, Is.Zero, "holding Space through the release does not jump");
            Assert.That(reader.JumpSuppressed, Is.True);
            Release(Key.Space);
            yield return Step();
            Assert.That(reader.JumpSuppressed, Is.False);
            Press(Key.Space);
            yield return Step();
            yield return Step();
            Assert.That(jumps, Is.EqualTo(1));
            Release(Key.Space);
            yield return Step(60);
        }

        [UnityTest]
        public IEnumerator PartialRelease_StillBlocksJump()
        {
            yield return Idle();
            gate.Block(cutscene);
            gate.Block(dialogue);
            gate.Unblock(dialogue);
            Press(Key.Space);
            yield return Step();
            Release(Key.Space);
            yield return Step(5);
            Assert.That(jumps, Is.Zero, "another owner still blocks");
            gate.Unblock(cutscene);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator DestroyedLastOwner_ReleasesWithJumpGuard()
        {
            yield return Idle();
            var owner = new GameObject("TempCutscene");
            gate.Block(owner);
            Press(Key.Space);
            yield return Step(3);
            UnityEngine.Object.Destroy(owner);
            yield return Step(10);
            Assert.That(gate.IsBlocked, Is.False, "destroyed owner is pruned");
            Assert.That(jumps, Is.Zero, "held Space does not jump after auto-release");
            Release(Key.Space);
            yield return Step();
            Press(Key.Space);
            yield return Step();
            yield return Step();
            Assert.That(jumps, Is.EqualTo(1));
            Release(Key.Space);
            yield return Step(60);
        }

        // ------------------------------------------------------------------ 이동 상태 보존

        [UnityTest]
        public IEnumerator BlockWhileRunning_NaturalDeceleration_Measured()
        {
            yield return Idle();
            Press(Key.W, Key.LeftShift);
            yield return Step(60);
            float runSpeed = pc.HorizontalSpeed;
            Assert.That(runSpeed, Is.EqualTo(pc.Tuning.runSpeed).Within(0.05f), "running before the block");
            Vector3 p0 = player.transform.position;
            gate.Block(cutscene);
            int frames = 0;
            float prev = runSpeed;
            bool monotonic = true;
            while (pc.HorizontalSpeed > 0.001f && frames < 300)
            {
                yield return Step();
                frames++;
                monotonic &= pc.HorizontalSpeed <= prev + 1e-4f;
                prev = pc.HorizontalSpeed;
            }
            float distance = (player.transform.position - p0).magnitude;
            Measure($"block while running {runSpeed:F2} m/s: stopped after {frames / 60f:F3}s, {distance:F2} m (existing deceleration rule)");
            Assert.That(monotonic, Is.True, "speed only decreases under the existing deceleration");
            Assert.That(frames, Is.LessThan(300));
            Release(Key.W, Key.LeftShift);
            gate.Unblock(cutscene);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator BlockInAir_LandsUnderGravity()
        {
            yield return Idle();
            Press(Key.Space);
            yield return Step();
            yield return Step(5);
            Assert.That(pc.IsGrounded, Is.False);
            gate.Block(cutscene);
            Release(Key.Space);
            int frames = 0;
            while (!pc.IsGrounded && frames < 240) { yield return Step(); frames++; }
            Assert.That(pc.IsGrounded, Is.True, "gravity and landing continue while blocked");
            Measure($"blocked mid-jump: landed after {frames / 60f:F2}s");
            gate.Unblock(cutscene);
            yield return Step(5);
        }

        [UnityTest]
        public IEnumerator DisabledController_DropsJump()
        {
            yield return null;
            var body = player.GetComponent<CharacterController>();
            pc.ManualSimulation = true;
            for (int i = 0; i < 30; i++) { pc.SetCommand(default); pc.Simulate(1f / 60f); }
            Assert.That(pc.IsGrounded, Is.True);
            pc.SetCommand(new AlicesLastHope.Player.PlayerCommand { jumpPressed = true });
            body.enabled = false;
            pc.Simulate(1f / 60f);
            body.enabled = true;
            pc.SetCommand(default);
            pc.Simulate(1f / 60f);
            Assert.That(jumps, Is.Zero, "a jump pressed while the controller could not move is not buffered (DD-008)");
            pc.ManualSimulation = false;
        }
    }

    /// <summary>
    /// InputTestFixture 앞뒤로 프로젝트 전역 Input Actions를 보존한다.
    /// Input System 1.20.0의 InputTestFixture는 Setup(SaveAndReset)에서 저장한 InputManager 객체의 actions를 Reset이 null로 만든 뒤
    /// TearDown(Restore)에서 그 객체를 되돌리므로, 테스트 뒤 InputSystem.actions가 비어 이후 테스트의 PlayerInputReader가 실패한다.
    /// 공개 setter는 Play 모드에서 막혀 있어, TearDown 뒤 Setup 전에 기억한 같은 에셋을 내부 InputManager.actions에 리플렉션으로 다시 넣는다(테스트 전용).
    /// 같은 에셋을 다시 넣을 뿐이므로 Build Settings의 Input Actions 설정 객체는 바뀌지 않는다(DD-041).
    /// </summary>
    public static class InputFixtureActions
    {
        static InputActionAsset original;

        /// <summary>InputTestFixture.Setup 전에 부른다.</summary>
        public static void Remember() => original = InputSystem.actions;

        /// <summary>InputTestFixture.Setup과 가상 장치 추가 뒤에 부른다. 새 가상 장치에 바인딩을 다시 연결한다.</summary>
        public static void Ensure()
        {
            if (InputSystem.actions == null) SetManagerActions(original);
            Assert.That(InputSystem.actions, Is.Not.Null, "project-wide actions must be available inside InputTestFixture");
            InputSystem.actions.Disable();
            InputSystem.actions.Enable();
        }

        /// <summary>InputTestFixture.TearDown 뒤에 부른다.</summary>
        public static void Restore()
        {
            if (original != null && !ReferenceEquals(InputSystem.actions, original)) SetManagerActions(original);
            if (InputSystem.actions != null) { InputSystem.actions.Disable(); InputSystem.actions.Enable(); }
        }

        static void SetManagerActions(InputActionAsset asset)
        {
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            var manager = typeof(InputSystem).GetField("s_Manager", Flags)?.GetValue(null);
            var property = manager?.GetType().GetProperty("actions", Flags);
            Assert.That(property, Is.Not.Null, "InputManager.actions not found (Input System internals changed)");
            property.SetValue(manager, asset);
        }
    }
}
#endif
