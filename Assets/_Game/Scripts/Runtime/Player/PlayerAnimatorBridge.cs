using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 이동 상태를 Animator 파라미터로 넘긴다. 이동 로직은 Animator를 모르며, 애니메이션이 이동을 지연시키지 않는다.
    /// 파라미터: Speed(float, 실제 이동을 반영한 수평 속력 m/s, PlayerController.LocomotionSpeed), Grounded(bool, PlayerController.HasSupport), VerticalSpeed(float, m/s, 위가 양수), Jump(trigger).
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class PlayerAnimatorBridge : MonoBehaviour
    {
        [SerializeField] PlayerController controller;
        [Tooltip("비우면 자식에서 찾는다.")]
        [SerializeField] Animator animator;

        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int GroundedId = Animator.StringToHash("Grounded");
        public static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        public static readonly int JumpId = Animator.StringToHash("Jump");
        public static readonly int LocomotionStateId = Animator.StringToHash("Locomotion");

        CharacterController body;
        // 마지막으로 받쳐져 있던 프레임의 Speed. 점프 클립은 도약 직전 지상 속력으로 고른다(벽에 막혀 제자리에서 뛰면 제자리 점프, 코요테 점프는 달리던 속력).
        float lastSupportedSpeed;
        float takeoffSpeed = -1f;

        public Animator Animator => animator;

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (controller != null) body = controller.GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
        }

        void OnEnable()
        {
            if (controller != null)
            {
                controller.Jumped += OnJumped;
                controller.Teleported += OnTeleported;
            }
        }

        void OnDisable()
        {
            if (controller != null)
            {
                controller.Jumped -= OnJumped;
                controller.Teleported -= OnTeleported;
            }
        }

        void OnJumped()
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            takeoffSpeed = lastSupportedSpeed;
            animator.SetFloat(SpeedId, takeoffSpeed);
            animator.SetTrigger(JumpId);
        }

        /// <summary>
        /// 순간 이동(낙하 복구·개발용 이동·연출 배치) 직후 이전 점프 트리거와 점프·공중·착지 상태를 버리고 Locomotion에서 다시 시작한다.
        /// 실제로 공중에 놓였으면 다음 프레임의 Grounded=false가 기존 전이로 Airborne에 보낸다(물리 상태를 무시하고 Idle을 강제하지 않는다).
        /// </summary>
        void OnTeleported()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            animator.ResetTrigger(JumpId);
            takeoffSpeed = -1f;
            lastSupportedSpeed = 0f;
            animator.SetFloat(SpeedId, 0f);
            animator.SetFloat(VerticalSpeedId, 0f);
            animator.Play(LocomotionStateId, 0, 0f);
        }

        void Update()
        {
            if (controller == null || animator == null || !animator.isActiveAndEnabled) return;
            if (body != null && !body.enabled)
            {
                // 연출이 몸을 직접 옮기는 동안(예: 티컵 탑승, CharacterController 꺼짐): 물리 속도가 멈춰 있으므로 서 있는 자세로 둔다.
                takeoffSpeed = -1f;
                animator.SetFloat(SpeedId, 0f);
                animator.SetBool(GroundedId, true);
                animator.SetFloat(VerticalSpeedId, 0f);
                animator.ResetTrigger(JumpId);
                return;
            }
            float speed = controller.LocomotionSpeed; // 벽에 막혀 제자리면 Idle
            if (controller.HasSupport) lastSupportedSpeed = speed;
            if (takeoffSpeed >= 0f) { speed = takeoffSpeed; takeoffSpeed = -1f; } // 도약 프레임: 클립 선택 기준을 지상 속력으로 고정
            animator.SetFloat(SpeedId, speed);
            animator.SetBool(GroundedId, controller.HasSupport); // 가파른 면 사이에 받쳐져 멈춘 경우도 서 있는 자세
            animator.SetFloat(VerticalSpeedId, controller.VerticalVelocity);
            if (controller.IsGrounded) animator.ResetTrigger(JumpId);
        }
    }
}
