using System;
using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 한 프레임 동안 플레이어에게 주는 이동 명령. 키보드 입력과 테스트 코드가 같은 경로로 주입한다.
    /// </summary>
    public struct PlayerCommand
    {
        /// <summary>월드 기준 수평 이동 방향. 크기 0~1.</summary>
        public Vector3 move;
        /// <summary>달리기 키를 누르고 있는지.</summary>
        public bool sprint;
        /// <summary>이번 프레임에 점프 키를 새로 눌렀는지. 누르고 있는 상태가 아니다.</summary>
        public bool jumpPressed;

        /// <summary>락온 이동을 쓴다(DD-023). false면 아래 락온 필드는 무시하고 <see cref="move"/>를 쓴다.</summary>
        public bool lockOn;
        /// <summary>락온 중 원본 이동 입력(x = A/D, y = W/S). 대상 기준 방향은 이동 하위 단계마다 현재 위치에서 다시 계산한다.</summary>
        public Vector2 lockInput;
        /// <summary>락온 대상 기준점 월드 위치. 이번 프레임 동안 고정이며 미래 위치를 예측하지 않는다.</summary>
        public Vector3 lockTargetPosition;
        /// <summary>대상 기준 방향 안정화 거리 m(이보다 가까우면 직전 방향 사용). 0 이하면 기본값을 쓴다.</summary>
        public float lockStabilizeDistance;
    }

    /// <summary>강제 이동이 끝난 이유.</summary>
    public enum ForcedMotionEnd
    {
        /// <summary>진행 중이거나 아직 없음.</summary>
        None,
        /// <summary>지정 시간을 다 채웠다(충돌로 실제 거리가 줄었어도 시간 기준).</summary>
        Completed,
        /// <summary>걸을 수 있는 지면을 벗어나 정상 낙하로 넘어갔다.</summary>
        LostGround,
        /// <summary>외부 요청(<see cref="PlayerController.EndForcedMotion"/>, 새 강제 이동)으로 끝났다.</summary>
        Cancelled,
        /// <summary>순간 이동으로 끝났다.</summary>
        Teleported,
    }

    /// <summary>
    /// CharacterController 기반 플레이어 이동·점프. 입력 장치, 카메라, 모델·애니메이션에 의존하지 않는다.
    /// 매 프레임 <see cref="SetCommand"/>로 명령을 받고 <see cref="Simulate"/>에서 한 번만 이동을 처리한다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] PlayerMovementTuning tuning;

        [Tooltip("켜면 Update에서 이동하지 않는다. 테스트가 고정 deltaTime으로 Simulate를 직접 호출할 때 사용한다.")]
        [SerializeField] bool manualSimulation;

        CharacterController controller;
        PlayerCommand command;
        Vector3 horizontalVelocity;
        float verticalVelocity;
        float groundSpeed;
        float actualHorizontalSpeed;
        float supportedTime;
        float supportAnchorY;
        float noContactTime;
        Vector3 lastMoveDirection = Vector3.forward;
        bool grounded;
        bool jumpUsed;
        float timeSinceGrounded;
        float airSpeedCap;
        float facingYaw;
        Vector3 lockForward = Vector3.forward;
        // 락온 중 마지막 이동 방향의 대상 기준 성분(x = 오른쪽, y = 대상 쪽). 입력을 놓은 뒤 감속하는 동안에도 원 궤도를 따라가게 한다.
        Vector2 lockMoveLocal;
        bool hasLockMoveLocal;

        /// <summary>락온 명령에 안정화 거리가 없을 때 쓰는 기본값 m(LockOnTuning.moveStabilizeDistance 기본값과 같음).</summary>
        public const float DefaultLockStabilizeDistance = 0.3f;

        /// <summary>점프를 시작한 순간 발생한다. 코요테 점프 포함.</summary>
        public event Action Jumped;
        /// <summary>공중에서 착지한 순간 발생한다.</summary>
        public event Action Landed;
        /// <summary><see cref="Teleport"/>가 끝난 직후 발생한다. 시각 보정(GroundStepSmoother) 등이 순간 이동 전 상태를 버리는 데 쓴다.</summary>
        public event Action Teleported;

        public PlayerMovementTuning Tuning => tuning;
        public bool IsGrounded => grounded;
        public Vector3 HorizontalVelocity => horizontalVelocity;
        public float HorizontalSpeed => horizontalVelocity.magnitude;
        /// <summary>마지막 Simulate에서 CharacterController가 실제로 움직인 수평 속력 m/s. 벽에 막히면 명령 속력보다 작다.</summary>
        public float ActualHorizontalSpeed => actualHorizontalSpeed;
        /// <summary>
        /// 이동 애니메이션에 쓰는 속력 m/s. 지상에서는 명령 속력과 실제 이동 속력 중 작은 값이라, 벽에 완전히 막히면 0(Idle),
        /// 벽을 따라 미끄러지면 실제로 움직이는 속력이 된다. 공중에서는 명령 속력(벽에 막힌 성분은 이미 제거됨)을 쓴다.
        /// 명령 속력(가감속·점프 도약 속력)은 바꾸지 않는다.
        /// </summary>
        public float LocomotionSpeed => HasSupport ? Mathf.Min(horizontalVelocity.magnitude, actualHorizontalSpeed) : horizontalVelocity.magnitude;
        /// <summary>
        /// 몸이 받쳐져 있는지(애니메이션용). 걸을 수 있는 지면 위이거나, 걸을 수 없는 면 사이(예: 가파른 뿌리와 벽의 틈)에 아래가 막혀
        /// <see cref="SupportedRestTime"/> 이상 떨어지지 않고 있으면 true. 이동 규칙(점프 가능 여부, 공중 가속)은 <see cref="IsGrounded"/>를 따른다(Q-024 유지).
        /// </summary>
        public bool HasSupport => grounded || supportedTime >= SupportedRestTime;
        /// <summary>지면이 아닌 면에 받쳐져 멈춘 상태를 받쳐짐으로 보기까지의 시간 s. 가파른 면을 미끄러지기 시작하는 순간의 깜박임을 막는다.</summary>
        public const float SupportedRestTime = 0.1f;
        const float RestingFallSpeed = 0.5f;
        const float RestingDropTolerance = 0.02f;
        public float VerticalVelocity => verticalVelocity;
        /// <summary>마지막으로 어떤 면(바닥·벽·가파른 면)에도 닿지 않은 채 지난 시간 s. 지상이면 0. 낙하 복구의 자유 낙하 판정에 쓴다.</summary>
        public float TimeWithoutContact => grounded ? 0f : noContactTime;
        public float FacingYaw => facingYaw;
        public float AirSpeedCap => airSpeedCap;
        /// <summary>
        /// 강제 이동(Step 9 공격 전진·회피·넉백) 진행 중인지. 진행 중에는 일반 이동·회전·점프 입력을 쓰지 않고, 지정한 거리 곡선만큼 CharacterController로 움직인다.
        /// 중력·지면 밀착·계단 스냅·충돌은 기존 규칙 그대로다.
        /// </summary>
        public bool IsForcedMotionActive => forcedActive;
        /// <summary>마지막 강제 이동이 끝난 이유(진행 중이면 이전 값). 전투 상태가 매 프레임 읽는다(이벤트 재진입 없음).</summary>
        public ForcedMotionEnd LastForcedMotionEnd { get; private set; }
        /// <summary>강제 이동을 시작할 때마다 1씩 오른다. 끝난 이유가 어느 강제 이동의 것인지 구분할 때 쓴다.</summary>
        public int ForcedMotionSerial { get; private set; }
        /// <summary>현재(또는 마지막) 강제 이동이 지금까지 요청한 거리 m(곡선 기준). 실제 이동량은 충돌에 막히면 더 작다.</summary>
        public float ForcedMotionRequested => forcedCovered;
        /// <summary>현재(또는 마지막) 강제 이동에서 CharacterController가 실제로 움직인 수평 거리 m.</summary>
        public float ForcedMotionActual { get; private set; }
        /// <summary>마지막으로 시작한 점프의 발 높이(월드 y).</summary>
        public float LastJumpStartY { get; private set; }
        public bool ManualSimulation { get => manualSimulation; set => manualSimulation = value; }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            facingYaw = transform.eulerAngles.y;
            lastMoveDirection = Quaternion.Euler(0f, facingYaw, 0f) * Vector3.forward;
            ApplyTuningToController();
        }

        /// <summary>튜닝 에셋을 교체한다. 테스트와 런타임 조정에 사용한다.</summary>
        public void SetTuning(PlayerMovementTuning newTuning)
        {
            tuning = newTuning;
            ApplyTuningToController();
        }

        /// <summary>캡슐 치수를 튜닝 값에 맞춘다. 발 위치는 transform 원점이다.</summary>
        public void ApplyTuningToController()
        {
            if (tuning == null) return;
            if (controller == null) controller = GetComponent<CharacterController>();
            controller.height = tuning.height;
            controller.radius = tuning.radius;
            controller.skinWidth = tuning.skinWidth;
            controller.center = new Vector3(0f, tuning.height * 0.5f + tuning.skinWidth, 0f);
            controller.stepOffset = tuning.stepOffset;
            // CharacterController는 정확히 한계 각도인 경사를 막는다. 튜닝 값을 "이하 허용"으로 해석하도록 여유를 둔다(Q-009 임시 해석).
            controller.slopeLimit = tuning.slopeLimit + SlopeLimitInclusiveMargin;
            controller.minMoveDistance = 0f;
        }

        const float SlopeLimitInclusiveMargin = 1f;

        /// <summary>
        /// 아직 Simulate하지 않은 명령의 이동·달리기·점프 입력을 비운다(게임플레이 입력 제한 시작·해제 때). 락온 대상 기준점은 유지한다.
        /// 속도·공중·접지 상태는 바꾸지 않으므로 달리던 중이면 기존 감속 규칙으로 멈추고, 공중이면 기존 중력으로 착지한다.
        /// 즉시 정지·속도 초기화가 필요하면 <see cref="Teleport"/>를 쓴다.
        /// </summary>
        public void ClearPendingCommand()
        {
            command.move = Vector3.zero;
            command.sprint = false;
            command.jumpPressed = false;
            command.lockInput = Vector2.zero;
        }

        // ------------------------------------------------------------------ 강제 이동(Step 9, 요청서 7장)

        bool forcedActive;
        Vector3 forcedDirection;
        float forcedDistance, forcedDuration, forcedElapsed, forcedCovered;
        AnimationCurve forcedCurve;

        /// <summary>몸 방향(yaw, 도)을 즉시 정한다. 공격·회피 시작 방향 확정에 쓴다. 이동 속도·상태는 바꾸지 않는다.</summary>
        public void SetFacingImmediate(float yaw)
        {
            if (!float.IsFinite(yaw)) return;
            facingYaw = yaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            lastMoveDirection = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        }

        /// <summary>
        /// 강제 이동을 시작한다: duration 초 동안 direction(수평)으로 distance m. curve는 정규화 시간(0~1) → 정규화 거리(0~1)이며 null이면 등속이다.
        /// 프레임마다 누적 목표 거리의 차분만 움직이므로 프레임률과 하위 단계 수에 관계없이 같은 거리를 요청한다. 충돌에 막히면 실제 거리는 줄어든다(보상 이동 없음).
        /// 걸을 수 있는 지면(<see cref="IsGrounded"/>) 위에서만 시작하며 일반 지상 속도는 0으로 둔다(달리던 속도가 더해지지 않음). 시작했으면 true.
        /// 진행 중인 강제 이동이 있으면 <see cref="ForcedMotionEnd.Cancelled"/>로 끝내고 새로 시작한다.
        /// </summary>
        public bool BeginForcedMotion(Vector3 direction, float distance, float duration, AnimationCurve curve = null)
        {
            if (forcedActive) FinishForcedMotion(ForcedMotionEnd.Cancelled);
            direction.y = 0f;
            if (!grounded || !controller.enabled || !float.IsFinite(distance) || !float.IsFinite(duration) || distance <= 0f || duration <= 0f
                || direction.sqrMagnitude < 1e-8f || !float.IsFinite(direction.x) || !float.IsFinite(direction.z))
                return false;
            forcedActive = true;
            forcedDirection = direction.normalized;
            forcedDistance = distance;
            forcedDuration = duration;
            forcedElapsed = 0f;
            forcedCovered = 0f;
            ForcedMotionActual = 0f;
            forcedCurve = curve;
            ForcedMotionSerial++;
            LastForcedMotionEnd = ForcedMotionEnd.None;
            StopHorizontal();
            return true;
        }

        /// <summary>진행 중인 강제 이동을 끝낸다(취소). 지상이면 수평 속도를 0으로 둬 남는 속도·예약 이동이 없다. 공중이면 이미 일반 낙하 중이다.</summary>
        public void EndForcedMotion()
        {
            if (forcedActive) FinishForcedMotion(ForcedMotionEnd.Cancelled);
        }

        /// <summary>지상 수평 속도를 즉시 0으로 둔다(공격·회복·사망 시작 때 달리던 속도를 끊는다). 공중이면 아무것도 하지 않는다(낙하 규칙 유지).</summary>
        public void StopHorizontal()
        {
            if (!grounded) return;
            groundSpeed = 0f;
            horizontalVelocity = Vector3.zero;
        }

        void FinishForcedMotion(ForcedMotionEnd reason)
        {
            forcedActive = false;
            LastForcedMotionEnd = reason;
            if (reason == ForcedMotionEnd.LostGround)
            {
                // 지면을 벗어나면 정상 낙하로 돌아간다. 회피 속력(약 8.6m/s)이 공중으로 이어져 점프맵 거리가 늘지 않게 달리기 속력 이하로 자르고,
                // 코요테 점프도 주지 않는다(코요테는 걸어서 떨어질 때의 점프 규칙이다, 요청서 7장).
                horizontalVelocity = Vector3.ClampMagnitude(horizontalVelocity, tuning.runSpeed);
                airSpeedCap = LocomotionMath.AirSpeedCap(horizontalVelocity.magnitude, tuning);
                timeSinceGrounded = float.MaxValue;
                jumpUsed = true;
            }
            else if (grounded || reason == ForcedMotionEnd.Teleported)
            {
                groundSpeed = 0f;
                horizontalVelocity = Vector3.zero;
            }
        }

        float ForcedFraction(float u)
        {
            if (forcedCurve == null || forcedCurve.length == 0) return u;
            return u >= 1f ? 1f : Mathf.Clamp01(forcedCurve.Evaluate(u));
        }

        /// <summary>다음 Simulate에 쓸 명령. 점프 입력은 다음 Simulate 한 번에서만 처리되고 저장되지 않는다.</summary>
        public void SetCommand(PlayerCommand newCommand)
        {
            bool jump = command.jumpPressed || newCommand.jumpPressed;
            command = newCommand;
            command.jumpPressed = jump;
        }

        void Update()
        {
            if (!manualSimulation) Simulate(Time.deltaTime);
        }

        /// <summary>
        /// 한 번의 이동 처리에 쓰는 최대 시간 s. 프레임이 이보다 길면(히치) 같은 총 시간을 여러 단계로 나눠 처리한다.
        /// 한 단계의 지면 밀착 하강량이 0.5m 턱 높이에 이르지 않게 해 실제 낙하를 계단 하강으로 오인하지 않게 한다
        /// (달리기 기준 (2 + 6·tan45)·0.04 = 0.32m). 30fps(0.033s) 이하 프레임은 나누지 않는다.
        /// </summary>
        public const float MaxSimulationStep = 0.04f;
        const int MaxSubSteps = 20;

        /// <summary>
        /// 이동 처리. 수직 운동은 등가속도 해석해(y += v·dt − ½g·dt²)를 써서 프레임률과 관계없이
        /// 같은 점프 궤적을 따른다. dt가 <see cref="MaxSimulationStep"/>보다 길면 시간을 줄이지 않고 나눠서 처리한다.
        /// </summary>
        public void Simulate(float dt)
        {
            if (tuning == null || dt <= 0f || !controller.enabled)
            {
                // 이동을 처리하지 못한 프레임의 점프 입력은 버린다. 남기면 다음에 처리되는 프레임에서 점프 버퍼처럼 동작한다(DD-008).
                command.jumpPressed = false;
                return;
            }

            bool jumpPressed = command.jumpPressed;
            command.jumpPressed = false;

            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / MaxSimulationStep - 1e-4f), 1, MaxSubSteps);
            float stepDt = dt / steps;
            LastSubStepCount = steps;
            Vector3 start = transform.position;
            for (int i = 0; i < steps; i++)
                Step(stepDt, jumpPressed && i == 0); // 점프 입력은 첫 단계에서만 처리한다.
            Vector3 moved = transform.position - start;
            moved.y = 0f;
            actualHorizontalSpeed = moved.magnitude / dt;
        }

        /// <summary>마지막 Simulate에서 나눈 단계 수. 진단·테스트용.</summary>
        public int LastSubStepCount { get; private set; } = 1;

        void Step(float dt, bool jumpPressed)
        {
            if (!grounded) timeSinceGrounded += dt;

            // 점프: 이번 프레임에 새로 누른 입력만 처리한다. 착지 전 입력은 저장하지 않는다(점프 버퍼 없음).
            bool canJump = !jumpUsed && !forcedActive && (grounded || timeSinceGrounded <= tuning.coyoteTime);
            if (jumpPressed && canJump) StartJump();
            // 공중에서 시작된 하위 단계에 강제 이동이 남아 있으면(직전 단계에서 지면을 벗어남) 정상 낙하로 넘긴다.
            if (forcedActive && !grounded) FinishForcedMotion(ForcedMotionEnd.LostGround);

            bool lockMove = command.lockOn;
            if (!lockMove) hasLockMoveLocal = false;
            float lockStabilize = command.lockStabilizeDistance > 0f ? command.lockStabilizeDistance : DefaultLockStabilizeDistance;
            Vector3 move;
            if (lockMove)
            {
                // 락온: 방향 기준만 대상으로 바꾼다. 하위 단계마다 현재 위치에서 대상 방향을 다시 계산한다.
                move = LocomotionMath.TargetRelativeMove(command.lockInput, transform.position, command.lockTargetPosition, ref lockForward, lockStabilize);
            }
            else
            {
                move = command.move;
                move.y = 0f;
                if (move.sqrMagnitude > 1f) move.Normalize();
            }
            bool hasInput = move.sqrMagnitude > 1e-6f && !forcedActive;

            Vector3 displacement;
            if (grounded && forcedActive)
            {
                // 강제 이동: 누적 목표 거리의 차분만 움직인다(프레임률 독립). 일반 가감속·회전·락온 이동은 쓰지 않는다.
                forcedElapsed += dt;
                float u = Mathf.Clamp01(forcedElapsed / forcedDuration);
                float target = forcedDistance * ForcedFraction(u);
                float delta = Mathf.Max(0f, target - forcedCovered);
                forcedCovered = Mathf.Max(forcedCovered, target);
                groundSpeed = 0f;
                horizontalVelocity = forcedDirection * (delta / dt);
                // 경사를 따라 붙는 속도. 한 단계 0.45m 이하로 제한해 계단 내려가기 판정(0.5m)보다 큰 실제 낙하를 계단으로 오인하지 않게 한다(빠른 회피 튜닝 대비).
                float forcedStick = Mathf.Min(tuning.groundStickSpeed + (delta / dt) * Mathf.Tan(tuning.slopeLimit * Mathf.Deg2Rad), 0.45f / dt);
                verticalVelocity = 0f;
                displacement = forcedDirection * delta + Vector3.down * (forcedStick * dt);
            }
            else if (grounded)
            {
                float target = hasInput ? (command.sprint ? tuning.runSpeed : tuning.walkSpeed) * move.magnitude : 0f;
                if (hasInput)
                {
                    lastMoveDirection = lockMove ? move.normalized : StepMoveDirection(lastMoveDirection, move.normalized, dt);
                    if (lockMove) { lockMoveLocal = command.lockInput.normalized; hasLockMoveLocal = true; }
                }
                else if (lockMove && hasLockMoveLocal && groundSpeed > 0f)
                {
                    // 감속 중: 같은 대상 기준 방향을 현재 위치에서 다시 계산한다(고정 월드 방향이면 반경이 벌어진다).
                    lastMoveDirection = LocomotionMath.TargetRelativeMove(lockMoveLocal, transform.position, command.lockTargetPosition, ref lockForward, lockStabilize).normalized;
                }
                groundSpeed = LocomotionMath.StepGroundSpeed(groundSpeed, target, tuning, dt);
                horizontalVelocity = lastMoveDirection * groundSpeed;

                float stick = tuning.groundStickSpeed + groundSpeed * Mathf.Tan(tuning.slopeLimit * Mathf.Deg2Rad);
                verticalVelocity = 0f;
                // 락온 중에는 대상 중심 원의 현으로 이동해 A/D 반경을 유지한다. 속도(horizontalVelocity)는 접선 방향 × 지상 속력 그대로라
                // 가감속·점프 도약 속력의 의미가 바뀌지 않는다. 충돌은 CharacterController 결과를 따른다.
                Vector3 planar = lockMove
                    ? LocomotionMath.OrbitDisplacement(transform.position, command.lockTargetPosition, lastMoveDirection, groundSpeed * dt, lockStabilize)
                    : horizontalVelocity * dt;
                displacement = planar + Vector3.down * (stick * dt);
            }
            else
            {
                horizontalVelocity = LocomotionMath.StepAirVelocity(horizontalVelocity, move, airSpeedCap,
                    tuning.AirAcceleration, tuning.airDirectionMinSpeed, dt);
                float g = tuning.Gravity;
                // 가파른 면에 닿아 있으면 면 안쪽으로 미는 수평 속도를 없앤다. 남겨 두면 CharacterController가 면을 따라 위로 밀어 올린다.
                if (hadSteepContact) horizontalVelocity = RemoveIntoSurface(horizontalVelocity, steepContactNormal);
                if (hadSteepContact && verticalVelocity <= 0f)
                {
                    // 가파른 면 위에서 떨어지는 중: 면을 따라 내려가므로 수직 가속은 g·sin²θ이고, 내려간 만큼 면 바깥쪽으로 비켜난다.
                    displacement = SlideOnSteepSurface(horizontalVelocity * dt, g, dt, steepContactNormal);
                }
                else
                {
                    float dy = verticalVelocity * dt - 0.5f * g * dt * dt;
                    verticalVelocity = Mathf.Max(verticalVelocity - g * dt, -tuning.maxFallSpeed);
                    displacement = horizontalVelocity * dt + Vector3.up * dy;
                }
            }

            Vector3 before = transform.position;
            standingContactThisMove = false;
            hadSteepContact = false;
            CollisionFlags flags = controller.Move(displacement);
            Vector3 actual = transform.position - before;
            if (forcedActive) ForcedMotionActual += new Vector2(actual.x, actual.z).magnitude;
            if (!grounded && hadSteepContact && actual.y > displacement.y + 1e-4f)
            {
                // CharacterController가 가파른 면을 따라 위로 밀어 올린 만큼은 되돌린다(가파른 면으로 높이를 얻지 않음).
                // 바로 아래로 움직이면 가파른 면에 막히므로 면을 따라 내려간다.
                controller.Move(DownAlongSurface(actual.y - displacement.y, steepContactNormal));
                actual = transform.position - before;
            }

            bool wasGrounded = grounded;
            // 걸을 수 있는 면(경사 한계 이내)에 서 있을 때만 지상이다. 가파른 면에 아래가 닿은 것만으로는 지상이 아니므로
            // 점프 가능 상태와 코요테 시간이 회복되지 않고, 중력과 충돌 처리로 미끄러져 내려간다(Q-024).
            grounded = (flags & CollisionFlags.Below) != 0 && standingContactThisMove && verticalVelocity <= 0f;

            // 계단 하강: 지상 이동 중 바닥 접촉을 잃으면 가까운 아래 바닥에 붙인다. 점프 중이거나 낙차가 크면 실제 낙하다.
            if (!grounded && wasGrounded && !jumpUsed && verticalVelocity <= 0f && TrySnapToGround())
                grounded = true;

            if (!grounded)
            {
                if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
                    verticalVelocity = 0f; // 천장 충돌: 상승 중단

                // 아래가 막혀 실제로 내려가지 못했으면(가파른 면 사이의 틈 등) 내려간 만큼만 낙하 속도로 남긴다.
                // 막힌 채로 최대 낙하 속도까지 쌓이면 다음 이동량이 커져 틈에 더 세게 박힌다. 실제로 떨어지는 동안은 actual.y ≈ displacement.y라 영향이 없다.
                if ((flags & CollisionFlags.Below) != 0 && verticalVelocity < 0f && displacement.y < 0f)
                    verticalVelocity = Mathf.Max(verticalVelocity, Mathf.Min(0f, actual.y / dt));
            }

            // 받쳐짐: 지면은 아니지만 면에 닿아 있고 실제로 떨어지지 않는 상태. 틈에 끼면 접촉이 프레임마다 Below/Sides/없음으로 바뀌고
            // 높이가 몇 mm씩 흔들리므로(2026-12-11 측정), 최근 접촉 여부와 받쳐지기 시작한 뒤의 평균 하강 속도로 판단한다.
            // 접촉 없이 떨어지는 공중 상태는 접촉 유예 시간이 지나면 제외된다.
            bool touching = (flags & (CollisionFlags.Below | CollisionFlags.Sides)) != 0 || hadSteepContact;
            noContactTime = touching ? 0f : noContactTime + dt;
            if (grounded || noContactTime > SupportedRestTime || verticalVelocity > 0f)
            {
                supportedTime = 0f;
            }
            else
            {
                float y = transform.position.y;
                if (supportedTime <= 0f) supportAnchorY = y;
                supportAnchorY = Mathf.Max(supportAnchorY, y);
                bool falling = supportAnchorY - y > RestingFallSpeed * supportedTime + RestingDropTolerance;
                if (falling) { supportedTime = 0f; supportAnchorY = y; }
                else supportedTime += dt;
            }

            if (!grounded)
            {
                if ((flags & CollisionFlags.Sides) != 0)
                {
                    // 벽에 막힌 성분은 제거해 공중에서 속도가 벽 안쪽으로 쌓이지 않게 한다.
                    Vector3 actualPlanar = new Vector3(actual.x, 0f, actual.z) / dt;
                    if (actualPlanar.magnitude < horizontalVelocity.magnitude)
                        horizontalVelocity = actualPlanar;
                }
            }

            if (grounded && standingContactThisMove)
                lastSupportY = transform.position.y; // 윗면·경사면 위에 서 있던 마지막 발 높이

            if (grounded)
            {
                timeSinceGrounded = 0f;
                jumpUsed = false;
                verticalVelocity = 0f;
                if (!wasGrounded)
                {
                    groundSpeed = horizontalVelocity.magnitude;
                    if (groundSpeed > 1e-4f) lastMoveDirection = horizontalVelocity / groundSpeed;
                    Landed?.Invoke();
                }
            }
            else if (wasGrounded && !jumpUsed)
            {
                // 점프 없이 발판에서 떨어짐: 같은 공중 규칙 적용(임시 해석 Q-006), 코요테 시간 시작.
                timeSinceGrounded = 0f;
                verticalVelocity = 0f;
                airSpeedCap = LocomotionMath.AirSpeedCap(horizontalVelocity.magnitude, tuning);
                // 강제 이동 중 지면을 벗어남: 강제 이동을 끝내고 속력 상한·코요테 없음으로 정상 낙하한다.
                if (forcedActive) FinishForcedMotion(ForcedMotionEnd.LostGround);
            }

            if (forcedActive && grounded && forcedElapsed >= forcedDuration - 1e-6f)
                FinishForcedMotion(ForcedMotionEnd.Completed);

            UpdateFacing(hasInput ? move : Vector3.zero, dt, lockMove, lockStabilize);
        }

        /// <summary>마지막으로 바닥 스냅으로 내려간 거리 m. 진단·테스트용.</summary>
        public float LastSnapDistance { get; private set; }
        /// <summary>누적 바닥 스냅 횟수. 진단·테스트용.</summary>
        public int SnapCount { get; private set; }

        Vector3 StepMoveDirection(Vector3 current, Vector3 desired, float dt)
        {
            // Original: 입력 방향으로 즉시 바뀐다. 비교 옵션: 정지에 가까울 때만 즉시, 이동 중에는 몸 회전 속도로 돈다.
            if (!tuning.moveDirectionFollowsFacing || groundSpeed < MinTurnSpeed) return desired;
            float yaw = LocomotionMath.StepYaw(LocomotionMath.YawOf(current), LocomotionMath.YawOf(desired), tuning.TurnRate * dt);
            return Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        }

        const float MinTurnSpeed = 0.1f;
        static readonly RaycastHit[] SnapHits = new RaycastHit[8];

        bool standingContactThisMove;
        float lastSupportY;

        bool hadSteepContact;
        Vector3 steepContactNormal;

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // 걸을 수 있는 면(경사 한계 이내)은 캡슐 아래 반구로 닿았을 때만 서 있는 접촉이다.
            // 위를 향한 가파른 면(경사 한계 초과, 89도 미만)은 캡슐 어디에 닿든 가파른 면 접촉이다.
            float angle = Vector3.Angle(hit.normal, Vector3.up);
            if (angle <= controller.slopeLimit)
            {
                if (hit.point.y <= transform.position.y + controller.radius) standingContactThisMove = true;
            }
            else if (angle < 89f)
            {
                hadSteepContact = true;
                steepContactNormal = hit.normal;
            }
        }

        /// <summary>
        /// 가파른 면에 닿은 채 떨어질 때의 이동량. CharacterController는 아래로 움직일 때 가파른 면을 따라 미끄러지지 않고 멈추므로,
        /// 중력만으로 면을 따라 내려가게 한다(마찰 없는 경사: 수직 가속 g·sin²θ, 수평으로 cotθ만큼 비켜남).
        /// 수평 입력은 면 안쪽 성분만 없애고 위로 올라가는 성분은 만들지 않는다. 별도 미끄러짐 속도나 마찰 값은 없다(Q-024).
        /// </summary>
        static Vector3 RemoveIntoSurface(Vector3 horizontal, Vector3 normal)
        {
            Vector3 nh = new Vector3(normal.x, 0f, normal.z);
            if (nh.sqrMagnitude < 1e-6f) return horizontal;
            nh.Normalize();
            float into = Vector3.Dot(horizontal, nh);
            return into < 0f ? horizontal - nh * into : horizontal;
        }

        /// <summary>가파른 면을 따라 높이 drop만큼 내려가는 이동량.</summary>
        static Vector3 DownAlongSurface(float drop, Vector3 normal)
        {
            Vector3 n = normal.normalized;
            Vector3 nh = new Vector3(n.x, 0f, n.z);
            float sin = Mathf.Sqrt(Mathf.Clamp01(1f - n.y * n.y));
            if (nh.sqrMagnitude < 1e-6f || sin < 1e-3f) return Vector3.down * drop;
            return nh.normalized * (drop * n.y / sin) + Vector3.down * drop;
        }

        Vector3 SlideOnSteepSurface(Vector3 horizontal, float g, float dt, Vector3 normal)
        {
            Vector3 n = normal.normalized;
            Vector3 nh = new Vector3(n.x, 0f, n.z);
            float sin2 = Mathf.Clamp01(1f - n.y * n.y);
            if (nh.sqrMagnitude < 1e-6f || sin2 < 1e-4f)
            {
                float dy0 = verticalVelocity * dt - 0.5f * g * dt * dt;
                verticalVelocity = Mathf.Max(verticalVelocity - g * dt, -tuning.maxFallSpeed);
                return horizontal + Vector3.up * dy0;
            }
            nh.Normalize();
            float into = Vector3.Dot(horizontal, nh);
            if (into < 0f) horizontal -= nh * into;
            float gEff = g * sin2;
            float dy = verticalVelocity * dt - 0.5f * gEff * dt * dt;
            verticalVelocity = Mathf.Max(verticalVelocity - gEff * dt, -tuning.maxFallSpeed);
            float outward = -dy * n.y / Mathf.Sqrt(sin2); // 내려간 높이 × cotθ
            return horizontal + nh * outward + Vector3.up * dy;
        }

        bool TrySnapToGround()
        {
            float maxDistance = tuning.groundSnapDistance;
            if (maxDistance <= 0f) return false;
            // 모서리를 굴러 내려온 높이까지 포함해, 마지막으로 서 있던 면에서의 총 낙차가 스냅 거리 이내여야 한다.
            float alreadyDropped = Mathf.Max(0f, lastSupportY - transform.position.y);
            maxDistance -= alreadyDropped;
            if (maxDistance <= 0f) return false;
            float radius = controller.radius;
            Vector3 bottomSphere = transform.position + controller.center + Vector3.down * (controller.height * 0.5f - radius);
            float castRadius = radius * 0.95f;
            int count = Physics.SphereCastNonAlloc(bottomSphere, castRadius, Vector3.down, SnapHits,
                maxDistance + controller.skinWidth + (radius - castRadius), ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = SnapHits[i];
                if (hit.collider == controller || hit.distance <= 0f) continue;
                if (Vector3.Angle(hit.normal, Vector3.up) > controller.slopeLimit) continue;
                best = Mathf.Min(best, hit.distance);
            }
            if (best == float.MaxValue) return false;

            Vector3 before = transform.position;
            CollisionFlags flags = controller.Move(Vector3.down * (best + controller.skinWidth));
            if ((flags & CollisionFlags.Below) == 0)
            {
                controller.Move(before - transform.position); // 붙지 못하면 되돌리고 낙하로 처리한다.
                return false;
            }
            LastSnapDistance = before.y - transform.position.y;
            SnapCount++;
            return true;
        }

        void StartJump()
        {
            jumpUsed = true;
            grounded = false;
            verticalVelocity = tuning.JumpVelocity;
            airSpeedCap = LocomotionMath.AirSpeedCap(horizontalVelocity.magnitude, tuning);
            LastJumpStartY = transform.position.y;
            Jumped?.Invoke();
        }

        void UpdateFacing(Vector3 move, float dt, bool lockMove, float lockStabilize)
        {
            Vector3 faceDirection;
            if (lockMove && !(grounded && command.sprint && move.sqrMagnitude > 1e-6f))
            {
                // 락온(DD-023): 정지·걷기·공중은 대상을 본다. 지상에서 Shift로 달리는 동안만 아래 기본 규칙(이동 방향)을 쓴다.
                Vector3 toTarget = command.lockTargetPosition - transform.position;
                toTarget.y = 0f;
                faceDirection = toTarget.sqrMagnitude >= lockStabilize * lockStabilize ? toTarget : Vector3.zero;
            }
            else if (grounded)
                faceDirection = move; // 지상: 입력 방향을 바라본다. 입력이 없으면 마지막 방향 유지.
            else
                faceDirection = horizontalVelocity.magnitude >= tuning.airDirectionMinSpeed ? horizontalVelocity : Vector3.zero;

            if (faceDirection.sqrMagnitude > 1e-6f)
                facingYaw = LocomotionMath.StepYaw(facingYaw, LocomotionMath.YawOf(faceDirection), tuning.TurnRate * dt);
            transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);
        }

        /// <summary>위치와 방향을 즉시 바꾸고 속도·공중·점프 상태를 초기화한다(개발용 복귀, 구간 시작).</summary>
        public void Teleport(Vector3 position, float yaw)
        {
            // 유한하지 않은 좌표로 CharacterController를 다시 켜면 PhysX가 컨트롤러를 만들지 못하고 Editor가 종료될 수 있다.
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) || !float.IsFinite(yaw))
            {
                Debug.LogError($"[PlayerController] Teleport ignored: invalid position {position} / yaw {yaw}", this);
                return;
            }
            controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            controller.enabled = true;
            Physics.SyncTransforms();
            command = default;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            groundSpeed = 0f;
            actualHorizontalSpeed = 0f;
            supportedTime = 0f;
            noContactTime = 0f;
            grounded = false;
            jumpUsed = true; // 공중에서 시작하므로 착지 전 코요테 점프를 막는다.
            timeSinceGrounded = float.MaxValue;
            airSpeedCap = tuning != null ? tuning.airStandingMaxSpeed : 0f;
            facingYaw = yaw;
            lastSupportY = position.y;
            lastMoveDirection = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            lockForward = lastMoveDirection;
            hasLockMoveLocal = false;
            if (forcedActive) FinishForcedMotion(ForcedMotionEnd.Teleported);
            Teleported?.Invoke();
        }
    }
}
