using UnityEngine;

namespace AlicesLastHope.LockOn
{
    /// <summary>
    /// 플레이어 쪽 락온 조작감·표시 값. 진입 0.2초만 명세 값이고 나머지는 플레이 테스트로 조정할 초기값이다(Q-029, DD-019 절차).
    /// 부동소수점 허용 오차 같은 기술 상수는 코드(<see cref="LockOnMath"/>)에 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Lock-On/Tuning", fileName = "LockOnTuning")]
    public sealed class LockOnTuning : ScriptableObject
    {
        [Header("판정 기준 (임시 Q-028)")]
        [Tooltip("가시성 Raycast와 거리 측정 시작점: 플레이어 발(루트) 기준 높이 m. 앨리스 가슴 높이(165cm 기준 약 1.2m, DD-028). 계단 보정이 적용되는 CameraPivot이 아니라 루트를 쓴다.")]
        [Min(0f)] public float eyeHeight = 1.2f;

        [Header("카메라 전환")]
        [Tooltip("락온 진입 시 카메라가 대상 쪽으로 도는 시간 s (명세 0.2)")]
        [Min(0.01f)] public float enterTime = 0.2f;
        [Tooltip("대상 전환 시 카메라 전환 시간 s (임시)")]
        [Min(0.01f)] public float switchTime = 0.2f;

        [Header("카메라 추적 (임시)")]
        [Tooltip("진입 뒤 yaw 추적 SmoothDampAngle 시간 s")]
        [Min(0.001f)] public float yawSmoothTime = 0.12f;
        [Tooltip("yaw 추적 SmoothDampAngle의 maxSpeed deg/s. 엄격한 각속도 상한은 아니다.")]
        [Min(1f)] public float yawMaxSpeed = 720f;
        [Tooltip("yaw 추적 선행 보정 비율. 목표 yaw 변화 속도 × yawSmoothTime만큼 앞서 따라가 원 궤도 이동·이동 대상에서 생기는 일정한 지연을 없앤다. 0이면 끈다.")]
        [Range(0f, 1f)] public float yawLeadFactor = 1f;
        [Tooltip("선행 보정에 쓰는 목표 yaw 변화 속도의 저역 통과 시간 s")]
        [Min(0.001f)] public float yawRateFilterTime = 0.1f;
        [Tooltip("상하 각도 추적 SmoothDamp 시간 s")]
        [Min(0.001f)] public float pitchSmoothTime = 0.2f;
        [Tooltip("카메라 반경 전환 SmoothDamp 시간 s")]
        [Min(0.001f)] public float radiusSmoothTime = 0.3f;
        [Tooltip("락온 중 선호 상하 각도 (기본 카메라 15도와 같음)")]
        public float preferredPitch = 15f;
        [Tooltip("대상 세로 범위가 들어가야 하는 화면 세로 비율(중앙 기준). 0.8이면 위아래 10%씩 여백")]
        [Range(0.1f, 1f)] public float verticalSafeFraction = 0.8f;
        [Tooltip("상하 각도 후보를 바꾸지 않는 차이 deg. 후보 사이 떨림 방지")]
        [Min(0f)] public float pitchHysteresis = 1.5f;
        [Tooltip("수평 거리가 이보다 가까우면 카메라 목표 yaw를 갱신하지 않고 직전 값을 쓴다 m")]
        [Min(0.01f)] public float cameraYawStabilizeDistance = 0.6f;

        [Header("이동 (임시)")]
        [Tooltip("수평 거리가 이보다 가까우면 대상 기준 방향을 갱신하지 않고 직전 값을 쓴다 m. 접근을 막는 거리가 아니다.")]
        [Min(0.01f)] public float moveStabilizeDistance = 0.3f;

        [Header("마커 (임시)")]
        [Tooltip("1080p 기준 마커 지름 px. 화면 높이에 비례한다.")]
        [Min(1f)] public float markerSize = 28f;
        [Tooltip("가려진 채 락온이 유지될 때 마커 불투명도")]
        [Range(0f, 1f)] public float occludedMarkerAlpha = 0.4f;
    }
}
