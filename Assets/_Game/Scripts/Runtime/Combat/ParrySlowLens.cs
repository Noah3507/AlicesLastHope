using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 패링 성공 슬로우모션 동안 화면을 살짝 일렁이게 하고 살짝 줌인한다(시험 기능). 화면 흔들림과 함께 쓴다.
    /// Player 프리팹에는 넣지 않고 시험 씬의 앨리스에만 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerParry), typeof(ParrySuccessFeedback))]
    public sealed class ParrySlowLens : MonoBehaviour
    {
        [SerializeField] ParryReactionTuning tuning;
        [Tooltip("일렁임 중심 높이 m(앨리스 발 기준).")]
        [SerializeField, Min(0f)] float height = 1.15f;

        PlayerParry parry;
        ParrySuccessFeedback success;
        ParryReactionFeedback reaction;
        int index = -1;
        float startedAt, level;

        public ParryReactionTuning Tuning => tuning;
        public int Index
        {
            get => Wrap(index < 0 ? tuning.defaultLens : index, tuning.lenses.Length);
            set => index = Wrap(value, tuning.lenses.Length);
        }
        public ParryLensPreset Preset => tuning != null && tuning.lenses.Length > 0 ? tuning.lenses[Index] : default;

        public void Configure(ParryReactionTuning value) => tuning = value;

        void Awake()
        {
            parry = GetComponent<PlayerParry>();
            success = GetComponent<ParrySuccessFeedback>();
            reaction = GetComponent<ParryReactionFeedback>();
        }

        void OnEnable() => parry.Parried += OnParried;

        void OnDisable()
        {
            parry.Parried -= OnParried;
            level = 0f;
            SlowLens.Clear();
        }

        void OnParried(GameObject attacker) => startedAt = Time.unscaledTime;

        void LateUpdate()
        {
            var preset = Preset;
            float scale = reaction != null ? reaction.Level.lens : 1f;
            preset.zoom *= scale;
            preset.wave *= scale;
            preset.ring *= scale;
            level = SlowLens.Step(level, success.IsSlowing, success.SlowRemaining, preset.easeIn, preset.easeOut, Time.unscaledDeltaTime);
            var cam = level > 0f ? Camera.main : null;
            if (cam == null) { SlowLens.Clear(); return; }
            Vector3 focus = cam.WorldToViewportPoint(transform.position + Vector3.up * height);
            if (!(focus.z > 0f)) focus = new Vector3(0.5f, 0.5f);
            SlowLens.Show(preset, tuning.lensShader, focus, Time.unscaledTime - startedAt, Mathf.SmoothStep(0f, 1f, level));
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
