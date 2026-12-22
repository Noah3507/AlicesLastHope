using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>지상 이동 수치(적 조정 데이터에서 넘긴다).</summary>
    public struct EnemyGroundSettings
    {
        public float gravity, maxFallSpeed, groundProbeAhead, maxStepDown, fallRecoverDepth;
    }

    /// <summary>
    /// 지상 적 공용 이동 부품(Step 14, 순수 C#). CharacterController 이동·중력·앞쪽 지지면 확인·머리 위 대상 감지·낙하 복구를 맡는다.
    /// 아기 인형에서 검증한 방식과 같다(탐침 시작 높이 = 단 높이 + 경사 한계로 오를 수 있는 높이). 지금은 오뚝이만 쓴다. 아기 인형 코드는 바꾸지 않았다.
    /// </summary>
    public sealed class EnemyGroundMotor
    {
        /// <summary>머리 위 판정 높이 여유 m(앨리스 캡슐 밑 반구가 윗 반구 옆면에 걸리는 높이 포함).</summary>
        const float TopContactTolerance = 0.25f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        readonly Transform root;
        readonly CharacterController body;
        readonly EnemyGroundSettings settings;
        readonly LayerMask groundMask;
        float verticalSpeed;
        Vector3 lastSafePosition;
        bool hasSafePosition;

        public EnemyGroundMotor(CharacterController body, EnemyGroundSettings settings, LayerMask groundMask)
        {
            this.body = body;
            root = body.transform;
            this.settings = settings;
            this.groundMask = groundMask;
        }

        public bool Grounded => body.enabled && body.isGrounded;
        public float Radius => body.radius * Mathf.Abs(root.lossyScale.x);
        public Vector3 Velocity { get; private set; }
        public int FallRecoveries { get; private set; }

        /// <summary>수평 이동량(m)과 중력을 적용한다. 막힌 만큼은 보정하지 않는다.</summary>
        public void Move(Vector3 horizontalStep, float dt)
        {
            if (!body.enabled || !(dt > 0f)) return;
            if (body.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f;
            else verticalSpeed = Mathf.Max(verticalSpeed - settings.gravity * dt, -settings.maxFallSpeed);
            Vector3 before = root.position;
            body.Move(horizontalStep + Vector3.up * (verticalSpeed * dt));
            Velocity = (root.position - before) / dt;
            if (body.isGrounded) { lastSafePosition = root.position; hasSafePosition = true; }
            else if (hasSafePosition && lastSafePosition.y - root.position.y > settings.fallRecoverDepth) Recover();
        }

        /// <summary>이동 방향 앞에 maxStepDown 안쪽의 걸을 수 있는 지면이 있는지. 자신·다른 캐릭터는 지면이 아니다.</summary>
        public bool HasSupportAhead(Vector3 dir)
        {
            float ahead = Radius + settings.groundProbeAhead;
            float rise = body.stepOffset + ahead * Mathf.Tan(Mathf.Clamp(body.slopeLimit, 0f, 80f) * Mathf.Deg2Rad);
            Vector3 feet = root.position;
            int n = Physics.RaycastNonAlloc(feet + dir * ahead + Vector3.up * (rise + 0.05f), Vector3.down, Hits,
                rise + 0.05f + settings.maxStepDown, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i].collider;
                if (c == null || c.transform.IsChildOf(root) || c is CharacterController || DamageTargets.Find(c) != null) continue;
                if (Vector3.Angle(Hits[i].normal, Vector3.up) > body.slopeLimit + 1f) continue;
                float dy = Hits[i].point.y - feet.y;
                if (dy <= rise && dy >= -settings.maxStepDown) return true;
            }
            return false;
        }

        /// <summary>대상의 발이 이 몸 윗부분에 있고 수평으로 겹치는지. away = 빠져나갈 수평 방향.</summary>
        public bool IsStoodOnBy(Vector3 targetFeet, float targetRadius, out Vector3 away)
        {
            away = Vector3.zero;
            Vector3 d = root.position - targetFeet;
            if (-d.y < body.height * Mathf.Abs(root.lossyScale.y) - TopContactTolerance) return false;
            d.y = 0f;
            if (d.magnitude >= Radius + targetRadius) return false;
            away = d.sqrMagnitude > 1e-6f ? d : -root.forward;
            away.y = 0f;
            away.Normalize();
            return true;
        }

        void Recover()
        {
            FallRecoveries++;
            Debug.LogWarning($"[EnemyGroundMotor] '{root.name}' fell more than {settings.fallRecoverDepth} m; returned to its last ground position (no defeat, no reward).", root);
            body.enabled = false;
            root.position = lastSafePosition;
            body.enabled = true;
            verticalSpeed = 0f;
        }
    }
}
