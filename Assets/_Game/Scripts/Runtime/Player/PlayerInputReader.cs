using AlicesLastHope.LockOn;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 프로젝트 전역 Input Actions(Assets/InputSystem_Actions.inputactions)의 Player 맵을 읽어
    /// <see cref="PlayerController"/>에 명령을 넘기고, 카메라가 쓸 시점 입력을 보관한다.
    /// 이동 방향은 카메라의 수평 방향(yaw)만 기준으로 계산한다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] PlayerController controller;
        [Tooltip("이동 기준 카메라. 비우면 Camera.main을 쓴다.")]
        [SerializeField] Transform cameraTransform;
        [Tooltip("비우면 같은 오브젝트의 PlayerLockOn을 쓴다. 없으면 락온 없이 기존처럼 동작한다.")]
        [SerializeField] PlayerLockOn lockOn;

        InputAction move, look, sprint, jump, recenter, switchTarget;

        /// <summary>이번 프레임의 마우스 이동량(픽셀). 커서가 잠겨 있지 않거나 창 포커스가 없으면 0이다.</summary>
        public Vector2 LookDelta { get; private set; }
        /// <summary>이번 프레임에 시점 정리를 해야 하는지. 가운데 버튼을 락온이 쓰지 않았을 때만 true다(DD-022).</summary>
        public bool RecenterPressed { get; private set; }
        /// <summary>테스트용: 지정하면 포커스·커서 잠금 대신 이 값으로 시점·락온 입력 허용 여부를 정한다. 기본 null.</summary>
        public bool? InputAllowedOverride { get; set; }
        /// <summary>이번 프레임의 휠 전환 방향(+1 위 = 오른쪽, -1 아래 = 왼쪽, 0 없음). 값의 크기는 쓰지 않는다.</summary>
        public int SwitchDirection { get; private set; }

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
        }

        void OnEnable() => actions?.Enable();
        InputActionAsset actions => InputSystem.actions;

        void Update()
        {
            bool lookAllowed = InputAllowedOverride ?? (Application.isFocused && Cursor.lockState == CursorLockMode.Locked);
            LookDelta = lookAllowed ? look.ReadValue<Vector2>() : Vector2.zero;
            float scroll = switchTarget.ReadValue<float>();
            SwitchDirection = scroll > 0f ? 1 : scroll < 0f ? -1 : 0;
            // 가운데 버튼은 락온이 먼저 처리하고, 락온이 쓰지 않았을 때만 시점 정리로 넘긴다. 한 번의 입력에 동작은 하나다.
            RecenterPressed = ProcessLockOnInput(recenter.WasPressedThisFrame(), SwitchDirection, lookAllowed);

            if (controller == null) return;
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            float yaw = cam != null ? cam.eulerAngles.y : 0f;
            Vector2 raw = move.ReadValue<Vector2>();
            controller.SetCommand(BuildCommand(raw, yaw, sprint.IsPressed(), jump.WasPressedThisFrame()));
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
