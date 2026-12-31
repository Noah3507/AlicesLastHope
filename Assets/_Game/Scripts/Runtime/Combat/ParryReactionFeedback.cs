using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 패링 성공 반응(시험 기능): 화면 흔들림을 재생하고, 인형이 읽을 휘청임 후보를 들고 있다. 판정과 게임 속도에는 관여하지 않는다.
    /// Player 프리팹에는 넣지 않고 시험 씬의 앨리스에만 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerParry))]
    public sealed class ParryReactionFeedback : MonoBehaviour
    {
        /// <summary>다가가는 구간이 전체에서 차지하는 비율. 나머지 동안 천천히 돌아온다.</summary>
        const float PushIn = 0.2f;

        [SerializeField] ParryReactionTuning tuning;

        PlayerParry parry;
        int guardBreak = -1, shake = -1, level = -1;
        float startedAt = float.NegativeInfinity;
        bool perfect;
        Vector3 toEnemy;

        public ParryReactionTuning Tuning => tuning;
        public int GuardBreakIndex
        {
            get => Wrap(guardBreak < 0 ? tuning.defaultGuardBreak : guardBreak, tuning.guardBreaks.Length);
            set => guardBreak = Wrap(value, tuning.guardBreaks.Length);
        }
        public int ShakeIndex
        {
            get => Wrap(shake < 0 ? tuning.defaultShake : shake, tuning.shakes.Length);
            set => shake = Wrap(value, tuning.shakes.Length);
        }
        public int LevelIndex
        {
            get => Wrap(level < 0 ? tuning.defaultLevel : level, tuning.levels.Length);
            set => level = Wrap(value, tuning.levels.Length);
        }
        /// <summary>세 연출에 함께 곱하는 세기.</summary>
        public ReactionLevel Level => tuning != null && tuning.levels.Length > 0 ? tuning.levels[LevelIndex] : new ReactionLevel { lens = 1f, shake = 1f, guardBreak = 1f };
        /// <summary>지금 고른 휘청임. 세기가 이미 곱해져 있다.</summary>
        public GuardBreakPreset GuardBreak
        {
            get
            {
                var p = tuning != null && tuning.guardBreaks.Length > 0 ? tuning.guardBreaks[GuardBreakIndex] : default;
                p.strength *= Level.guardBreak;
                return p;
            }
        }
        /// <summary>지금 고른 화면 흔들림. 세기가 이미 곱해져 있다.</summary>
        public ParryShakePreset Shake
        {
            get
            {
                var p = tuning != null && tuning.shakes.Length > 0 ? tuning.shakes[ShakeIndex] : default;
                p.size *= Level.shake;
                p.push *= Level.shake;
                return p;
            }
        }

        public void Configure(ParryReactionTuning value) => tuning = value;

        void Awake() => parry = GetComponent<PlayerParry>();

        void OnEnable()
        {
            parry.Parried += OnParried;
            parry.Guarded += OnGuarded;
            RenderCameraOffset.Add(CameraOffset);
        }

        void OnDisable()
        {
            parry.Parried -= OnParried;
            parry.Guarded -= OnGuarded;
            RenderCameraOffset.Remove(CameraOffset);
            startedAt = float.NegativeInfinity;
        }

        void OnParried(GameObject attacker) => Begin(attacker, true);

        void OnGuarded(GameObject attacker) => Begin(attacker, false);

        void Begin(GameObject attacker, bool isPerfect)
        {
            perfect = isPerfect;
            startedAt = Time.unscaledTime;
            Vector3 to = attacker != null ? attacker.transform.position - transform.position : transform.forward;
            to.y = 0f;
            toEnemy = to.sqrMagnitude > 1e-4f ? to.normalized : transform.forward;
        }

        Vector3 CameraOffset(Transform cam)
        {
            if (tuning == null) return Vector3.zero;
            var p = perfect ? Shake : tuning.guardShake;
            float t = Time.unscaledTime - startedAt;
            Vector3 offset = RenderCameraOffset.Shake(cam, t, p.time, p.size, p.frequency);
            return p.push > 0f && p.pushTime > 0f ? offset + toEnemy * (p.push * PushAmount(t / p.pushTime)) : offset;
        }

        /// <summary>빠르게 다가갔다가 천천히 돌아오는 정도(0~1). u는 0~1.</summary>
        public static float PushAmount(float u)
        {
            if (!(u > 0f) || u >= 1f) return 0f;
            return u < PushIn ? Mathf.SmoothStep(0f, 1f, u / PushIn) : Mathf.SmoothStep(1f, 0f, (u - PushIn) / (1f - PushIn));
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
