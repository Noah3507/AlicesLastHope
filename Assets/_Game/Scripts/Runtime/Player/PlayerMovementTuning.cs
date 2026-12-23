using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 플레이어 이동·점프 튜닝 값. 각 값의 출처(명세·기획 답변·임시)는 Docs/Systems/PlayerSystem.md 표를 따른다.
    /// 기본값은 2026-12-09 기획 답변과 플레이어 조작 명세서(1127 ver) 기준이다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Player/Movement Tuning", fileName = "PlayerMovementTuning")]
    public sealed class PlayerMovementTuning : ScriptableObject
    {
        [Header("지상 이동")]
        [Tooltip("걷기 최고 속도 m/s (명세)")]
        [Min(0.01f)] public float walkSpeed = 3.5f;
        [Tooltip("달리기 최고 속도 m/s (명세)")]
        [Min(0.01f)] public float runSpeed = 6f;
        [Tooltip("정지→걷기 최고 속도 도달 시간 s (명세)")]
        [Min(0.001f)] public float walkAccelTime = 0.05f;
        [Tooltip("걷기→정지 시간 s (임시)")]
        [Min(0.001f)] public float walkDecelTime = 0.05f;
        [Tooltip("걷기→달리기 가속 시간 s (임시)")]
        [Min(0.001f)] public float walkToRunTime = 0.1f;
        [Tooltip("달리기→걷기 감속 시간 s (임시)")]
        [Min(0.001f)] public float runToWalkTime = 0.1f;
        [Tooltip("달리다 입력을 놓았을 때 걷기 속도까지의 감속 m/s². 0이면 걷기 감속(walkSpeed / walkDecelTime)을 쓴다.")]
        [Min(0f)] public float runStopDeceleration;
        [Tooltip("지상 180도 방향 전환 시간 s (기획 답변)")]
        [Min(0.001f)] public float turn180Time = 0.1f;
        [Tooltip("켜면 지상 이동 방향이 몸 회전과 같은 속도로 돌아간다. 끄면 입력 방향으로 즉시 바뀌고 몸만 turn180Time 동안 돈다(Original). 비교용 임시 옵션, Q-020.")]
        public bool moveDirectionFollowsFacing;

        [Header("점프")]
        [Tooltip("점프 높이 m (기획 답변)")]
        [Min(0.01f)] public float jumpHeight = 1f;
        [Tooltip("같은 높이로 돌아오기까지 체공 시간 s (기획 답변)")]
        [Min(0.01f)] public float jumpAirTime = 0.6f;
        [Tooltip("발판에서 떨어진 뒤 점프 가능한 시간 s (명세)")]
        [Min(0f)] public float coyoteTime = 0.1f;
        [Tooltip("최대 낙하 속도 m/s (임시). 점프 착지 속도(약 6.67m/s)보다 커야 점프 검증에 영향이 없다.")]
        [Min(1f)] public float maxFallSpeed = 30f;

        [Header("공중 이동")]
        [Tooltip("공중 가속 = 지상 걷기 가속 × 이 비율 (기획 답변 0.5)")]
        [Range(0f, 2f)] public float airAccelRatio = 0.5f;
        [Tooltip("켜면 공중 가속을 지상 가속과 무관하게 airAccelerationValue로 쓴다. 끄면 승인 규칙(지상 걷기 가속 × airAccelRatio)을 따른다. 비교용 잠정 예외, Q-023.")]
        public bool useIndependentAirAcceleration;
        [Tooltip("독립 공중 가속 m/s² (useIndependentAirAcceleration이 켜졌을 때만 사용, 임시 Q-023)")]
        [Min(0f)] public float airAccelerationValue = 35f;
        [Tooltip("제자리·저속 도약 시 공중 최대 수평 속도 m/s (기획 답변 3.5). 도약 속력이 이보다 빠르면 도약 속력이 상한이다(임시 해석 Q-004).")]
        [Min(0f)] public float airStandingMaxSpeed = 3.5f;
        [Tooltip("이 속도 미만이면 공중 이동 방향과 몸 방향을 갱신하지 않는다 m/s (임시)")]
        [Min(0f)] public float airDirectionMinSpeed = 0.1f;

        [Header("지형 (임시, 레벨 기준 미확정 Q-009)")]
        [Tooltip("넘을 수 있는 턱 높이 m (임시)")]
        [Min(0f)] public float stepOffset = 0.3f;
        [Tooltip("오를 수 있는 경사 각도 (임시)")]
        [Range(0f, 89f)] public float slopeLimit = 45f;
        [Tooltip("지상 유지용 기본 하강 속도 m/s (임시). 실제 하강 속도는 수평 속도 × tan(경사 제한)을 더한 값이다.")]
        [Min(0f)] public float groundStickSpeed = 2f;
        [Tooltip("지상에서 이동하다 바닥 접촉을 잃었을 때 이 거리 이내의 걸을 수 있는 바닥으로 붙인다 m (임시, Q-019). 계단 하강용이며 이보다 깊은 낙차는 실제 낙하로 처리한다. 점프 중에는 쓰지 않는다.")]
        [Min(0f)] public float groundSnapDistance = 0.35f;

        [Header("캡슐")]
        [Tooltip("캐릭터 높이 m. 최종 앨리스 165cm(DD-028). 기존 1127 명세 1.4칸은 초기 임시값. 시각 모델 키(PlayerPrototypeBuilder.VisualHeight)와 같아야 한다.")]
        [Min(0.1f)] public float height = 1.65f;
        [Tooltip("캡슐 반지름 m (임시)")]
        [Min(0.05f)] public float radius = 0.25f;
        [Tooltip("CharacterController skin width m (임시, 반지름의 10%)")]
        [Min(0.001f)] public float skinWidth = 0.025f;

        /// <summary>정지→걷기 가속도 m/s².</summary>
        public float GroundAcceleration => walkSpeed / walkAccelTime;
        /// <summary>공중 방향 전환·가속에 쓰는 가속도 m/s².</summary>
        public float AirAcceleration => useIndependentAirAcceleration ? airAccelerationValue : GroundAcceleration * airAccelRatio;
        public float Gravity => JumpMath.Gravity(jumpHeight, jumpAirTime);
        public float JumpVelocity => JumpMath.LaunchVelocity(jumpHeight, jumpAirTime);
        /// <summary>지상 회전 속도 deg/s.</summary>
        public float TurnRate => 180f / turn180Time;

        /// <summary>데이터 오류 목록. 비어 있으면 유효하다.</summary>
        public System.Collections.Generic.List<string> Validate()
        {
            var errors = new System.Collections.Generic.List<string>();
            if (runSpeed < walkSpeed) errors.Add("runSpeed must be >= walkSpeed");
            if (maxFallSpeed <= JumpVelocity) errors.Add("maxFallSpeed must exceed jump landing speed");
            if (radius * 2f > height) errors.Add("radius*2 must not exceed height");
            if (stepOffset > height) errors.Add("stepOffset must not exceed height");
            if (airStandingMaxSpeed > runSpeed) errors.Add("airStandingMaxSpeed should not exceed runSpeed");
            return errors;
        }
    }
}
