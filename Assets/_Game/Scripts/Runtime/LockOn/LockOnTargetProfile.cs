using UnityEngine;

namespace AlicesLastHope.LockOn
{
    /// <summary>
    /// 락온 대상 종류별 규칙. 일반 적과 보스가 같은 락온 시스템을 쓰되 거리·화면·카메라 규칙을 대상별로 나눈다(DD-022, DD-024).
    /// 출처: [기획자 답변 2026-12-10] 10m·15m/3초·가림 2초, 유니콘 거리 제한 없음·카메라 6m.
    /// 화면 밖 최초 락온은 [개발자 지정 임시 구현](Q-026).
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Lock-On/Target Profile", fileName = "LockOnTargetProfile")]
    public sealed class LockOnTargetProfile : ScriptableObject
    {
        [Header("최초 락온")]
        [Tooltip("최초 락온·대상 전환에 거리 제한을 쓴다. 유니콘(임시 보스)은 끈다(기획자 답변).")]
        public bool useInitialDistanceLimit = true;
        [Tooltip("최초 락온 가능 거리 m. 앨리스 가슴 기준점과 대상 기준점 사이 3D 거리(임시 Q-028). 명세 10칸.")]
        [Min(0f)] public float initialLockDistance = 10f;
        [Tooltip("최초 락온에 화면 안이 필요하다. 끄면 화면 안의 정상 후보가 없을 때만 화면 밖에서도 고를 수 있다(임시 Q-026).")]
        public bool requireOnScreenForInitialLock = true;

        [Header("자동 해제")]
        [Tooltip("거리 해제를 쓴다. 유니콘(임시 보스)은 끈다(기획자 답변).")]
        public bool useDistanceRelease = true;
        [Tooltip("이 거리 이상이 releaseTime을 넘게 이어지면 해제 m (명세 15칸).")]
        [Min(0f)] public float releaseDistance = 15f;
        [Tooltip("거리 해제까지 시간 s. 이 시간을 '초과'하면 해제한다(명세 3초).")]
        [Min(0f)] public float releaseTime = 3f;
        [Tooltip("장애물에 연속으로 가려진 시간이 이 값에 이르면 해제 s (명세 2초).")]
        [Min(0f)] public float occlusionReleaseTime = 2f;

        [Header("카메라")]
        [Tooltip("락온 중 카메라 반경 m. 0 이하면 기본 카메라 거리(PlayerCameraTuning.distance)를 쓴다. 유니콘 6m는 임시(Q-027).")]
        public float cameraRadius = 0f;
        [Tooltip("카메라 상하 각도 조정에 쓰는 대상의 세로 범위 m. 기준점을 중심으로 위아래 절반씩(임시).")]
        [Min(0f)] public float framingHeight = 1.4f;

        /// <summary>유효하지 않은 값 목록. 비어 있으면 유효하다.</summary>
        public System.Collections.Generic.List<string> Validate()
        {
            var errors = new System.Collections.Generic.List<string>();
            if (useInitialDistanceLimit && useDistanceRelease && releaseDistance < initialLockDistance)
                errors.Add("releaseDistance should be >= initialLockDistance");
            if (useDistanceRelease && releaseTime <= 0f) errors.Add("releaseTime must be > 0");
            if (occlusionReleaseTime <= 0f) errors.Add("occlusionReleaseTime must be > 0");
            return errors;
        }
    }
}
