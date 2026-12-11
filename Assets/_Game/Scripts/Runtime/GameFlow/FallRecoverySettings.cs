using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 스테이지별 비정상 낙하 복구 설정(Q-012, T-11). 모든 값은 기획 확정 수치가 아닌 임시값이며 직접 플레이로 조정한다(DD-019).
    /// 초원 값을 다른 스테이지(거인의 방 등 높은 가구·의도된 낙하가 있는 곳)에 그대로 쓰지 않고 스테이지마다 에셋을 따로 둔다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Game Flow/Fall Recovery Settings", fileName = "FallRecoverySettings")]
    public sealed class FallRecoverySettings : ScriptableObject
    {
        [Header("복구 조건 [임시 Q-012, Q-056, Q-057]")]
        [Tooltip("발 높이가 이 값(월드 y) 아래면 맵 하한 이탈로 보고 복구한다. 초원 정상 지형 최저점보다 충분히 낮아야 한다.")]
        public float killHeight = -10f;
        [Tooltip("자유 낙하(어떤 면에도 닿지 않은 공중) 시간으로도 복구할지. 경사 미끄러짐·뿌리 사이 받쳐짐은 접촉이 있어 세지 않는다.")]
        public bool useFreeFallRecovery = true;
        [Tooltip("자유 낙하가 이 시간 s 이상 계속되면 복구한다(기존 계획의 공중 4초).")]
        [Min(0.5f)] public float freeFallRecoveryTime = 4f;

        [Header("안전 위치 기록 [임시 Q-054, Q-055]")]
        [Tooltip("걸을 수 있는 지면(IsGrounded)에 연속으로 이 시간 s 이상 서 있어야 안전 위치로 기록한다.")]
        [Min(0f)] public float stableGroundTime = 0.3f;
        [Tooltip("안전 위치 후보 검사 간격 s(물리 질의 횟수 제한).")]
        [Min(0f)] public float safeSampleInterval = 0.1f;
        [Tooltip("위험 영역(토끼굴 중심 등)에서 이 수평 반경 m 안은 안전 위치로 기록하지 않는다.")]
        [Min(0f)] public float hazardExcludeRadius = 3f;
        [Tooltip("후보 위치 중심 아래로 걸을 수 있는 바닥을 찾는 거리 m(발 높이 기준).")]
        [Min(0.05f)] public float groundProbeDistance = 0.4f;

        [Header("복구 동작 [임시 Q-058, Q-059]")]
        [Tooltip("순간 이동 때 발을 바닥에서 띄우는 높이 m. 바닥과 겹친 채 다시 켜지지 않게 한다.")]
        [Min(0f)] public float teleportLift = 0.05f;
        [Tooltip("순간 이동 뒤 복구용 입력 제한을 유지하는 시간 s.")]
        [Min(0f)] public float postRecoveryInputHold = 0.2f;

        [Header("반복 복구 방지 [임시 Q-012]")]
        [Tooltip("이 시간 s 안에 같은 지점으로 반복 복구하면 반복으로 센다.")]
        [Min(0.1f)] public float repeatWindow = 5f;
        [Tooltip("같은 지점으로 이 횟수 이상 반복 복구하면 그 지점을 버리고 다음 대체 위치(스폰)를 쓴다. 스폰도 반복이면 실패 상태로 멈춘다.")]
        [Min(1)] public int repeatLimit = 2;
        [Tooltip("같은 지점으로 보는 거리 m.")]
        [Min(0.01f)] public float samePointDistance = 0.5f;

        public static FallRecoverySettings CreateDefault()
        {
            var s = CreateInstance<FallRecoverySettings>();
            s.name = "FallRecoverySettings (runtime default)";
            s.hideFlags = HideFlags.DontSave;
            return s;
        }
    }
}
