using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 전투 더미(CombatTest 전용, 실제 적 아님). <see cref="EnemyHealth"/>의 HP를 색으로 보이고, 쓰러지면 시험용으로 약 3초 뒤 자동 복구한다
    /// (실제 잡몹은 리젠 없음, 1208 명세). 맞은 순간 잠깐 흰색으로 깜박인다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public sealed class DevCombatDummy : MonoBehaviour
    {
        [SerializeField, Min(0f)] float restoreDelay = 3f;
        [SerializeField] Renderer[] bodyRenderers;
        [SerializeField] string label;

        EnemyHealth health;
        float deadTime = -1f;
        float flashUntil;
        MaterialPropertyBlock block;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public EnemyHealth Health => health != null ? health : (health = GetComponent<EnemyHealth>());
        public float RestoreDelay { get => restoreDelay; set => restoreDelay = value; }
        public string Label => string.IsNullOrEmpty(label) ? name : label;
        public int TotalDamageTaken { get; private set; }

        void Awake()
        {
            health = GetComponent<EnemyHealth>();
            if (bodyRenderers == null || bodyRenderers.Length == 0) bodyRenderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
        }

        void OnEnable()
        {
            Health.Damaged += OnDamaged;
            Health.Died += OnDied;
        }

        void OnDisable()
        {
            if (health == null) return;
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }

        void OnDamaged(DamageInfo info, DamageResult result)
        {
            TotalDamageTaken += info.amount;
            flashUntil = Time.time + 0.12f;
        }

        void OnDied(DamageInfo info) => deadTime = Time.time;

        /// <summary>HP를 채우고 누적 피해를 지운다(개발 리셋).</summary>
        public void ResetDummy()
        {
            deadTime = -1f;
            TotalDamageTaken = 0;
            Health.ResetFull();
        }

        void Update()
        {
            if (deadTime >= 0f && restoreDelay > 0f && Time.time - deadTime >= restoreDelay)
            {
                deadTime = -1f;
                Health.ResetFull();
            }
            Color c = !Health.IsAlive ? new Color(0.25f, 0.25f, 0.25f)
                : Time.time < flashUntil ? Color.white
                : Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.95f, 0.75f, 0.3f), Health.Current / (float)Health.Max);
            block.SetColor(BaseColor, c);
            foreach (var r in bodyRenderers) if (r != null) r.SetPropertyBlock(block);
        }
    }
}
