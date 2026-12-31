using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>막는 동작의 시간 진행(판정과 무관). Weight는 막는 자세의 비율, Impact는 밀린 자세의 비율이다.</summary>
    public sealed class ParryGuardTimeline
    {
        enum Phase { Idle, Raise, Hold, Lower }

        Phase phase;
        float time, duration, from, impactTime, impactScale;
        bool impact;

        public float Weight { get; private set; }
        public float Impact { get; private set; }
        public bool IsActive => phase != Phase.Idle;

        /// <summary>우클릭이 받아들여졌다. 내리던 중이면 그 높이에서 다시 들어 올린다.</summary>
        public void Press(ParryGuardMotionData d)
        {
            impact = false;
            Impact = 0f;
            Enter(Phase.Raise, d.raise);
        }

        /// <summary>패링에 성공했다. 막 누른 직후라도 숟가락이 이미 막고 있어야 하므로 바로 막는 자세가 된다. scale은 밀리는 정도.</summary>
        public void Hit(ParryGuardMotionData d, float scale = 1f)
        {
            Weight = 1f;
            impact = true;
            impactTime = 0f;
            impactScale = scale;
            Enter(Phase.Hold, d.successHold);
        }

        /// <summary>다른 행동이 시작돼 빨리 내린다.</summary>
        public void Cancel(ParryGuardMotionData d)
        {
            if (phase == Phase.Idle || (phase == Phase.Lower && duration - time <= d.cancel)) return;
            Enter(Phase.Lower, d.cancel);
        }

        public void Stop()
        {
            phase = Phase.Idle;
            impact = false;
            Weight = Impact = 0f;
        }

        public void Tick(ParryGuardMotionData d, float dt)
        {
            if (phase == Phase.Idle) return;
            time += dt;
            if (phase == Phase.Raise && time >= duration)
            {
                float over = time - duration;
                Enter(Phase.Hold, Mathf.Max(0f, d.hold - d.raise));
                Weight = 1f;
                time = over;
            }
            if (phase == Phase.Hold && time >= duration)
            {
                float over = time - duration;
                Enter(Phase.Lower, d.lower);
                time = over;
            }
            if (phase == Phase.Raise) Weight = Mathf.Lerp(from, 1f, EaseOut(time / duration));
            else if (phase == Phase.Lower)
            {
                if (time >= duration) { Stop(); return; }
                Weight = Mathf.Lerp(from, 0f, Mathf.SmoothStep(0f, 1f, time / duration));
            }

            if (!impact) return;
            impactTime += dt;
            if (impactTime < d.impactIn) Impact = impactScale * EaseOut(impactTime / d.impactIn);
            else if (impactTime < d.impactIn + d.impactOut) Impact = impactScale * (1f - Mathf.SmoothStep(0f, 1f, (impactTime - d.impactIn) / d.impactOut));
            else { Impact = 0f; impact = false; }
        }

        void Enter(Phase next, float length)
        {
            phase = next;
            time = 0f;
            duration = length;
            from = Weight;
        }

        static float EaseOut(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - t * t * t;
        }
    }
}
