using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 프로젝트 전역 Input Actions(Assets/InputSystem_Actions.inputactions)의 Player 맵을 읽어
    /// <see cref="PlayerController"/>에 명령을 넘기고, 카메라가 쓸 시점 입력을 보관한다.
    /// 이동 방향은 카메라의 수평 방향(yaw)만 기준으로 계산한다.
    /// 같은 오브젝트에 <see cref="GameplayInputGate"/>가 있으면 제한 중에는 이동·달리기·점프·시점·시점 정리·락온 입력을 넘기지 않고,
    /// 제한이 시작·해제될 때 컨트롤러의 대기 명령을 비우며, 해제 뒤에는 점프 키를 뗐다 다시 눌러야 점프한다(<see cref="JumpReleaseGuard"/>).
    /// 게이트가 없으면(개발 테스트 씬) 기존과 같다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] PlayerController controller;
        [Tooltip("이동 기준 카메라. 비우면 Camera.main을 쓴다.")]
        [SerializeField] Transform cameraTransform;
        [Tooltip("비우면 같은 오브젝트의 PlayerLockOn을 쓴다. 없으면 락온 없이 기존처럼 동작한다.")]
        [SerializeField] PlayerLockOn lockOn;
        [Tooltip("비우면 같은 오브젝트의 GameplayInputGate를 쓴다. 없으면 입력 제한 없이 동작한다.")]
        [SerializeField] GameplayInputGate gate;

        InputAction move, look, sprint, jump, recenter, switchTarget;
        JumpReleaseGuard jumpGuard;
        bool moveReleaseRequired, sprintReleaseRequired;
        int lookSkipFrames;
        GameplayInputGate subscribedGate;

        /// <summary>이번 프레임의 마우스 이동량(픽셀). 커서가 잠겨 있지 않거나 창 포커스가 없으면 0이다.</summary>
        public Vector2 LookDelta { get; private set; }
        /// <summary>이번 프레임에 시점 정리를 해야 하는지. 가운데 버튼을 락온이 쓰지 않았을 때만 true다(DD-022).</summary>
        public bool RecenterPressed { get; private set; }
        /// <summary>테스트용: 지정하면 포커스·커서 잠금 대신 이 값으로 시점·락온 입력 허용 여부를 정한다. 기본 null.</summary>
        public bool? InputAllowedOverride { get; set; }
        /// <summary>이번 프레임의 휠 전환 방향(+1 위 = 오른쪽, -1 아래 = 왼쪽, 0 없음). 값의 크기는 쓰지 않는다.</summary>
        public int SwitchDirection { get; private set; }
        /// <summary>이번 프레임에 게임플레이 입력이 제한됐는지.</summary>
        public bool GameplayBlocked { get; private set; }
        /// <summary>제한 해제 뒤 점프 키를 떼기를 기다리는 중인지(진단용).</summary>
        public bool JumpSuppressed => jumpGuard.Armed;

        /// <summary>인벤토리를 닫은 뒤 이동·달리기 키를 떼기를 기다리는 중인지(진단·테스트용).</summary>
        public bool MoveReleaseRequired => moveReleaseRequired;
        public bool SprintReleaseRequired => sprintReleaseRequired;

        /// <summary>
        /// 지금 누르고 있는 이동(WASD)·달리기(Shift) 키를 한 번 뗄 때까지 쓰지 않는다. 인벤토리를 닫을 때만 부른다(Step 15, DD-139):
        /// 대사·컷신이 끝난 뒤 누르고 있던 이동이 바로 이어지는 승인된 조작감은 바꾸지 않는다.
        /// 커서를 다시 잠글 때 생기는 마우스 이동량이 시점을 튀게 하지 않도록 두 프레임의 시점 입력도 버린다.
        /// </summary>
        public void RequireMoveRelease()
        {
            moveReleaseRequired = sprintReleaseRequired = true;
            lookSkipFrames = 2;
        }

        /// <summary>입력 제한 게이트. 바꾸면 이벤트 구독도 옮긴다.</summary>
        public GameplayInputGate Gate
        {
            get => gate;
            set
            {
                if (gate == value) return;
                gate = value;
                if (isActiveAndEnabled) Subscribe();
            }
        }

        void Awake()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            var actions = InputSystem.actions;
            if (actions == null)
            {
                Debug.LogError("[PlayerInputReader] Project-wide input actions are not assigned.", this);
                enabled = false;
                return;
            }
            move = actions.FindAction("Player/Move", true);
            look = actions.FindAction("Player/Look", true);
            sprint = actions.FindAction("Player/Sprint", true);
            jump = actions.FindAction("Player/Jump", true);
            recenter = actions.FindAction("Player/RecenterCamera", true);
            switchTarget = actions.FindAction("Player/SwitchTarget", true);
            if (lockOn == null) lockOn = GetComponent<PlayerLockOn>();
            if (gate == null) gate = GetComponent<GameplayInputGate>();
        }

        void OnEnable()
        {
            actions?.Enable();
            Subscribe();
        }

        void OnDisable() => Unsubscribe();

        InputActionAsset actions => InputSystem.actions;

        void Subscribe()
        {
            Unsubscribe();
            if (gate == null) return;
            subscribedGate = gate;
            gate.BlockStarted += OnGateBlockStarted;
            gate.Released += OnGateReleased;
        }

        void Unsubscribe()
        {
            if (subscribedGate == null) { subscribedGate = null; return; }
            subscribedGate.BlockStarted -= OnGateBlockStarted;
            subscribedGate.Released -= OnGateReleased;
            subscribedGate = null;
        }

        void OnGateBlockStarted()
        {
            // 같은 프레임에 이 리더(-100)가 이미 입력을 읽은 뒤 제한이 걸려도, 아직 소비되지 않은 입력이 적용되지 않게 한다.
            // - 이동·점프 명령: PlayerController(-50)가 Simulate하기 전이면 버린다. 속도는 건드리지 않는다(자연 감속).
            // - 시점·시점 정리·휠 전환 값: PlayerCameraController(-40)가 읽기 전이면 0으로 만든다.
            // 이미 실행된 이동·카메라 회전·락온 처리는 되돌리지 않는다(GameFlow.md "같은 프레임의 늦은 제한").
            if (controller != null) controller.ClearPendingCommand();
            LookDelta = Vector2.zero;
            RecenterPressed = false;
            SwitchDirection = 0;
        }

        void OnGateReleased()
        {
            if (controller != null) controller.ClearPendingCommand();
            jumpGuard.Arm();
        }

        void Update()
        {
            if (moveReleaseRequired && !AnyMoveKeyHeld()) moveReleaseRequired = false;
            if (sprintReleaseRequired && !sprint.IsPressed()) sprintReleaseRequired = false;
            GameplayBlocked = gate != null && gate.IsBlocked;
            if (GameplayBlocked)
            {
                // 제한 중: 새 입력을 넘기지 않는다. 락온 입력 경로(가운데 버튼 → 시점 정리 포함)도 실행하지 않는다.
                // 이동 명령은 0으로 계속 넘겨 기존 감속·중력·착지가 그대로 돌게 한다(락온 대상 기준점은 유지).
                LookDelta = Vector2.zero;
                SwitchDirection = 0;
                RecenterPressed = false;
                if (controller != null)
                    controller.SetCommand(BuildCommand(Vector2.zero, CameraYaw(), false, false));
                return;
            }
            if (GamePause.IsPaused)
            {
                // 일시 정지 메뉴(Step 18-2): 진행 중인 행동은 그대로 두고 입력만 버린다. 재개 뒤 점프는 키를 떼고 다시 눌러야 하고,
                // 커서를 다시 잠글 때 생기는 마우스 이동량이 시점을 튀게 하지 않도록 두 프레임의 시점 입력도 버린다.
                LookDelta = Vector2.zero;
                SwitchDirection = 0;
                RecenterPressed = false;
                jumpGuard.Arm();
                lookSkipFrames = 2;
                return;
            }

            bool lookAllowed = InputAllowedOverride ?? (Application.isFocused && Cursor.lockState == CursorLockMode.Locked);
            LookDelta = lookAllowed ? look.ReadValue<Vector2>() : Vector2.zero;
            if (lookSkipFrames > 0) { lookSkipFrames--; LookDelta = Vector2.zero; }
            float scroll = switchTarget.ReadValue<float>();
            SwitchDirection = scroll > 0f ? 1 : scroll < 0f ? -1 : 0;
            // 가운데 버튼은 락온이 먼저 처리하고, 락온이 쓰지 않았을 때만 시점 정리로 넘긴다. 한 번의 입력에 동작은 하나다.
            RecenterPressed = ProcessLockOnInput(recenter.WasPressedThisFrame(), SwitchDirection, lookAllowed);

            bool jumpPressed = jumpGuard.Filter(jump.IsPressed(), jump.WasPressedThisFrame());
            if (controller == null) return;
            Vector2 raw = moveReleaseRequired ? Vector2.zero : move.ReadValue<Vector2>();
            controller.SetCommand(BuildCommand(raw, CameraYaw(), !sprintReleaseRequired && sprint.IsPressed(), jumpPressed));
        }

        /// <summary>이동 키가 하나라도 눌려 있는지. W+S처럼 값이 0으로 상쇄되는 경우도 눌린 것으로 본다.</summary>
        bool AnyMoveKeyHeld()
        {
            var controls = move.controls;
            for (int i = 0; i < controls.Count; i++)
                if (controls[i] is ButtonControl b && b.isPressed) return true;
            return move.ReadValue<Vector2>().sqrMagnitude > 0f;
        }

        float CameraYaw()
        {
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            return cam != null ? cam.eulerAngles.y : 0f;
        }

        /// <summary>가운데 버튼·휠을 락온에 넘기고, 시점 정리를 해야 하면 true를 돌려준다.</summary>
        public bool ProcessLockOnInput(bool middlePressed, int switchDirection, bool inputAllowed)
        {
            bool consumed = lockOn != null && lockOn.isActiveAndEnabled && lockOn.HandleInput(middlePressed, switchDirection, inputAllowed);
            return middlePressed && !consumed;
        }

        /// <summary>이동 명령. 락온 중이면 원본 입력과 대상 기준점을 함께 넣는다.</summary>
        public PlayerCommand BuildCommand(Vector2 rawMove, float cameraYaw, bool sprintHeld, bool jumpPressed)
        {
            var command = new PlayerCommand
            {
                move = LocomotionMath.CameraRelativeMove(rawMove, cameraYaw),
                sprint = sprintHeld,
                jumpPressed = jumpPressed,
            };
            if (lockOn != null && lockOn.isActiveAndEnabled && lockOn.TryGetTargetPoint(out Vector3 point))
            {
                command.lockOn = true;
                command.lockInput = rawMove;
                command.lockTargetPosition = point;
                command.lockStabilizeDistance = lockOn.Tuning.moveStabilizeDistance;
            }
            return command;
        }
    }
}
