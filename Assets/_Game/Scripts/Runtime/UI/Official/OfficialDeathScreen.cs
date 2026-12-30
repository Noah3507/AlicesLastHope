using AlicesLastHope.Combat;
using AliceUISystem;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 사망 화면 표시(Step 18-2, DD-180). <see cref="PlayerHealth"/>의 사망·복구에 맞춰 정식 UI의 사망 문구를 켜고 끈다.
    /// 재시작은 기존 경로(PlayerCombat → IDeathRestartHandler)가 맡고, 제공된 <see cref="AliceUI.ShowDeath"/>의 시간·콜백은 쓰지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfficialDeathScreen : MonoBehaviour
    {
        [SerializeField] AliceUI ui;
        [SerializeField] PlayerHealth health;
        [Tooltip("없으면 건너뛴다(CombatTest).")]
        [SerializeField] DialogueView dialogue;
        [Tooltip("쓰러지는 동작이 먼저 보이도록 기다리는 시간 s.")]
        [SerializeField, Min(0f)] float delay = 1f;

        float remaining = -1f;

        public bool Shown { get; private set; }

        void OnEnable()
        {
            if (health == null) return;
            health.Died += OnDied;
            health.Restored += Clear;
        }

        void OnDisable()
        {
            if (health == null) return;
            health.Died -= OnDied;
            health.Restored -= Clear;
        }

        void OnDied(DamageInfo _)
        {
            remaining = delay;
            ui.SetHudVisible(false);
            if (dialogue != null) dialogue.ExternallyHidden = true; // 재생 중이던 게임플레이 대사가 사망 문구를 가리지 않게
        }

        void Update()
        {
            if (remaining < 0f) return;
            remaining -= Time.deltaTime;
            if (remaining >= 0f) return;
            Shown = true;
            ui.death.Show();
        }

        /// <summary>체력이 복구되면(같은 씬 리셋) 바로 숨긴다. 씬 재시작은 새 UI가 숨긴 채 시작한다.</summary>
        void Clear()
        {
            remaining = -1f;
            Shown = false;
            ui.death.Hide(true);
            ui.SetHudVisible(true);
            if (dialogue != null) dialogue.ExternallyHidden = false;
        }
    }
}
