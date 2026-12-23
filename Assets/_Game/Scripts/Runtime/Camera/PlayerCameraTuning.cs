using UnityEngine;

namespace AlicesLastHope.PlayerCamera
{
    /// <summary>
    /// 3인칭 카메라·근접 반투명 튜닝 값. 출처(기획 답변·임시)는 Docs/Systems/PlayerSystem.md 표를 따른다.
    /// 각도 기준: 0도 = 회전 중심과 같은 높이에서 수평, 양수 = 위에서 내려다봄.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Player/Camera Tuning", fileName = "PlayerCameraTuning")]
    public sealed class PlayerCameraTuning : ScriptableObject
    {
        [Header("궤도")]
        [Tooltip("회전 중심 높이: 발 기준 m. 기획 답변 1m(DD-011)를 앨리스 165cm에 맞춰 1.2m로 변경(DD-029, 2026-12-11 사용자 결정). 락온 중 앨리스 머리가 대상을 가리지 않게 한다.")]
        public float pivotHeight = 1.2f;
        [Tooltip("회전 중심에서 카메라까지 거리 m (기획 답변)")]
        [Min(0.1f)] public float distance = 3.2f;
        [Tooltip("수직 각도 하한 (기획 답변 -10)")]
        public float minPitch = -10f;
        [Tooltip("수직 각도 상한 (기획 답변 60)")]
        public float maxPitch = 60f;
        [Tooltip("기본 수직 각도 (기획 답변 15)")]
        public float defaultPitch = 15f;
        [Tooltip("시점 정리 시간 s (기획 답변)")]
        [Min(0.01f)] public float recenterTime = 0.2f;

        [Header("입력 (임시)")]
        [Tooltip("마우스 1픽셀당 회전 각도 (임시)")]
        [Min(0f)] public float mouseSensitivity = 0.1f;
        [Tooltip("마우스 상하 반전 (임시)")]
        public bool invertY;

        [Header("렌즈 (임시)")]
        [Range(10f, 120f)] public float fieldOfView = 60f;
        [Tooltip("카메라 충돌 반경보다 근접 평면 모서리가 작아지도록 작게 둔다 (임시)")]
        [Min(0.01f)] public float nearClipPlane = 0.05f;

        [Header("충돌 (임시)")]
        [Tooltip("충돌 판정 반경 m (임시)")]
        [Min(0.01f)] public float collisionRadius = 0.2f;
        [Tooltip("회전 중심에서 최소 거리 m (임시)")]
        [Min(0f)] public float minDistance = 0.3f;
        [Tooltip("장애물 해소 후 원래 거리로 돌아가는 시간 s (임시)")]
        [Min(0f)] public float collisionReturnTime = 0.3f;
        [Tooltip("벽에 가려질 때 카메라를 당기는 감쇠 시간 s (임시, Q-022). 0이면 한 프레임에 당긴다(기존). 값이 크면 부드럽지만 벽 안쪽이 잠깐 보일 수 있다.")]
        [Min(0f)] public float collisionPullInTime = 0f;

        [Header("근접 반투명")]
        [Tooltip("반투명이 시작되는 거리 m (기획 답변 1m). 회전 중심과 카메라 사이 거리 기준(임시 해석 Q-008).")]
        [Min(0f)] public float fadeStartDistance = 1f;
        [Tooltip("최소 불투명도에 도달하는 거리 m (임시)")]
        [Min(0f)] public float fadeFullDistance = 0.5f;
        [Tooltip("최소 불투명도 (임시)")]
        [Range(0f, 1f)] public float minOpacity = 0.3f;
        [Tooltip("불투명 1 ↔ 최소 불투명도 전환 시간 s (임시)")]
        [Min(0.001f)] public float fadeTime = 0.1f;

        public float ClampPitch(float pitch) => Mathf.Clamp(pitch, minPitch, maxPitch);

        /// <summary>거리별 목표 불투명도.</summary>
        public float TargetOpacity(float cameraDistance)
        {
            if (cameraDistance >= fadeStartDistance) return 1f;
            float t = Mathf.InverseLerp(fadeFullDistance, fadeStartDistance, cameraDistance);
            return Mathf.Lerp(minOpacity, 1f, t);
        }
    }
}
