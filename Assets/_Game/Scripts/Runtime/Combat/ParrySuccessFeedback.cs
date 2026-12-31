using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 패링 성공 연출. 퍼펙트는 화면 전체 슬로우모션과 큰 불꽃, 일반은 작은 불꽃만 낸다. 판정에는 관여하지 않는다.
    /// 길이는 실제 시간으로 잰다. 꺼지거나 씬이 바뀌면 원래 속도로 되돌린다. 다른 기능이 게임 속도를 바꾼 상태면 건드리지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerParry))]
    public sealed class ParrySuccessFeedback : MonoBehaviour
    {
        [Tooltip("불꽃 위치: 앨리스에서 적 쪽으로 m.")]
        [SerializeField, Min(0f)] float forward = 0.45f;
        [Tooltip("불꽃 높이 m(앨리스 발 기준).")]
        [SerializeField, Min(0f)] float height = 1.15f;
        [Tooltip("앨리스 몸에 가리지 않게 카메라 쪽으로 당기는 거리 m.")]
        [SerializeField, Min(0f)] float towardCamera = 0.8f;

        PlayerParry parry;
        /// <summary>한 번 만든 불꽃을 다시 쓴다. 두 층위가 번갈아 나와도 새로 만들지 않는다.</summary>
        sealed class Slot
        {
            public ParticleSystem prefab, effect;

            public void Clear()
            {
                if (effect != null) Destroy(effect.gameObject);
                effect = null;
            }
        }

        readonly Slot perfect = new(), normal = new();
        float slowUntil, slowScale, slowFrom;

        public bool IsSlowing { get; private set; }
        /// <summary>슬로우모션이 끝날 때까지 남은 실제 시간 s.</summary>
        public float SlowRemaining => IsSlowing ? Mathf.Max(0f, slowUntil - Time.realtimeSinceStartup) : 0f;
        /// <summary>마지막 슬로우모션이 실제로 이어진 시간 s(개발 표시용).</summary>
        public float LastSlowSeconds { get; private set; }

        void Awake() => parry = GetComponent<PlayerParry>();

        void OnEnable()
        {
            parry.Parried += OnParried;
            parry.Guarded += OnGuarded;
        }

        void OnDisable()
        {
            parry.Parried -= OnParried;
            parry.Guarded -= OnGuarded;
            Restore();
        }

        void OnDestroy()
        {
            perfect.Clear();
            normal.Clear();
        }

        void OnParried(GameObject attacker)
        {
            var preset = parry.Slow;
            BeginSlow(preset);
            var prefab = parry.Colors.perfect;
            PlayEffect(perfect, prefab != null ? prefab : parry.Tuning.successEffect, attacker, preset.burstScale);
        }

        void OnGuarded(GameObject attacker) => PlayEffect(normal, parry.Colors.normal, attacker, 1f);

        void BeginSlow(in ParrySlowPreset preset)
        {
            if (!(preset.realDuration > 0f) || !(preset.timeScale > 0f) || preset.timeScale >= 1f) return;
            if (!IsSlowing && !Mathf.Approximately(Time.timeScale, 1f)) return;
            if (!IsSlowing) slowFrom = Time.realtimeSinceStartup;
            slowScale = preset.timeScale;
            slowUntil = Time.realtimeSinceStartup + preset.realDuration;
            Time.timeScale = slowScale;
            IsSlowing = true;
        }

        void Update()
        {
            if (!IsSlowing) return;
            // 슬로우모션 중 일시정지(0)되면 풀릴 때까지 기다렸다가 되돌린다. 느린 채로 남지 않게 한다.
            if (Time.timeScale <= 0f) return;
            if (!Mathf.Approximately(Time.timeScale, slowScale)) { IsSlowing = false; return; }
            if (Time.realtimeSinceStartup >= slowUntil) Restore();
        }

        void Restore()
        {
            if (!IsSlowing) return;
            IsSlowing = false;
            LastSlowSeconds = Time.realtimeSinceStartup - slowFrom;
            if (Mathf.Approximately(Time.timeScale, slowScale)) Time.timeScale = 1f;
        }

        void PlayEffect(Slot slot, ParticleSystem prefab, GameObject attacker, float scale)
        {
            if (prefab == null) return;
            if (slot.effect == null || slot.prefab != prefab)
            {
                slot.Clear();
                slot.effect = Instantiate(prefab);
                slot.prefab = prefab;
            }
            var effect = slot.effect;
            Vector3 toEnemy = attacker != null ? attacker.transform.position - transform.position : transform.forward;
            toEnemy.y = 0f;
            toEnemy = toEnemy.sqrMagnitude > 1e-4f ? toEnemy.normalized : transform.forward;
            Vector3 point = transform.position + toEnemy * forward + Vector3.up * height;
            var cam = Camera.main;
            if (cam != null) point = Vector3.MoveTowards(point, cam.transform.position, towardCamera);
            effect.transform.position = point;
            effect.transform.localScale = Vector3.one * scale;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Play(true);
        }
    }
}
