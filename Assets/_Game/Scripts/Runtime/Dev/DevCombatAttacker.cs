using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 주기 공격 더미(CombatTest 전용). 1208 아기 인형 명세를 참고한 시험값: 예고 0.4초 → 전방 1.2m·120도 부채꼴, 피해 15, 휘두르기마다 새 공격 회차.
    /// 실제 아기 AI가 아니다(추적·3회 휘두르기·경직 없음). 예고가 시작될 때 플레이어 쪽으로 돈다. 자신이 쓰러지면 공격하지 않는다.
    /// 플레이어 쪽 무적·피격·넉백·사망 확인용이며 판정 시점과 범위를 기즈모와 색으로 보인다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class DevCombatAttacker : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField, Min(0.2f)] float period = 2.5f;
        [SerializeField, Min(0f)] float telegraph = 0.4f;
        [SerializeField, Min(0.1f)] float range = 1.2f;
        [SerializeField, Range(1f, 180f)] float halfAngle = 60f;
        [SerializeField, Min(1)] int damage = 15;
        [SerializeField] bool active = true;
        [SerializeField] Renderer telegraphRenderer;

        EnemyHealth health;
        float timer;
        bool telegraphing;
        MaterialPropertyBlock block;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public bool Active { get => active; set { active = value; timer = 0f; telegraphing = false; } }
        public int SwingCount { get; private set; }
        public DamageResult LastResult { get; private set; } = DamageResult.Invalid;
        public bool Telegraphing => telegraphing;

        public void Configure(Transform playerTarget, Renderer indicator)
        {
            target = playerTarget;
            telegraphRenderer = indicator;
        }

        void Awake()
        {
            health = GetComponent<EnemyHealth>();
            block = new MaterialPropertyBlock();
        }

        void Update()
        {
            if (target == null)
            {
                var p = FindAnyObjectByType<PlayerHealth>();
                if (p != null) target = p.transform;
            }
            bool canAttack = active && health.IsAlive && target != null;
            if (!canAttack) { timer = 0f; telegraphing = false; Paint(); return; }
            timer += Time.deltaTime;
            if (!telegraphing && timer >= period - telegraph)
            {
                telegraphing = true;
                Vector3 to = target.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
            }
            if (timer >= period)
            {
                timer = 0f;
                telegraphing = false;
                Swing();
            }
            Paint();
        }

        void Swing()
        {
            SwingCount++;
            var damageable = target.GetComponentInParent<IDamageable>();
            if (damageable == null) return;
            Vector3 feet = transform.position;
            if (!CombatMath.InArc(feet, transform.forward, target.position, range, halfAngle, -0.5f, 1.5f)) { LastResult = DamageResult.Invalid; return; }
            LastResult = damageable.TryApplyDamage(new DamageInfo(damage, gameObject, feet, AttackIds.Next()));
        }

        void Paint()
        {
            if (telegraphRenderer == null) return;
            block.SetColor(BaseColor, telegraphing ? new Color(1f, 0.1f, 0.1f) : active ? new Color(0.4f, 0.1f, 0.5f) : new Color(0.3f, 0.3f, 0.3f));
            telegraphRenderer.SetPropertyBlock(block);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = telegraphing ? Color.red : new Color(1f, 0.5f, 0f, 0.6f);
            Vector3 p = transform.position + Vector3.up * 0.05f;
            Vector3 l = Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * range;
            Vector3 r = Quaternion.Euler(0f, halfAngle, 0f) * transform.forward * range;
            Gizmos.DrawLine(p, p + l);
            Gizmos.DrawLine(p, p + r);
            Gizmos.DrawLine(p + l, p + transform.forward * range);
            Gizmos.DrawLine(p + r, p + transform.forward * range);
        }
    }
}
