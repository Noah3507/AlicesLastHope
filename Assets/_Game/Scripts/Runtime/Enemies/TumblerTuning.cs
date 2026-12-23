using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 비눗방울 오뚝이 조정 데이터(Step 14). 규칙 값은 최종 구현 요청서(1208 명세 + D1~D8) 기준이고, [임시]는 명세에 없어 정한 값이다(Q-132).
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Enemies/Tumbler Tuning", fileName = "TumblerTuning")]
    public sealed class TumblerTuning : ScriptableObject
    {
        [Header("체력·감지")]
        public int maxHealth = 40;
        public float detectRange = 10f;
        public float loseRange = 14f;
        [Tooltip("[임시] 감지·해제 높이 차 m(아기 인형과 같음).")]
        public float detectHeight = 2f;
        public float loseHeight = 3f;

        [Header("이동(통통 뛰기)")]
        public float hopDistance = 0.8f;
        public float hopPeriod = 0.5f;
        [Tooltip("시각 모델만 뜨는 높이 m. 충돌체는 지면에 붙어 있다.")]
        public float hopHeight = 0.3f;
        [Tooltip("움츠림·착지 시간 s. 나머지가 공중(수평 이동) 구간이다.")]
        public float hopCrouch = 0.08f;
        public float hopLand = 0.08f;
        public float turnSpeed = 180f;

        [Header("공격 준비")]
        public float attackStartRange = 4f;
        [Tooltip("방향 전환 중 공격 시작 거리보다 이만큼 더 멀어지면 다시 접근한다.")]
        public float attackLeaveMargin = 0.5f;
        [Tooltip("[임시] 공격 시작 높이 띠(앨리스 발 − 오뚝이 발) m.")]
        public float attackHeightMin = -1f;
        public float attackHeightMax = 1f;
        public float turnDoneAngle = 3f;
        public float turnMaxTime = 1f;
        public float windup = 0.6f;

        [Header("비눗방울 브레스")]
        public int damage = 10;
        public float breathDuration = 1f;
        public float breathReach = 5f;
        public float breathSpeed = 10f;
        public float breathHalfAngle = 20f;
        [Tooltip("논리 원점: 루트 축에서 입까지의 수평 거리(모델 실측 0.39).")]
        public float mouthForward = 0.39f;
        [Tooltip("논리 원점 높이(앨리스 몸 중심 0.85). 보이는 입 높이는 0.63이다.")]
        public float breathOriginHeight = 0.85f;
        public float rest = 1.5f;

        [Header("피격·사망")]
        public float hitStun = 0.4f;
        [Tooltip("넉백 거리 배율(플레이어 공격 데이터의 거리에 곱함). 무거운 몸이라 아기 인형보다 덜 밀린다.")]
        public float knockbackScale = 0.7f;
        public float deathDuration = 1f;
        public float fadeDuration = 0.8f;

        [Header("지형 [임시: 아기 인형과 같음]")]
        public float gravity = 20f;
        public float maxFallSpeed = 20f;
        public float minSurfaceGap = 0.05f;
        public float shedSpeed = 1.6f;
        public float groundProbeAhead = 0.5f;
        public float maxStepDown = 0.45f;
        public float fallRecoverDepth = 5f;

        public EnemyGroundSettings Ground => new()
        {
            gravity = gravity, maxFallSpeed = maxFallSpeed, groundProbeAhead = groundProbeAhead, maxStepDown = maxStepDown, fallRecoverDepth = fallRecoverDepth,
        };

        public float HopAir => Mathf.Max(1e-3f, hopPeriod - hopCrouch - hopLand);

        /// <summary>브레스 시작 뒤 t초의 도달 길이: min(속도 × t, 최대 길이).</summary>
        public float BreathLength(float t) => t > 0f ? Mathf.Min(breathSpeed * t, breathReach) : 0f;

        /// <summary>Hop 시작부터 t초까지 뛴 누적 수평 거리. 공중 구간에서만 늘고 한 번에 hopDistance다.</summary>
        public float HopTravel(float t)
        {
            if (!(t > 0f)) return 0f;
            float period = Mathf.Max(1e-3f, hopPeriod);
            float cycles = Mathf.Floor(t / period);
            return hopDistance * (cycles + Mathf.Clamp01((t - cycles * period - hopCrouch) / HopAir));
        }
    }
}
