using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 이동·전투 상태를 Animator로 넘긴다. 이동 로직은 Animator를 모르며, 애니메이션이 이동을 지연시키지 않는다.
    /// 파라미터: Speed(float, 실제 이동을 반영한 수평 속력 m/s, PlayerController.LocomotionSpeed), Grounded(bool, PlayerController.HasSupport), VerticalSpeed(float, m/s, 위가 양수), Jump(trigger),
    /// Combat(bool, Step 9 전투 상태 우선권: 켜져 있으면 AnyState 점프 전이가 전투 상태를 덮지 않는다), CombatSpeed(float, 전투 상태 재생 배속).
    /// <para>
    /// 전투 표시(Step 9): <see cref="PlayerCombat.Visual"/>이 바뀌면(<see cref="PlayerCombat.VisualSerial"/>) 해당 전투 상태를 지정 클립 시각·배속으로 CrossFade하고,
    /// 행동이 끝나면 Locomotion(받쳐져 있으면) 또는 Airborne으로 돌아간다. 물리 파라미터는 전투 중에도 계속 갱신한다.
    /// 컨트롤러가 바뀌면(A/B 비교 Ctrl+Shift+V) 진행 중인 전투 상태를 같은 위치에서 다시 재생해 기본 동작으로 튀지 않는다.
    /// </para>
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
        public static readonly int CombatId = Animator.StringToHash(CombatStates.CombatParameter);
        public static readonly int CombatSpeedId = Animator.StringToHash("CombatSpeed");
        public static readonly int LocomotionStateId = Animator.StringToHash("Locomotion");
        public static readonly int AirborneStateId = Animator.StringToHash("Airborne");

        CharacterController body;
        PlayerCombat combat;
        // 마지막으로 받쳐져 있던 프레임의 Speed. 점프 클립은 도약 직전 지상 속력으로 고른다(벽에 막혀 제자리에서 뛰면 제자리 점프, 코요테 점프는 달리던 속력).
        float lastSupportedSpeed;
        float takeoffSpeed = -1f;
        int shownSerial = -1;
        bool combatShown;
        RuntimeAnimatorController shownController;
        bool forceReapply;

        public Animator Animator => animator;
        /// <summary>마지막으로 재생을 요청한 전투 상태 이름(없으면 null). 진단·테스트용.</summary>
        public string ShownCombatState { get; private set; }

        void Awake()
        {
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (controller != null)
            {
                body = controller.GetComponent<CharacterController>();
                combat = controller.GetComponent<PlayerCombat>();
            }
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
            forceReapply = true;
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
        /// 전투 표시(예: 사망)가 남아 있으면 Locomotion 대신 그 상태를 다시 재생한다.
        /// </summary>
        void OnTeleported()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            animator.ResetTrigger(JumpId);
            takeoffSpeed = -1f;
            lastSupportedSpeed = 0f;
            animator.SetFloat(SpeedId, 0f);
            animator.SetFloat(VerticalSpeedId, 0f);
            if (combat != null && combat.Visual.IsActive) { forceReapply = true; return; }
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
                UpdateCombat();
                return;
            }
            float speed = controller.LocomotionSpeed; // 벽에 막혀 제자리면 Idle
            if (controller.HasSupport) lastSupportedSpeed = speed;
            if (takeoffSpeed >= 0f) { speed = takeoffSpeed; takeoffSpeed = -1f; } // 도약 프레임: 클립 선택 기준을 지상 속력으로 고정
            animator.SetFloat(SpeedId, speed);
            animator.SetBool(GroundedId, controller.HasSupport); // 가파른 면 사이에 받쳐져 멈춘 경우도 서 있는 자세
            animator.SetFloat(VerticalSpeedId, controller.VerticalVelocity);
            if (controller.IsGrounded) animator.ResetTrigger(JumpId);
            UpdateCombat();
        }

        void UpdateCombat()
        {
            if (combat == null || animator.runtimeAnimatorController == null) return;
            bool controllerChanged = shownController != animator.runtimeAnimatorController;
            shownController = animator.runtimeAnimatorController;
            var visual = combat.Visual;
            animator.SetBool(CombatId, visual.IsActive);
            if (!controllerChanged && !forceReapply && shownSerial == combat.VisualSerial) return;
            bool resync = controllerChanged || forceReapply;
            forceReapply = false;
            shownSerial = combat.VisualSerial;
            if (visual.IsActive && visual.state == CombatStates.ReturnToIdle)
            {
                // 3타 마무리: 끝 자세에서 기본 자세로 블렌딩. 나가는 공격 상태는 배속 1로 따라 휘두름을 이어 간다.
                animator.SetFloat(CombatSpeedId, 1f);
                animator.ResetTrigger(JumpId);
                animator.CrossFadeInFixedTime(controller.HasSupport ? LocomotionStateId : AirborneStateId, resync ? 0f : visual.blendIn, 0, 0f);
                ShownCombatState = visual.state;
                combatShown = false; // 이미 기본 상태로 가는 중: 경직이 끝날 때 다시 블렌딩하지 않는다
            }
            else if (visual.IsActive)
            {
                // 같은 위치에서 이어 재생: 행동이 이번 프레임에 이미 진행한 시간만큼 앞에서 시작한다(시각이 논리보다 늦지 않음).
                // CrossFadeInFixedTime의 시작 시각은 상태 배속(CombatSpeed)이 곱해진 상태 시간(초)이다: 원하는 클립 시각을 배속으로 나눈다.
                // (Step 9 검수: 원본 클립 시각을 그대로 넣으면 실제 시작이 clipStart × 배속이 되어 일어나기·3타 꼬리·1타가 클립 끝 자세로 고정됐다.)
                float clipTime = visual.clipStart + combat.VisualElapsed * visual.speed;
                float offset = visual.speed > 0f ? clipTime / visual.speed : clipTime;
                animator.SetFloat(CombatSpeedId, visual.speed);
                animator.ResetTrigger(JumpId);
                animator.CrossFadeInFixedTime(visual.state, resync ? 0f : visual.blendIn, 0, offset);
                ShownCombatState = visual.state;
                combatShown = true;
            }
            else if (combatShown || resync || ShownCombatState != null)
            {
                if (combatShown)
                {
                    var t = combat.Tuning;
                    float blend = t == null ? 0.15f : combat.LastEndedAction == CombatAction.DodgeRecovery ? t.dodgeExitBlend : t.exitBlend;
                    animator.CrossFadeInFixedTime(controller.HasSupport ? LocomotionStateId : AirborneStateId, resync ? 0f : blend, 0, 0f);
                }
                ShownCombatState = null;
                combatShown = false;
            }
        }
    }
}
