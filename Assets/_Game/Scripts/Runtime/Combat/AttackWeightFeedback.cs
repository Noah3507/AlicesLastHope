using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 앨리스 공격이 맞는 순간의 무게감 연출(시험 기능): 짧은 멈춤, 화면 흔들림, 맞은 적의 떨림·눌림, 불꽃.
    /// <list type="bullet">
    /// <item>실제 피해가 들어간 공격(<see cref="PlayerCombat.HitApplied"/>)에만 나온다. 피해량, 공격 시간, 넉백 값은 바꾸지 않는다.</item>
    /// <item>멈춤은 게임 전체 속도를 잠깐 낮춘다. 게임 시간 기준 공격 간격은 같고, 실제 시간으로는 멈춘 만큼만 길어진다.</item>
    /// <item>다른 기능이 게임 속도를 바꾼 동안(패링 슬로우모션, 일시정지)에는 멈춤을 넣지 않는다.</item>
    /// <item>흔들림은 그리는 순간에만 카메라를 옮겼다가 되돌리므로 카메라 조작과 조준에 쌓이지 않는다.</item>
    /// </list>
    /// Player 프리팹에는 넣지 않고 시험 씬의 앨리스에만 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class AttackWeightFeedback : MonoBehaviour
    {
        /// <summary>멈춤 중 게임 속도. 0은 일시정지와 구분되지 않으므로 쓰지 않는다.</summary>
        const float StopScale = 0.02f;
        const float SquashTime = 0.22f, ShakeFrequency = 28f;

        [SerializeField] AttackWeightTuning tuning;

        /// <summary>맞은 적 하나의 겉모습(판정과 이동은 부모가 맡는다).</summary>
        struct Shown
        {
            public Transform model;
            public Vector3 position, scale;
            public float start, shake, shakeTime, squash;
        }

        readonly Shown[] shown = new Shown[HitImpactFeedback.MaxPerSwing];
        readonly ParticleSystem[] effects = new ParticleSystem[HitImpactFeedback.MaxPerSwing];
        PlayerCombat combat;
        HitImpactFeedback impact;
        ParticleSystem effectPrefab;
        int preset = -1;
        bool stopping;
        float stopUntil, shakeStart, shakeTime, shakeSize;

        public AttackWeightTuning Tuning => tuning;
        public int PresetIndex
        {
            get => Wrap(preset < 0 ? tuning.defaultPreset : preset, tuning.presets.Length);
            set => preset = Wrap(value, tuning.presets.Length);
        }
        public string PresetLabel => tuning != null && tuning.presets.Length > 0 ? tuning.presets[PresetIndex].label : "-";

        public void Configure(AttackWeightTuning value) => tuning = value;

        void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            impact = GetComponent<HitImpactFeedback>();
        }

        void OnEnable()
        {
            combat.HitApplied += OnHit;
            RenderCameraOffset.Add(CameraShake);
        }

        void OnDisable()
        {
            combat.HitApplied -= OnHit;
            RenderCameraOffset.Remove(CameraShake);
            Resume();
            shakeTime = 0f;
            for (int i = 0; i < shown.Length; i++) Restore(ref shown[i]);
        }

        void OnDestroy()
        {
            foreach (var e in effects) if (e != null) Destroy(e.gameObject);
        }

        void OnHit(IDamageable target, DamageResult result, int attackIndex)
        {
            if (tuning == null || tuning.presets.Length == 0) return;
            var p = tuning.presets[PresetIndex];
            var hit = attackIndex == 2 ? p.heavy : p.light;
            int nth = combat.SwingHitCount - 1;
            // 여러 적을 함께 때려도 멈춤과 화면 흔들림은 휘두르기당 한 번이다.
            if (nth == 0)
            {
                BeginStop(hit.stop);
                shakeStart = Time.unscaledTime;
                shakeTime = hit.shakeTime;
                shakeSize = hit.shake;
            }
            if (nth < 0 || nth >= shown.Length) return;
            Show(nth, (Component)target, hit);
            PlayEffect(nth, p.effect, hit.spark, (Component)target);
        }

        // ------------------------------------------------------------------ 멈춤

        void BeginStop(float duration)
        {
            if (!(duration > 0f) || (!stopping && !Mathf.Approximately(Time.timeScale, 1f))) return;
            stopping = true;
            stopUntil = Time.realtimeSinceStartup + duration;
            Time.timeScale = StopScale;
        }

        void Resume()
        {
            if (!stopping) return;
            stopping = false;
            if (Mathf.Approximately(Time.timeScale, StopScale)) Time.timeScale = 1f;
        }

        void Update()
        {
            if (!stopping || Time.timeScale <= 0f) return; // 멈춤 중 일시정지되면 풀린 뒤에 되돌린다
            if (!Mathf.Approximately(Time.timeScale, StopScale)) stopping = false;
            else if (Time.realtimeSinceStartup >= stopUntil) Resume();
        }

        // ------------------------------------------------------------------ 맞은 적의 겉모습

        void Show(int slot, Component target, in AttackWeightHit hit)
        {
            if (hit.enemyShake <= 0f && hit.enemySquash <= 0f) return;
            var animator = target.GetComponentInChildren<Animator>();
            if (animator == null || animator.transform == target.transform) return; // 겉모습이 따로 없으면 실제 위치가 움직이므로 하지 않는다
            for (int i = 0; i < shown.Length; i++)
                if (i == slot || shown[i].model == animator.transform) Restore(ref shown[i]);
            shown[slot] = new Shown
            {
                model = animator.transform, position = animator.transform.localPosition, scale = animator.transform.localScale,
                start = Time.unscaledTime, shake = hit.enemyShake, shakeTime = hit.stop + 0.08f, squash = hit.enemySquash,
            };
        }

        void LateUpdate()
        {
            for (int i = 0; i < shown.Length; i++)
            {
                ref var s = ref shown[i];
                if (s.model == null) continue;
                float t = Time.unscaledTime - s.start;
                if (t >= Mathf.Max(s.shake > 0f ? s.shakeTime : 0f, s.squash > 0f ? SquashTime : 0f)) { Restore(ref s); continue; }
                float left = Mathf.Clamp01(1f - t / s.shakeTime);
                s.model.localPosition = s.position + Vector3.right * (s.shake * left * Mathf.Sin(t * ShakeFrequency * 2f * Mathf.PI));
                float height = SquashHeight(t / SquashTime, s.squash);
                float width = 1f / Mathf.Sqrt(height); // 부피가 그대로인 것처럼 옆으로 퍼진다
                s.model.localScale = Vector3.Scale(s.scale, new Vector3(width, height, width));
            }
        }

        static void Restore(ref Shown s)
        {
            if (s.model != null)
            {
                s.model.localPosition = s.position;
                s.model.localScale = s.scale;
            }
            s = default;
        }

        /// <summary>눌렸다가(1보다 작음) 살짝 늘어난 뒤 1로 돌아오는 높이 배율. u는 0~1.</summary>
        public static float SquashHeight(float u, float amount)
        {
            if (u <= 0f || u >= 1f) return 1f;
            return 1f - amount * Mathf.Sin(u * 3f * Mathf.PI) * (1f - u) * (1f - u) * 1.6f;
        }

        // ------------------------------------------------------------------ 화면 흔들림

        Vector3 CameraShake(Transform cam) => RenderCameraOffset.Shake(cam, Time.unscaledTime - shakeStart, shakeTime, shakeSize, ShakeFrequency);

        // ------------------------------------------------------------------ 불꽃

        void PlayEffect(int slot, ParticleSystem prefab, float scale, Component target)
        {
            if (prefab == null || !(scale > 0f)) return;
            if (effectPrefab != prefab)
            {
                for (int i = 0; i < effects.Length; i++)
                {
                    if (effects[i] != null) Destroy(effects[i].gameObject);
                    effects[i] = null;
                }
                effectPrefab = prefab;
            }
            if (effects[slot] == null) effects[slot] = Instantiate(prefab);
            var effect = effects[slot];
            Vector3 toEnemy = target.transform.position - transform.position;
            toEnemy.y = 0f;
            toEnemy = toEnemy.sqrMagnitude > 1e-4f ? toEnemy.normalized : transform.forward;
            var bounds = combat.LastHitBounds;
            // 기존 타격 효과가 계산한 자리(숟가락 머리)를 쓰고, 없으면 적 몸 가운데 높이에 둔다.
            Vector3 point = impact != null && impact.isActiveAndEnabled && impact.EffectsEnabled
                ? impact.LastPosition
                : new Vector3(combat.LastHitPoint.x, bounds.center.y, combat.LastHitPoint.z) - toEnemy * 0.08f;
            effect.transform.SetPositionAndRotation(point, Quaternion.identity);
            effect.transform.localScale = Vector3.one * scale;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Play(true);
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
