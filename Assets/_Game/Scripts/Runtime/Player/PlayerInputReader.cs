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

        InputAction move, look, sprint, jump, recenter;

        /// <summary>이번 프레임의 마우스 이동량(픽셀). 커서가 잠겨 있지 않거나 창 포커스가 없으면 0이다.</summary>
        public Vector2 LookDelta { get; private set; }
        /// <summary>이번 프레임에 시점 정리(마우스 가운데 버튼)를 새로 눌렀는지.</summary>
        public bool RecenterPressed { get; private set; }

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
        }

        void OnEnable() => actions?.Enable();
        InputActionAsset actions => InputSystem.actions;

        void Update()
        {
            bool lookAllowed = Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
            LookDelta = lookAllowed ? look.ReadValue<Vector2>() : Vector2.zero;
            RecenterPressed = recenter.WasPressedThisFrame();

            if (controller == null) return;
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            float yaw = cam != null ? cam.eulerAngles.y : 0f;
            controller.SetCommand(new PlayerCommand
            {
                move = LocomotionMath.CameraRelativeMove(move.ReadValue<Vector2>(), yaw),
                sprint = sprint.IsPressed(),
                jumpPressed = jump.WasPressedThisFrame(),
            });
        }
    }
}
