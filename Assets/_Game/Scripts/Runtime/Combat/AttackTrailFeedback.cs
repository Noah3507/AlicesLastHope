using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 앨리스 숟가락이 지나간 자리에 남는 잔상(시험 기능). 맞아도 헛쳐도 1~3타마다 은색 띠만 그린다.
    /// 공격 상태를 읽기만 하며 피해, 판정, 공격 시간은 바꾸지 않는다. 막기 모션(+30)까지 자세가 정해진 뒤에 숟가락 위치를 읽는다.
    /// Player 프리팹에는 넣지 않고 시험 씬의 앨리스에만 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(40)]
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class AttackTrailFeedback : MonoBehaviour
    {
        const float Ramp = 0.05f;

        [SerializeField] AttackTrailTuning tuning;
        [Tooltip("숟가락을 움직이는 뼈.")]
        [SerializeField] Transform weapon;
        [Tooltip("숟가락 끝 위치(뼈 기준). 설정 메뉴가 모델에서 잰다.")]
        [SerializeField] Vector3 tip;

        readonly TrailRibbon trail = new("Alice Attack Trail");
        PlayerCombat combat;
        ParticleSystem sparkles;
        int preset = -1, enemyPreset = -1, attackId;
        bool drawing;
        float sparkleDebt;

        public AttackTrailTuning Tuning => tuning;
        public int PresetIndex
        {
            get => Wrap(preset < 0 ? tuning.defaultPreset : preset, tuning.presets.Length);
            set => preset = Wrap(value, tuning.presets.Length);
        }
        /// <summary>적 잔상 후보. 적은 대상 앨리스에게서 이 값을 읽는다.</summary>
        public int EnemyPresetIndex
        {
            get => Wrap(enemyPreset < 0 ? tuning.defaultEnemyPreset : enemyPreset, tuning.enemyPresets.Length);
            set => enemyPreset = Wrap(value, tuning.enemyPresets.Length);
        }
        public string PresetLabel => tuning != null && tuning.presets.Length > 0 ? tuning.presets[PresetIndex].label : "-";
        public string EnemyPresetLabel => tuning != null && tuning.enemyPresets.Length > 0 ? tuning.enemyPresets[EnemyPresetIndex].label : "-";

        public void Configure(AttackTrailTuning value, Transform weaponBone, Vector3 tipLocal)
        {
            tuning = value;
            weapon = weaponBone;
            tip = tipLocal;
        }

        void Awake() => combat = GetComponent<PlayerCombat>();

        void OnDisable()
        {
            drawing = false;
            trail.Clear();
            if (sparkles != null) sparkles.Clear();
        }

        void OnDestroy()
        {
            trail.Destroy();
            if (sparkles != null) Destroy(sparkles.gameObject);
        }

        void LateUpdate()
        {
            if (tuning == null || weapon == null || tuning.presets.Length == 0) return;
            var p = tuning.presets[PresetIndex];
            var step = combat.Tuning != null ? combat.Tuning.Attack(combat.AttackIndex) : default;
            float strength = combat.IsAttacking && p.material != null
                ? TrailRibbon.Strength(combat.ActionElapsed, step.hitStart - tuning.lead, step.hitEnd + tuning.tail, Ramp)
                : 0f;
            if (strength > 0f)
            {
                if (!drawing || attackId != combat.CurrentAttackId)
                {
                    drawing = true;
                    attackId = combat.CurrentAttackId;
                    trail.BeginSwing();
                }
                Vector3 outer = weapon.TransformPoint(tip), inner = Vector3.Lerp(weapon.position, outer, p.inner);
                trail.Add(inner, outer, strength);
                Sparkle(p.sparkles * strength, inner, outer);
            }
            else drawing = false;

            trail.Life = p.life;
            trail.Color = p.color;
            trail.Draw(p.material, null);
        }

        void Sparkle(float perSecond, Vector3 inner, Vector3 outer)
        {
            if (!(perSecond > 0f) || tuning.sparkleEffect == null) return;
            if (sparkles == null) sparkles = Instantiate(tuning.sparkleEffect, Vector3.zero, Quaternion.identity);
            if (!sparkles.isPlaying) sparkles.Play();
            sparkleDebt = Mathf.Min(sparkleDebt + perSecond * Time.deltaTime, 12f);
            for (; sparkleDebt >= 1f; sparkleDebt--)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(inner, outer, Random.value) + Random.insideUnitSphere * 0.04f,
                    velocity = Random.insideUnitSphere * 0.5f,
                };
                sparkles.Emit(emit, 1);
            }
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
