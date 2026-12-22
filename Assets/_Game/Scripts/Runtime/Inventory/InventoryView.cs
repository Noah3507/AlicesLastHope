using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.UI;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 정식 인벤토리 화면(Step 15, B안, DD-140). 그리기와 줄 판정만 하고 선택·사용·등록 규칙은 <see cref="InventoryController"/>가 정한다.
    /// 좌표는 1920×1080 화면 왼쪽 위 기준이다. 캔버스 논리 높이가 978보다 낮으면(21:9) 패널 묶음만 왼쪽 위 기준으로 줄이고 DIM은 항상 전체 화면을 덮는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryView : MonoBehaviour
    {
        public const string TitleText = "소지품";
        public const string EquippedText = "장착";
        public const string HeldText = "가진 물건";
        public const string EmptyText = "획득한 아이템이 없습니다.";
        public const string NoWeaponText = "장착한 무기 없음";
        public const string UseGuideText = "사용", SlotGuideText = "퀵슬롯 등록", CloseGuideText = "닫기";

        public static readonly Vector2 PanelPosition = new(54f, 165f);
        public static readonly Vector2 PanelSize = new(600f, 729f);
        /// <summary>조작 안내까지 다 보이는 데 필요한 논리 높이.</summary>
        public const float RequiredHeight = 978f;
        public const float ListTop = 429f, ListHeight = 405f;
        public const float UpperDividerTop = 372f, HeldHeadingTop = 399f;
        public const float OpenSeconds = 0.2f, CloseSeconds = 0.15f, SlidePixels = 40f, DisabledAlpha = 0.4f;

        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text emptyText;
        [SerializeField] InventoryRowView equipRow;
        [SerializeField] RectTransform upperDivider;
        [SerializeField] RectTransform heldHeading;
        [Tooltip("목록이 보이는 영역(넘치면 잘린다).")]
        [SerializeField] RectTransform viewport;
        [SerializeField] RectTransform rowRoot;
        [SerializeField] InventoryRowView rowTemplate;
        [SerializeField] CanvasGroup useGuide;
        [SerializeField] CanvasGroup slotGuide;
        [SerializeField] CanvasGroup closeGuide;
        [SerializeField] InventoryFontSet fonts;

        readonly List<InventoryRowView> rows = new();
        readonly Stack<InventoryRowView> pool = new();
        PlayerInventory inventory;
        RectTransform canvasRoot;
        string selectedId;
        float openT, scroll;
        bool open;

        /// <summary>열려 있는지(닫는 연출 중이면 false).</summary>
        public bool IsVisible => open && isActiveAndEnabled;
        /// <summary>화면에 조금이라도 그려지는지(닫는 연출 포함).</summary>
        public bool IsDrawn => group != null && group.alpha > 0f;
        public RectTransform Panel => panel;
        public RectTransform Viewport => viewport;
        /// <summary>가진 물건 줄(위에서 아래 순서, 사라지는 중인 줄 포함).</summary>
        public IReadOnlyList<InventoryRowView> Rows => rows;
        public InventoryRowView EquipRow => equipRow;
        public int VisibleRowCount => rows.Count(r => !r.IsRemoving);
        public TMP_Text TitleLabel => titleText;
        public TMP_Text EmptyLabel => emptyText;
        public InventoryFontSet Fonts => fonts;
        public float UseGuideAlpha => useGuide != null ? useGuide.alpha : 0f;
        public float SlotGuideAlpha => slotGuide != null ? slotGuide.alpha : 0f;
        public float CloseGuideAlpha => closeGuide != null ? closeGuide.alpha : 0f;
        public float ScrollOffset => scroll;
        public float FitScale => panel != null ? panel.localScale.x : 1f;
        public string SelectedId => selectedId;

        public InventoryRowView RowOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (equipRow != null && equipRow.Id == id) return equipRow;
            foreach (var r in rows) if (r.Id == id && !r.IsRemoving) return r;
            return null;
        }

        void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (fonts != null) fonts.Apply(transform);
            if (equipRow != null) equipRow.SetFonts(fonts);
            HideNow();
        }

        void OnDisable() => HideNow();

        void HideNow()
        {
            open = false;
            openT = 0f;
            inventory = null;
            foreach (var r in rows) Recycle(r);
            rows.Clear();
            ApplyOpen();
        }

        // ------------------------------------------------------------------ 열기·닫기·갱신

        public void Open(PlayerInventory source, string selected)
        {
            inventory = source;
            open = true;
            scroll = 0f;
            foreach (var r in rows) Recycle(r);
            rows.Clear();
            if (equipRow != null) equipRow.ResetState(); // 닫기 전의 실패 문구·흔들림이 이어지지 않게
            Rebuild(false);
            ApplySelection(selected, true);
            Layout();
            ApplyOpen();
        }

        /// <param name="immediate">사망·씬 전환 등 강제 종료: 닫는 연출 없이 바로 숨긴다.</param>
        public void Close(bool immediate)
        {
            open = false;
            inventory = null;
            if (immediate) HideNow();
        }

        /// <summary>수량·등록·새 물건 표시가 바뀌었다. 줄을 맞추고 선택을 다시 적용한다.</summary>
        public void Refresh(string selected)
        {
            if (!open || inventory == null) return;
            Rebuild(true);
            ApplySelection(selected, false);
            Layout();
        }

        public void Select(string id)
        {
            if (open) ApplySelection(id, false);
        }

        void Rebuild(bool animate)
        {
            var weapon = inventory.FirstOfKind(ItemKind.Weapon);
            if (equipRow != null)
            {
                if (equipRow.Item != weapon) equipRow.ResetState();
                equipRow.Bind(weapon, weapon != null ? 1 : 0, weapon != null && inventory.IsNew(weapon), -1, false);
            }
            var ordered = InventoryListLogic.Order(inventory.Listed);
            var next = new List<InventoryRowView>();
            foreach (var item in ordered)
            {
                var row = rows.Find(r => r.Item == item) ?? NewRow();
                if (row == null) return;
                row.Bind(item, inventory.CountOf(item.id), inventory.IsNew(item), inventory.SlotOf(item.id), animate);
                next.Add(row);
            }
            for (int i = 0; i < rows.Count; i++) // 없어진 줄은 제자리에서 사라진다
            {
                if (next.Contains(rows[i])) continue;
                rows[i].BeginRemove();
                next.Insert(Mathf.Min(i, next.Count), rows[i]);
            }
            rows.Clear();
            rows.AddRange(next);
            if (emptyText != null) emptyText.gameObject.SetActive(rows.Count == 0);
        }

        InventoryRowView NewRow()
        {
            if (rowTemplate == null || rowRoot == null) return null;
            var row = pool.Count > 0 ? pool.Pop() : Instantiate(rowTemplate, rowRoot);
            row.name = "Row";
            row.gameObject.SetActive(true);
            row.SetFonts(fonts);
            row.ResetState();
            return row;
        }

        void Recycle(InventoryRowView row)
        {
            if (row == null) return;
            row.gameObject.SetActive(false);
            pool.Push(row);
        }

        void ApplySelection(string id, bool snap)
        {
            selectedId = id;
            if (equipRow != null) equipRow.SetSelected(id != null && equipRow.Id == id, snap);
            foreach (var r in rows) if (!r.IsRemoving) r.SetSelected(id != null && r.Id == id, snap);
            // 쓸 수 없는 동작은 흐리게 보이지만 누르면 이유를 알려 준다. 닫기는 언제나 또렷하다.
            float usable = ItemIds.CanQuickSlot(id) ? 1f : DisabledAlpha;
            if (useGuide != null) useGuide.alpha = usable;
            if (slotGuide != null) slotGuide.alpha = usable;
            if (closeGuide != null) closeGuide.alpha = 1f;
            RevealSelected();
        }

        public void PlayUseSuccess(string id)
        {
            var row = RowOf(id);
            if (row == null) return;
            row.ClearFailure();
            row.PlayUseSuccess();
        }

        public void ShowFailure(string message)
        {
            var row = RowOf(selectedId);
            if (row != null) row.ShowFailure(message);
        }

        public void ClearFailure()
        {
            var row = RowOf(selectedId);
            if (row != null) row.ClearFailure();
        }

        // ------------------------------------------------------------------ 판정·스크롤

        /// <summary>화면 좌표에 있는 줄의 아이템(없으면 null). 목록 영역 밖으로 잘린 부분과 사라지는 줄은 고를 수 없다.</summary>
        public string HitTest(Vector2 screen)
        {
            if (!open) return null;
            var cam = EventCamera;
            if (equipRow != null && equipRow.Item != null && Contains(equipRow.Body, screen, cam)) return equipRow.Id;
            if (viewport == null || !Contains(viewport, screen, cam)) return null;
            foreach (var r in rows)
                if (!r.IsRemoving && Contains(r.Body, screen, cam)) return r.Id;
            return null;
        }

        static bool Contains(RectTransform rect, Vector2 screen, Camera cam) => rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, cam);

        Camera EventCamera
        {
            get
            {
                var canvas = GetComponentInParent<Canvas>();
                return canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
            }
        }

        float TargetViewHeight => ListHeight - (equipRow != null && equipRow.IsSelected ? InventoryRowView.DescriptionHeight : 0f);
        float MaxScroll => Mathf.Max(0f, rows.Sum(r => r.TargetHeight) - TargetViewHeight);

        /// <summary>목록이 넘칠 때만 한 줄씩 움직인다. direction 1 = 아래쪽 줄을 보인다. 움직였으면 true.</summary>
        public bool Scroll(int direction)
        {
            float before = scroll;
            scroll = Mathf.Clamp(scroll + direction * InventoryRowView.RowHeight, 0f, MaxScroll);
            if (Mathf.Approximately(before, scroll)) return false;
            Layout();
            return true;
        }

        /// <summary>고른 줄과 펼친 설명이 목록 영역 안에 들어오게 한다.</summary>
        void RevealSelected()
        {
            float y = 0f;
            foreach (var r in rows)
            {
                if (r.IsSelected)
                {
                    scroll = Mathf.Max(scroll, y + r.TargetHeight - TargetViewHeight);
                    scroll = Mathf.Min(scroll, y);
                    break;
                }
                y += r.TargetHeight;
            }
            scroll = Mathf.Clamp(scroll, 0f, MaxScroll);
        }

        // ------------------------------------------------------------------ 연출

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float target = open ? 1f : 0f;
            if (!open && openT <= 0f) return;
            openT = Mathf.MoveTowards(openT, target, dt / (open ? OpenSeconds : CloseSeconds));
            if (!open && openT <= 0f) { HideNow(); return; }
            if (equipRow != null) equipRow.Tick(dt);
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                rows[i].Tick(dt);
                if (!rows[i].IsRemoved) continue;
                Recycle(rows[i]);
                rows.RemoveAt(i);
            }
            if (emptyText != null && emptyText.gameObject.activeSelf != (rows.Count == 0)) emptyText.gameObject.SetActive(rows.Count == 0);
            Layout();
            ApplyOpen();
        }

        void Layout()
        {
            float shift = equipRow != null ? equipRow.ExpandedHeight : 0f;
            SetTop(upperDivider, UpperDividerTop + shift);
            SetTop(heldHeading, HeldHeadingTop + shift);
            SetTop(viewport, ListTop + shift);
            if (viewport != null) viewport.sizeDelta = new Vector2(viewport.sizeDelta.x, ListHeight - shift);
            if (rowRoot != null) rowRoot.anchoredPosition = new Vector2(0f, scroll);
            float y = 0f;
            foreach (var r in rows)
            {
                ((RectTransform)r.transform).anchoredPosition = new Vector2(0f, -y);
                y += r.Height;
            }
        }

        static void SetTop(RectTransform rect, float screenY)
        {
            if (rect != null) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, PanelPosition.y - screenY);
        }

        void ApplyOpen()
        {
            float t = Mathf.SmoothStep(0f, 1f, openT);
            if (group != null)
            {
                group.alpha = t;
                group.blocksRaycasts = false; // 줄 판정은 HitTest가 직접 한다
                group.interactable = false;
            }
            if (panel == null) return;
            float scale = 1f;
            if (canvasRoot == null)
            {
                var canvas = GetComponentInParent<Canvas>();
                if (canvas != null) canvasRoot = canvas.rootCanvas.transform as RectTransform;
            }
            if (canvasRoot != null && canvasRoot.rect.height > 0f) scale = Mathf.Min(1f, canvasRoot.rect.height / RequiredHeight);
            panel.localScale = new Vector3(scale, scale, 1f);
            panel.anchoredPosition = new Vector2(PanelPosition.x * scale - SlidePixels * (1f - t), -PanelPosition.y * scale);
        }

        // ------------------------------------------------------------------ 글자 준비

        /// <summary>처음 열 때 글자 생성으로 끊기지 않게, 화면 문구와 아이템 문구의 글자를 미리 만든다(스테이지 시작 암전 중).</summary>
        public void Prewarm(IEnumerable<ItemDefinition> items)
        {
            if (fonts == null) return;
            var texts = new List<string> { TitleText, EquippedText, HeldText, EmptyText, NoWeaponText, UseGuideText, SlotGuideText, CloseGuideText, "× 0123456789 / 소지 퀵슬롯 번 크로노 ," };
            texts.AddRange(ItemUseTexts.All);
            if (items != null)
                foreach (var i in items)
                    if (i != null) texts.AddRange(new[] { i.displayName, i.description, i.effect, i.category });
            GlyphPrewarm.Prewarm(fonts.Fonts, texts);
            if (fonts.keyFont != null) GlyphPrewarm.Prewarm(new[] { fonts.keyFont }, new[] { "F1~4Esc" });
        }
    }
}
