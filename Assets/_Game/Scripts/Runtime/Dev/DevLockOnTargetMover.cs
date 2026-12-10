using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 락온 대상 이동기. 왕복(두 점 사이) 또는 원 궤도(중심 주위)로 움직인다. 실제 적 AI가 아니다.
    /// 플레이어 락온 판정(-110)보다 먼저 움직여 같은 프레임의 대상 위치를 쓰게 한다.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class DevLockOnTargetMover : MonoBehaviour
    {
        public enum Mode { PingPong, Orbit }

        [SerializeField] Mode mode = Mode.PingPong;
        [SerializeField] bool moving = true;
        [Header("PingPong")]
        [SerializeField] Vector3 pointA;
        [SerializeField] Vector3 pointB;
        [Tooltip("m/s")]
        [SerializeField] float speed = 3f;
        [Header("Orbit")]
        [Tooltip("비우면 orbitCenter 위치를 쓴다. 지정하면 그 Transform(예: 플레이어) 주위를 돈다.")]
        [SerializeField] Transform orbitAround;
        [SerializeField] Vector3 orbitCenter;
        [SerializeField] float orbitRadius = 4f;
        [Tooltip("deg/s. 양수면 위에서 볼 때 시계 방향")]
        [SerializeField] float angularSpeed = 90f;

        float phase;
        Vector3 startPosition;

        public bool Moving { get => moving; set => moving = value; }
        public Mode CurrentMode => mode;

        public void ConfigurePingPong(Vector3 a, Vector3 b, float metersPerSecond)
        {
            mode = Mode.PingPong; pointA = a; pointB = b; speed = metersPerSecond;
        }

        public void ConfigureOrbit(Transform around, Vector3 center, float radius, float degreesPerSecond)
        {
            mode = Mode.Orbit; orbitAround = around; orbitCenter = center; orbitRadius = radius; angularSpeed = degreesPerSecond;
        }

        void Awake() => startPosition = transform.position;

        /// <summary>시작 위치·위상으로 되돌린다.</summary>
        public void ResetMotion()
        {
            phase = 0f;
            transform.position = startPosition;
        }

        void Update()
        {
            if (!moving) return;
            float dt = Time.deltaTime;
            if (mode == Mode.PingPong)
            {
                float length = Vector3.Distance(pointA, pointB);
                if (length < 1e-4f || speed <= 0f) return;
                phase += dt * speed / length;
                float t = Mathf.PingPong(phase, 1f);
                transform.position = Vector3.Lerp(pointA, pointB, t);
            }
            else
            {
                phase += dt * angularSpeed;
                Vector3 center = orbitAround != null ? orbitAround.position : orbitCenter;
                float y = transform.position.y;
                Vector3 offset = Quaternion.Euler(0f, phase, 0f) * Vector3.forward * orbitRadius;
                transform.position = new Vector3(center.x + offset.x, y, center.z + offset.z);
            }
        }
    }
}
