using AlicesLastHope.Player;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 이동 튜토리얼 종료선(4단계, DD-036). 아트 담당자의 `trig_UI_off_halfway` 마커 위치에 세운 수직 평면을
    /// 플레이어가 진행 방향(이 오브젝트의 forward)으로 처음 넘으면 진행 상태에 튜토리얼 완료를 기록한다.
    /// 판정은 이전 프레임 위치 → 현재 위치 선분과 평면의 교차로 한다. 그래서 저fps의 큰 이동도 놓치지 않고, 통로 어디로 지나가도(좌우 끝·점프 중) 인정한다.
    /// 교차점이 좌우 반폭(비대칭)과 높이 범위 안일 때만 인정한다. 순간 이동(낙하 복구·개발 도구, <see cref="PlayerController.Teleported"/>)은
    /// 이전 위치를 새 위치로 바꿔 넘은 것으로 보지 않는다. 표시(Chapter0HudPresenter)가 꺼져 있어도 기록한다.
    /// 마커 자체는 수정하지 않는다. 반폭·높이 범위는 Unity 측정값에 여유를 더한 임시값이다(Docs/Story/Chapter0_Spec.md T-06).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0TutorialEndLine : MonoBehaviour
    {
        [SerializeField] Chapter0Director director;
        [SerializeField] PlayerController player;
        [Tooltip("진행 방향 기준 오른쪽(transform.right) 반폭 m [임시: 측정 벽까지 6.78 + 여유].")]
        [Min(0f)] [SerializeField] float rightHalfWidth = 8f;
        [Tooltip("진행 방향 기준 왼쪽 반폭 m [임시: 측정 벽까지 5.22 + 여유].")]
        [Min(0f)] [SerializeField] float leftHalfWidth = 6.5f;
        [Tooltip("평면 원점 아래로 인정하는 높이 m [임시].")]
        [Min(0f)] [SerializeField] float heightBelow = 3f;
        [Tooltip("평면 원점 위로 인정하는 높이 m [임시: 점프 1m 포함].")]
        [Min(0f)] [SerializeField] float heightAbove = 3.5f;

        Vector3 previous;
        bool hasPrevious;
        PlayerController subscribedPlayer;

        public float RightHalfWidth => rightHalfWidth;
        public float LeftHalfWidth => leftHalfWidth;
        public float HeightBelow => heightBelow;
        public float HeightAbove => heightAbove;
        public PlayerController Player => player;
        public Chapter0Director Director => director;

        public void Configure(Chapter0Director stageDirector, PlayerController target)
        {
            director = stageDirector;
            player = target;
            if (isActiveAndEnabled) { Subscribe(); hasPrevious = false; }
        }

        void OnEnable()
        {
            hasPrevious = false;
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
            hasPrevious = false;
        }

        void Subscribe()
        {
            Unsubscribe();
            if (player == null) return;
            subscribedPlayer = player;
            player.Teleported += OnTeleported;
        }

        void Unsubscribe()
        {
            if (subscribedPlayer != null) subscribedPlayer.Teleported -= OnTeleported;
            subscribedPlayer = null;
        }

        void OnTeleported()
        {
            // 순간 이동은 통과로 보지 않는다: 이전 위치를 이동한 뒤 위치로 바꾼다.
            if (player == null) { hasPrevious = false; return; }
            previous = player.transform.position;
            hasPrevious = true;
        }

        void LateUpdate()
        {
            if (player == null) { hasPrevious = false; return; }
            if (subscribedPlayer != player) Subscribe();
            Vector3 current = player.transform.position;
            if (hasPrevious && director != null)
            {
                var progress = director.Progress;
                if (progress != null && !progress.MoveTutorialDone && Crosses(previous, current))
                    progress.MarkMoveTutorialDone();
            }
            previous = current;
            hasPrevious = true;
        }

        /// <summary>이 종료선 설정으로 선분 a→b가 진행 방향으로 넘는지.</summary>
        public bool Crosses(Vector3 a, Vector3 b) =>
            SegmentCrosses(a, b, transform.position, transform.forward, leftHalfWidth, rightHalfWidth, heightBelow, heightAbove);

        /// <summary>
        /// 선분 a→b가 origin을 지나고 수평 진행 방향 forward를 법선으로 하는 수직 평면을 뒤(-)에서 앞(+)으로 넘는지.
        /// 교차점의 오른쪽(+right) 거리 ≤ rightHalf, 왼쪽 거리 ≤ leftHalf, 높이 origin.y - below ~ origin.y + above일 때만 true.
        /// 앞→뒤로 돌아가는 선분, 평면에 닿지 않는 선분, 길이 0 선분은 false.
        /// </summary>
        public static bool SegmentCrosses(Vector3 a, Vector3 b, Vector3 origin, Vector3 forward,
            float leftHalf, float rightHalf, float below, float above)
        {
            Vector3 n = new Vector3(forward.x, 0f, forward.z);
            if (n.sqrMagnitude < 1e-8f) return false;
            n.Normalize();
            float da = Vector3.Dot(a - origin, n);
            float db = Vector3.Dot(b - origin, n);
            if (!(da < 0f && db >= 0f)) return false;
            float t = da / (da - db);
            Vector3 p = a + (b - a) * t;
            Vector3 right = new Vector3(n.z, 0f, -n.x);
            float lateral = Vector3.Dot(p - origin, right);
            if (lateral > rightHalf || lateral < -leftHalf) return false;
            float dy = p.y - origin.y;
            return dy >= -below && dy <= above;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.6f);
            Vector3 o = transform.position;
            Vector3 n = transform.forward; n.y = 0f;
            if (n.sqrMagnitude < 1e-6f) return;
            n.Normalize();
            Vector3 r = new Vector3(n.z, 0f, -n.x);
            Vector3 c = o + r * (rightHalfWidth - leftHalfWidth) * 0.5f + Vector3.up * (heightAbove - heightBelow) * 0.5f;
            Gizmos.matrix = Matrix4x4.TRS(c, Quaternion.LookRotation(n), Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(leftHalfWidth + rightHalfWidth, heightAbove + heightBelow, 0.05f));
        }
    }
}
