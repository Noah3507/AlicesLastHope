using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 적 공용 넉백 계산(Step 16). 맞은 뒤 몇 m를 얼마 동안 밀릴지만 정하고, 실제 이동은 각 적이 자기 CharacterController 이동에 한 번만 더한다.
    /// 방향은 공격자에서 멀어지는 수평 방향(플레이어 넉백과 같은 규칙)이다. 다시 맞으면 남은 밀림을 버리고 새로 시작한다(쌓이지 않음).
    /// </summary>
    public struct EnemyKnockback
    {
        float distance, duration, elapsed;

        public bool Active { get; private set; }
        public Vector3 Direction { get; private set; }

        /// <summary>유효 피해(Applied)에만 시작한다. 시간은 경직보다 길 수 없다.</summary>
        public void Begin(in DamageInfo info, DamageResult result, Transform self, float scale, float hitStun)
        {
            Stop();
            float d = info.knockbackDistance * scale;
            float t = Mathf.Min(info.knockbackDuration, hitStun);
            if (result != DamageResult.Applied || !(d > 0f) || !(t > 0f)) return;
            Direction = CombatMath.KnockbackDirection(info.origin, self.position, self.eulerAngles.y, info.source != null);
            distance = d;
            duration = t;
            elapsed = 0f;
            Active = true;
        }

        public void Stop() => Active = false;

        /// <summary>이번 프레임에 밀 수평 이동량 m. 처음에 빠르고 끝에서 느려진다. 합은 프레임률과 무관하게 거리와 같다.</summary>
        public Vector3 Step(float dt)
        {
            if (!Active || !(dt > 0f)) return Vector3.zero;
            float before = Eased(elapsed / duration);
            elapsed += dt;
            float after = Eased(elapsed / duration);
            if (elapsed >= duration) Active = false;
            return Direction * (distance * (after - before));
        }

        static float Eased(float u)
        {
            float r = 1f - Mathf.Clamp01(u);
            return 1f - r * r;
        }
    }
}
