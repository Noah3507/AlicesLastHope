using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Inventory;
using AliceUISystem;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 정식 HUD의 체력 막대·단축 칸·크로노(Step 18-1, DD-168). 값의 원본은 <see cref="PlayerHealth"/>와 <see cref="PlayerInventory"/>이며 이 표시를 읽는 게임 로직은 없다.
    /// 보이는 조건은 이전 HUD와 같다: 전투가 허용된 씬에서만 보이고(<see cref="CombatScenePolicy.CombatAllowedNow"/>), 컷신 대사와 암전 중에는 숨는다.
    /// 체력 숫자와 위험 깜빡임은 없다. 줄어든 만큼 남는 막대와 화면 가장자리 붉어짐은 정식 UI가 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfficialCombatHud : MonoBehaviour
    {
        /// <summary>새로 등록한 단축 칸을 강조하는 시간 s.</summary>
        public const float HighlightSeconds = 0.2f;

        [SerializeField] AliceUI ui;
        [SerializeField] PlayerHealth health;
        [SerializeField] PlayerItemUse itemUse;
        [Tooltip("없으면 검사하지 않는다(CombatTest).")]
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;

        readonly bool[] pressed = new bool[InventoryModel.QuickSlotCount];
        readonly AliceItem[] lastItems = new AliceItem[InventoryModel.QuickSlotCount];
        readonly float[] highlight = new float[InventoryModel.QuickSlotCount];
        PlayerHealth subscribed;

        public bool Visible { get; private set; }
        public PlayerHealth Health => health;
        /// <summary>화면의 체력 막대와 잔상 막대 비율.</summary>
        public float FillRatio => ui.hpBar.fill.fillAmount;
        public float TrailRatio => ui.hpBar.lag.fillAmount;
        /// <summary>막대가 향하는 비율(실제 HP).</summary>
        public float TargetRatio => ui.hpBar.Value;
        public float HurtAlpha => ui.hurt.color.a;
        public string ChronoText => ui.chrono.text;
        public bool SlotShowsPressed(int i) => pressed[i];
        /// <summary>컷신 대사·암전으로 숨겨야 하는 상태인지(전투 허용 여부와 별개).</summary>
        public bool Suppressed =>
            dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene ||
            fader != null && fader.Alpha > 0.001f;

        void OnEnable()
        {
            subscribed = health;
            if (subscribed == null) return;
            subscribed.HealthChanged += OnHealthChanged;
            subscribed.Damaged += OnDamaged;
            subscribed.Restored += SyncNow;
        }

        void Start() => SyncNow(); // AliceUI.Start가 막대를 가득으로 놓은 뒤

        void OnDisable()
        {
            if (subscribed != null)
            {
                subscribed.HealthChanged -= OnHealthChanged;
                subscribed.Damaged -= OnDamaged;
                subscribed.Restored -= SyncNow;
            }
            subscribed = null;
            Visible = false;
            if (ui != null) ui.combatHud = false;
        }

        /// <summary>연출 없이 현재 값으로 맞춘다(시작·재시작·다시 보일 때).</summary>
        public void SyncNow()
        {
            if (health == null) return;
            ui.hpBar.Set(Ratio, true);
            var c = ui.hurt.color;
            ui.hurt.color = new Color(c.r, c.g, c.b, 0f);
        }

        float Ratio => Mathf.Clamp01((float)health.Current / Mathf.Max(1, health.Max));

        void OnHealthChanged(int _) => ui.hpBar.Set(Ratio, !Visible);

        void OnDamaged(DamageInfo _) { if (Visible) ui.Hurt(); }

        void LateUpdate()
        {
            // 전투 허용·컷신·암전은 이벤트가 없어 표시 여부만 매 프레임 맞춘다.
            bool show = health != null && CombatScenePolicy.CombatAllowedNow && !Suppressed;
            if (show != Visible)
            {
                Visible = show;
                ui.combatHud = show;
                if (show) SyncNow();
            }
            for (int i = 0; i < pressed.Length; i++)
            {
                var item = ui.hotkeys[i].Item;
                if (item != lastItems[i]) { lastItems[i] = item; highlight[i] = Visible && item != null ? HighlightSeconds : 0f; }
                else if (highlight[i] > 0f) highlight[i] -= Time.unscaledDeltaTime;
                bool on = highlight[i] > 0f || itemUse != null && itemUse.IsSlotHeld(i);
                if (on == pressed[i]) continue;
                pressed[i] = on;
                ui.hotkeys[i].Select(on);
            }
        }
    }
}
