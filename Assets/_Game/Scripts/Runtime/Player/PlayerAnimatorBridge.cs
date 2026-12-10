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

        public Animator Animator => animator;

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
        }

        void OnEnable()
        {
            if (controller != null) controller.Jumped += OnJumped;
        }

        void OnDisable()
        {
            if (controller != null) controller.Jumped -= OnJumped;
        }

        void OnJumped()
        {
            if (animator != null && animator.isActiveAndEnabled) animator.SetTrigger(JumpId);
        }

        void Update()
        {
            if (controller == null || animator == null || !animator.isActiveAndEnabled) return;
            animator.SetFloat(SpeedId, controller.LocomotionSpeed); // 벽에 막혀 제자리면 Idle
            animator.SetBool(GroundedId, controller.HasSupport); // 가파른 면 사이에 받쳐져 멈춘 경우도 서 있는 자세
            animator.SetFloat(VerticalSpeedId, controller.VerticalVelocity);
            if (controller.IsGrounded) animator.ResetTrigger(JumpId);
        }
    }
}
