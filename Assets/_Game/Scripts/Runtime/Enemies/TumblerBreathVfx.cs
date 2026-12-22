using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 비눗방울 브레스 연출(Step 14, V201·V202). 파티클은 피해를 만들지 않는다. 방출 위치는 보이는 입, 방향은 고정된 공격 방향이다(몸 기울기 무시).
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class TumblerBreathVfx : MonoBehaviour
    {
        [SerializeField] ParticleSystem bubbles;
        [SerializeField] Transform mouth;

        Vector3 direction = Vector3.forward;

        public ParticleSystem Bubbles => bubbles;
        public bool Emitting { get; private set; }

        public void Configure(ParticleSystem ps, Transform mouthMarker)
        {
            bubbles = ps;
            mouth = mouthMarker;
        }

        public void Begin(Vector3 dir, TumblerTuning tuning)
        {
            if (bubbles == null) return;
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ApplyTuning(bubbles, tuning);
            direction = dir;
            Follow();
            Emitting = true;
            bubbles.Play(true);
        }

        /// <summary>방출만 즉시 멈춘다. 이미 나온 방울은 짧게 날아가다 사라진다(피해 없음).</summary>
        public void End()
        {
            if (!Emitting) return;
            Emitting = false;
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        public void StopAndClear()
        {
            Emitting = false;
            if (bubbles != null) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void LateUpdate()
        {
            if (Emitting) Follow();
        }

        void Follow()
        {
            if (mouth != null) transform.position = mouth.position;
            transform.rotation = Quaternion.LookRotation(direction);
        }

        /// <summary>파티클의 각도·속도·수명·방출 시간을 판정 데이터에 맞춘다(보이는 범위 = 실제 범위). 멈춘 상태에서 부른다.</summary>
        public static void ApplyTuning(ParticleSystem ps, TumblerTuning t)
        {
            var main = ps.main;
            main.duration = t.breathDuration;
            main.startSpeed = t.breathSpeed;
            main.startLifetime = t.breathReach / t.breathSpeed;
            var shape = ps.shape;
            shape.angle = t.breathHalfAngle;
        }
    }
}
