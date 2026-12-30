using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>소지품 창. 방향키/WASD·마우스로 고르고, 1~4 로 단축 칸에 담고, F 로 사용, Q·E 로 탭 넘김</summary>
    public class AliceInventoryScreen : MonoBehaviour
    {
        public AliceUI ui; public AliceSlot[] slots, hotSlots; public int columns = 6; public TMP_Text[] tabs; public RectTransform tabLine;
        public GameObject detail; public Image icon, glow; public TMP_Text itemName, description, effect, chrono, emptyText; public GameObject useHint, hotkeyHint; public AliceFade tip; public TMP_Text tipText;
        public Color tabOn = new Color(.953f, .894f, .76f), tabOff = new Color(.725f, .67f, .576f);
        // [AlicesLastHope] 게임에 붙일 때: 키 입력·단축 칸 등록·사용·처음 안내는 게임 쪽(InventoryController)이 맡고, 이 창은 고른 물건만 알려 준다.
        [Tooltip("켜면 키 입력·등록·사용·처음 안내를 게임 쪽이 맡음")] public bool gameControlled;
        public Action<AliceItem> onPicked; public Action<int> onAssign;
        readonly List<AliceInventory.Entry> list = new List<AliceInventory.Entry>(); int tab, sel; float openedAt; static bool tipsShown; float tipAt = -1f;

        void Awake()
        {
            for (int i = 0; i < slots.Length; i++) { slots[i].Index = i; slots[i].onHover = s => { if (s.Item) PickByUser(s.Index); }; slots[i].onClick = s => { if (s.Item) PickByUser(s.Index); }; }
            for (int i = 0; i < hotSlots.Length; i++) { hotSlots[i].Index = i; hotSlots[i].onClick = s => Assign(s.Index); }
            for (int i = 0; i < tabs.Length; i++) { int k = i; var b = tabs[i].gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => ChangeTab(k - tab)); tabs[i].raycastTarget = true; }
        }
        void OnEnable()
        {
            openedAt = Time.unscaledTime; ui.inventory.Changed += Refresh; tab = 0; sel = 0; Refresh(); tip.Hide(true); tipAt = -1f;
            if (!gameControlled && !tipsShown) { tipsShown = true; tipText.text = ui.texts.inventoryTip1; tip.Show(3f); tipAt = Time.unscaledTime + 3.9f; }
        }
        void OnDisable() { ui.inventory.Changed -= Refresh; }
        public static void ResetTips() { tipsShown = false; }

        void SetTab(int t) { tab = (t + tabs.Length) % tabs.Length; sel = 0; Refresh(); }
        void Pick(int i) { sel = Mathf.Clamp(i, 0, Mathf.Max(0, list.Count - 1)); Draw(); }
        void PickByUser(int i) { Pick(i); if (onPicked != null) onPicked(Current); }
        public int Tab { get { return tab; } }
        /// <summary>탭 넘기기 (Q·E, 탭 클릭). 그 탭의 첫 물건을 고름</summary>
        public void ChangeTab(int d) { SetTab(tab + d); if (onPicked != null) onPicked(Current); }
        /// <summary>방향키로 고르기</summary>
        public void Move(int dx, int dy)
        {
            int to = sel + dx + dy * columns; if (dy != 0 && (to < 0 || to >= list.Count)) return; PickByUser(to);
        }
        /// <summary>이 물건을 고름. 지금 탭에 없으면 false</summary>
        public bool PickItem(AliceItem item) { for (int i = 0; i < list.Count; i++) if (list[i].item == item) { Pick(i); return true; } return false; }
        public AliceItem Current { get { return sel < list.Count ? list[sel].item : null; } }

        void Refresh()
        {
            list.Clear(); foreach (var e in ui.inventory.items) if (e.item && (tab == 0 || (int)e.item.kind == tab - 1)) list.Add(e);
            for (int i = 0; i < slots.Length; i++) slots[i].Set(i < list.Count ? list[i].item : null, i < list.Count ? list[i].count : 0);
            for (int i = 0; i < hotSlots.Length; i++) { var h = ui.inventory.hotkeys[i]; hotSlots[i].Set(h, h ? ui.inventory.Count(h) : 0); }
            chrono.text = ui.inventory.chrono.ToString("N0"); Pick(sel);
        }
        void Draw()
        {
            for (int i = 0; i < slots.Length; i++) slots[i].Select(i == sel && i < list.Count);
            for (int i = 0; i < tabs.Length; i++) tabs[i].color = i == tab ? tabOn : tabOff;
            var c = Current; detail.SetActive(c); emptyText.gameObject.SetActive(!c); bool use = c && c.kind == AliceItemKind.Consumable; useHint.SetActive(use); hotkeyHint.SetActive(use); if (!c) return;
            icon.sprite = c.icon; icon.enabled = c.icon; glow.color = c.glow; itemName.text = c.displayName; description.text = c.description; effect.text = c.effect;
        }
        void LateUpdate()
        {
            var r = tabs[tab].rectTransform; tabLine.position = new Vector3(r.TransformPoint(r.rect.center).x, tabLine.position.y, tabLine.position.z);
        }
        void Assign(int slot) { if (gameControlled) { if (onAssign != null) onAssign(slot); return; } var c = Current; if (c && c.kind == AliceItemKind.Consumable) ui.inventory.SetHotkey(slot, c); }

        void Update()
        {
            if (tipAt > 0f && Time.unscaledTime > tipAt) { tipAt = -1f; tipText.text = ui.texts.inventoryTip2; tip.Show(3f); }
            if (gameControlled) return; var k = Keyboard.current; if (k == null || Time.unscaledTime - openedAt < .1f) return;
            if (k.iKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame) { ui.CloseMenu(); return; }
            if (k.qKey.wasPressedThisFrame) ChangeTab(-1); if (k.eKey.wasPressedThisFrame) ChangeTab(1);
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) Move(1, 0);
            if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) Move(-1, 0);
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Move(0, 1);
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) Move(0, -1);
            for (int i = 0; i < 4; i++) if (k[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) Assign(i);
            if ((k.fKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame) && Current) ui.TryUse(Current);
        }
    }
}
