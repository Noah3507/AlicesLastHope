using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 앨리스의 공격이 실제로 피해를 준 순간의 타격 효과와 소리(Step 16). 피해·넉백·경직 규칙에는 관여하지 않는다.
    /// <list type="bullet">
    /// <item><see cref="PlayerCombat.HitApplied"/>에만 반응하므로 헛치거나 무효인 공격에는 아무것도 나오지 않는다.</item>
    /// <item>휘두르기 한 번에 적 하나당 효과 하나, 모두 합쳐 <see cref="MaxPerSwing"/>개까지. 소리는 휘두르기당 한 번이다.</item>
    /// <item>1·2타와 강한 3타의 효과·소리 칸을 나눈다. 최종 에셋이 오면 Player 프리팹의 칸만 바꾸면 된다. 빈 칸은 아무 일도 하지 않는다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitImpactFeedback : MonoBehaviour
    {
        /// <summary>한 번의 휘두르기에 보이는 효과 수의 한도(여러 적을 함께 때릴 때 화면을 가리지 않게).</summary>
        public const int MaxPerSwing = 3;
        /// <summary>적과 겹칠 만큼 가까워도 앨리스 몸 안에 나오지 않게 두는 최소 거리 m.</summary>
        const float MinReach = 0.45f;
        /// <summary>적 표면에 파묻히지 않게 앨리스 쪽으로 당기는 거리 m.</summary>
        const float SurfaceOffset = 0.08f;

        [SerializeField] PlayerCombat combat;
        [Tooltip("타마다 티스푼이 적에게 닿는 자리(x 앨리스 기준 오른쪽 m, y 발 기준 높이 m). 실측한 티스푼 머리 위치이며 적의 몸 안으로 제한한다.")]
        [SerializeField] Vector2[] contacts = { new(0.20f, 1.35f), new(-0.25f, 0.95f), new(0.30f, 1.15f) };
        [Tooltip("1·2타 효과 프리팹. 파티클 앞(+Z)이 맞은 곳에서 앨리스 쪽을 향한다.")]
        [SerializeField] ParticleSystem lightEffect;
        [Tooltip("3타 효과 프리팹.")]
        [SerializeField] ParticleSystem heavyEffect;
        [Tooltip("1·2타 타격음. 여러 개면 무작위로 고른다. 비우면 소리가 없다.")]
        [SerializeField] AudioClip[] lightClips;
        [Tooltip("3타 타격음.")]
        [SerializeField] AudioClip[] heavyClips;
        [SerializeField, Range(0f, 1f)] float volume = 0.8f;

        readonly ParticleSystem[] lightPool = new ParticleSystem[MaxPerSwing], heavyPool = new ParticleSystem[MaxPerSwing];
        bool subscribed;

        /// <summary>개발 비교용으로 시각 효과만 끈다.</summary>
        public bool EffectsEnabled { get; set; } = true;
        public int PlayedCount { get; private set; }
        public Vector3 LastPosition { get; private set; }
        public ParticleSystem LastEffect { get; private set; }

        void Awake()
        {
            if (combat == null) combat = GetComponent<PlayerCombat>();
        }

        void OnEnable()
        {
            if (subscribed || combat == null) return;
            combat.HitApplied += OnHitApplied;
            subscribed = true;
        }

        void OnDisable()
        {
            if (!subscribed) return;
            if (combat != null) combat.HitApplied -= OnHitApplied;
            subscribed = false;
        }

        void OnDestroy()
        {
            foreach (var p in lightPool) if (p != null) Destroy(p.gameObject);
            foreach (var p in heavyPool) if (p != null) Destroy(p.gameObject);
        }

        void OnHitApplied(IDamageable target, DamageResult result, int attackIndex)
        {
            int nth = combat.SwingHitCount - 1;
            bool heavy = attackIndex == 2;
            Vector3 toEnemy = ((Component)target).transform.position - transform.position;
            toEnemy.y = 0f;
            toEnemy = toEnemy.sqrMagnitude > 1e-4f ? toEnemy.normalized : transform.forward;
            Vector3 point = ImpactPoint(combat.LastHitPoint, transform.position, toEnemy, combat.LastHitBounds, attackIndex < contacts.Length ? contacts[attackIndex] : new Vector2(0f, 1f));
            if (nth == 0) PlaySound(heavy ? heavyClips : lightClips, point);
            if (!EffectsEnabled || nth < 0 || nth >= MaxPerSwing) return;
            var prefab = heavy ? heavyEffect : lightEffect;
            if (prefab == null) return;
            var pool = heavy ? heavyPool : lightPool;
            if (pool[nth] == null) pool[nth] = Instantiate(prefab); // 맞은 자리에 남도록 앨리스의 자식으로 두지 않는다
            var effect = pool[nth];
            effect.transform.SetPositionAndRotation(point, Quaternion.LookRotation(-toEnemy, Vector3.up));
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Play(true);
            LastEffect = effect;
            LastPosition = point;
            PlayedCount++;
        }

        /// <summary>
        /// 판정이 닿은 표면 위치를 티스푼이 지나가는 자리로 옮긴다. 높이와 좌우는 적의 몸 안으로 제한하고, 겹친 적은 앨리스 앞으로 뺀다.
        /// 판정 위치 그대로 두면 앨리스 몸에 가려 뒤쪽 카메라에서 보이지 않는다.
        /// </summary>
        public static Vector3 ImpactPoint(Vector3 hit, Vector3 feet, Vector3 toEnemy, Bounds body, Vector2 contact)
        {
            float reach = Vector3.Dot(hit - feet, toEnemy);
            hit += toEnemy * (Mathf.Max(reach, MinReach) - reach - SurfaceOffset);
            float side = 0.8f * Mathf.Min(body.extents.x, body.extents.z);
            hit += Vector3.Cross(Vector3.up, toEnemy) * Mathf.Clamp(contact.x, -side, side);
            hit.y = Mathf.Clamp(feet.y + contact.y, body.min.y + 0.1f, body.max.y - 0.1f);
            return hit;
        }

        void PlaySound(AudioClip[] clips, Vector3 point)
        {
            if (clips == null || clips.Length == 0) return;
            var clip = clips[Random.Range(0, clips.Length)];
            if (clip != null) AudioSource.PlayClipAtPoint(clip, point, volume);
        }
    }
}
