using System;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 퀵슬롯 4칸과 크로노 보유량 HUD(Step 15, DD-142·DD-143). 보이는 조건은 체력 HUD(<c>ForestHpHud</c>)와 같다:
    /// 전투가 허용된 씬에서만 보이고 컷씬 대사와 암전 중에는 숨는다. 인벤토리를 여는 동안에는 계속 보인다.
    /// 값은 <see cref="PlayerInventory.Changed"/>로 받는다. 이 표시를 읽는 게임 로직은 없다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QuickSlotHud : MonoBehaviour
    {
        [Serializable]
        public sealed class Slot
        {
            public Image frame;
            public Image icon;
            public TMP_Text count;
        }

        /// <summary>오른쪽 끝에서 가장 왼쪽 키캡까지의 폭.</summary>
        const float LeftReach = 300f;
        /// <summary>대사 상자의 좌우 여백 비율과 글자 안쪽 여백(DialogueUiBuilder와 같은 값).</summary>
        const float DialogueMargin = 0.14f, DialoguePadding = 40f;
        /// <summary>새로 등록한 칸을 강조하는 시간 s.</summary>
        public const float HighlightSeconds = 0.2f;

        [SerializeField] CanvasGroup slotGroup;
        [SerializeField] CanvasGroup currencyGroup;
        [SerializeField] Slot[] slots = Array.Empty<Slot>();
        [Tooltip("1번 칸에 등록한 아이템 이름.")]
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text chronoText;
        [SerializeField] Sprite normalSlot;
        [SerializeField] Sprite largeSlot;
        [SerializeField] Sprite pressedSlot;
        [SerializeField] PlayerItemUse itemUse;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;
        [SerializeField] InventoryFontSet fonts;

        readonly string[] shownIds = new string[InventoryModel.QuickSlotCount];
        readonly float[] highlight = new float[InventoryModel.QuickSlotCount];
        PlayerInventory subscribed;
        bool shown, first = true;

        public bool Visible => slotGroup != null && slotGroup.alpha > 0f;
        public bool CurrencyVisible => currencyGroup != null && currencyGroup.alpha > 0f;
        public string ChronoText => chronoText != null ? chronoText.text : string.Empty;
        public string NameText => nameText != null ? nameText.text : string.Empty;
        public float FitScale { get; private set; } = 1f;
        public bool NameVisible => nameText != null && nameText.enabled;
        public int SlotCount => slots.Length;
        public string SlotItemId(int i) => shownIds[i];
        public string SlotCountText(int i) => slots[i].count != null ? slots[i].count.text : string.Empty;
        public bool SlotIconVisible(int i) => slots[i].icon != null && slots[i].icon.enabled;
        public float SlotIconAlpha(int i) => slots[i].icon != null ? slots[i].icon.color.a : 0f;
        public bool SlotShowsPressed(int i) => pressedSlot != null && slots[i].frame.sprite == pressedSlot;

        void Awake()
        {
            if (fonts != null)
            {
                if (slotGroup != null) fonts.Apply(slotGroup.transform);
                if (currencyGroup != null) fonts.Apply(currencyGroup.transform);
            }
            SetAlpha(0f);
        }

        void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        void Start()
        {
            Subscribe();
            Refresh();
        }

        void OnDisable()
        {
            if (subscribed != null) subscribed.Changed -= Refresh;
            subscribed = null;
            shown = false;
            SetAlpha(0f);
        }

        void Subscribe()
        {
            var inventory = itemUse != null ? itemUse.Inventory : null;
            if (subscribed == inventory) return;
            if (subscribed != null) subscribed.Changed -= Refresh;
            subscribed = inventory;
            if (subscribed != null) subscribed.Changed += Refresh;
        }

        void LateUpdate()
        {
            if (subscribed == null) { Subscribe(); if (subscribed != null) Refresh(); }
            bool show = subscribed != null && CombatScenePolicy.CombatAllowedNow && !Suppressed;
            if (show != shown)
            {
                shown = show;
                SetAlpha(show ? 1f : 0f);
                if (show) Refresh();
            }
            if (!shown) return;
            Fit();
            // 게임플레이 대사 중에는 대사 상자 안에 들어가는 아이템 이름만 숨긴다(칸·수량은 그대로).
            if (nameText != null) nameText.enabled = dialogueRunner == null || !dialogueRunner.IsPlaying;
            for (int i = 0; i < slots.Length; i++)
            {
                if (highlight[i] > 0f) highlight[i] -= Time.unscaledDeltaTime;
                bool pressed = highlight[i] > 0f || itemUse.IsSlotHeld(i);
                var sprite = pressed && pressedSlot != null ? pressedSlot : i == 0 ? largeSlot : normalSlot;
                if (slots[i].frame != null && slots[i].frame.sprite != sprite) slots[i].frame.sprite = sprite;
            }
        }

        /// <summary>4:3처럼 좁은 화면에서는 대사 글자 영역을 가리지 않게 오른쪽 아래 기준으로 줄인다.</summary>
        void Fit()
        {
            var root = (RectTransform)transform;
            float scale = Mathf.Min(1f, (root.rect.width * DialogueMargin + DialoguePadding) / LeftReach);
            if (Mathf.Approximately(FitScale, scale)) return;
            FitScale = scale;
            if (slotGroup != null) slotGroup.transform.localScale = new Vector3(scale, scale, 1f);
            if (currencyGroup != null) currencyGroup.transform.localScale = new Vector3(scale, scale, 1f);
        }

        bool Suppressed =>
            dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene ||
            fader != null && fader.Alpha > 0.001f;

        void SetAlpha(float a)
        {
            if (slotGroup != null) slotGroup.alpha = a;
            if (currencyGroup != null) currencyGroup.alpha = a;
        }

        public void Refresh()
        {
            if (subscribed == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                string id = subscribed.QuickSlot(i);
                var item = subscribed.Definition(id);
                if (item == null) id = null;
                int count = item != null ? subscribed.CountOf(id) : 0;
                if (!first && shown && id != null && id != shownIds[i]) highlight[i] = HighlightSeconds;
                shownIds[i] = id;
                var s = slots[i];
                if (s.icon != null)
                {
                    s.icon.sprite = item != null ? item.icon : null;
                    s.icon.enabled = item != null && item.icon != null;
                    s.icon.color = new Color(1f, 1f, 1f, count > 0 ? 1f : 0.4f);
                }
                if (s.count == null) continue;
                s.count.text = item != null ? count.ToString() : string.Empty;
                s.count.color = count > 0 ? InventoryRowView.NameColor : InventoryRowView.FailureColor;
            }
            if (nameText != null)
            {
                var item = subscribed.Definition(shownIds.Length > 0 ? shownIds[0] : null);
                nameText.text = item != null ? item.displayName : string.Empty;
            }
            if (chronoText != null) chronoText.text = subscribed.Model.Chrono.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            first = false;
        }
    }
}
