using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 최소 HP 표시(Step 11 D8, 임시): 왼쪽 위 막대 + "HP 85/100". 전투 해금 전에는 숨긴다. <see cref="PlayerHealth"/> 이벤트로 갱신한다.
    /// 정식 전투 HUD는 Step 12에서 이 컴포넌트를 바꾼다(게임 로직은 이 표시를 읽지 않는다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestHpHud : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform fill;
        [SerializeField] TMP_Text label;
        [SerializeField] PlayerHealth health;

        PlayerHealth subscribed;

        public bool Visible => group != null && group.alpha > 0f;
        public string Text => label != null ? label.text : string.Empty;
        public float FillRatio => fill != null ? fill.anchorMax.x : 0f;
        public PlayerHealth Health => health;

        internal void Configure(CanvasGroup canvasGroup, RectTransform fillRect, TMP_Text text, PlayerHealth playerHealth)
        {
            group = canvasGroup;
            fill = fillRect;
            label = text;
            health = playerHealth;
        }

        void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        void OnDisable() => Unsubscribe();

        void Subscribe()
        {
            if (health == null || subscribed == health) return;
            Unsubscribe();
            subscribed = health;
            subscribed.HealthChanged += OnHealthChanged;
            subscribed.Restored += Refresh;
        }

        void Unsubscribe()
        {
            if (subscribed == null) return;
            subscribed.HealthChanged -= OnHealthChanged;
            subscribed.Restored -= Refresh;
            subscribed = null;
        }

        void OnHealthChanged(int _) => Refresh();

        void LateUpdate()
        {
            // 전투 해금은 세션 값이라 이벤트가 없다. 표시 여부만 매 프레임 맞춘다(값은 이벤트로 갱신).
            bool show = GameSessionState.CombatUnlocked && health != null;
            if (group != null && (group.alpha > 0f) != show) { group.alpha = show ? 1f : 0f; Refresh(); }
        }

        public void Refresh()
        {
            if (health == null) return;
            int max = Mathf.Max(1, health.Max);
            int cur = Mathf.Clamp(health.Current, 0, max);
            if (label != null) label.text = $"HP {cur}/{max}";
            if (fill != null)
            {
                var a = fill.anchorMax;
                a.x = (float)cur / max;
                fill.anchorMax = a;
            }
        }
    }
}
