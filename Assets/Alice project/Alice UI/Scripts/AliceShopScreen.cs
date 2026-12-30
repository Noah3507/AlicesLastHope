using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>상점. 위아래로 고르고 A·D 로 수량, F 로 사기. 줄이 5개를 넘으면 넘겨 가며 보여 줌</summary>
    public class AliceShopScreen : MonoBehaviour
    {
        [Serializable] public class Row { public RectTransform root; public AliceSlot slot; public TMP_Text itemName, owned, price; public Image coin; }
        public AliceUI ui; public AliceItem[] goods = new AliceItem[0]; public Row[] rows; public RectTransform cursor;
        public Image icon, glow; public TMP_Text itemName, line, effect, amount, total, chrono, message;
        public Color normal = new Color(.867f, .816f, .722f), chosen = new Color(.984f, .933f, .816f), off = new Color(.56f, .52f, .455f), red = new Color(.77f, .4f, .36f), money = new Color(.937f, .878f, .741f);
        int sel, top, n = 1; float openedAt, msgUntil;

        void Awake() { for (int i = 0; i < rows.Length; i++) { int k = i; rows[i].slot.onHover = s => Pick(top + k); rows[i].slot.onClick = s => Pick(top + k); } }
        void OnEnable() { openedAt = Time.unscaledTime; sel = top = 0; n = 1; ui.inventory.Changed += Draw; message.text = ""; Draw(); }
        void OnDisable() { ui.inventory.Changed -= Draw; }
        void Pick(int i) { if (goods.Length == 0) return; i = Mathf.Clamp(i, 0, goods.Length - 1); if (i != sel) n = 1; sel = i; if (sel < top) top = sel; if (sel >= top + rows.Length) top = sel - rows.Length + 1; message.text = ""; Draw(); }
        int MaxBuy(AliceItem g) { int room = g.maxCount - ui.inventory.Count(g); return Mathf.Max(1, Mathf.Min(room, g.price > 0 ? ui.inventory.chrono / g.price : room)); }
        void Draw()
        {
            chrono.text = ui.inventory.chrono.ToString("N0");
            for (int i = 0; i < rows.Length; i++)
            {
                int k = top + i; bool has = k < goods.Length && goods[k]; rows[i].root.gameObject.SetActive(has); if (!has) continue; var g = goods[k]; bool can = ui.inventory.chrono >= g.price;
                rows[i].slot.Set(g, 0, false); rows[i].slot.Select(k == sel); rows[i].slot.Dim(can ? 1f : .45f); rows[i].itemName.text = g.displayName; rows[i].itemName.color = k == sel ? chosen : can ? normal : off;
                rows[i].owned.text = AliceUIText.Fill(ui.texts.shopOwned, ui.inventory.Count(g)); rows[i].price.text = g.price.ToString("N0"); rows[i].price.color = can ? money : red; rows[i].coin.color = new Color(1, 1, 1, can ? 1f : .5f);
                if (k == sel) cursor.anchoredPosition = new Vector2(cursor.anchoredPosition.x, rows[i].root.anchoredPosition.y - 4f);
            }
            if (sel >= goods.Length || !goods[sel]) return; var c = goods[sel]; icon.sprite = c.icon; glow.color = c.glow; itemName.text = c.displayName; line.text = c.shopLine; effect.text = c.effect; amount.text = n.ToString(); total.text = (c.price * n).ToString("N0"); total.color = ui.inventory.chrono >= c.price * n ? money : red;
        }
        void Buy()
        {
            var g = goods[sel]; if (ui.inventory.Count(g) + n > g.maxCount) { message.text = ui.texts.shopFull; return; }
            if (!ui.inventory.Spend(g.price * n)) { message.text = ui.texts.shopNoMoney; return; }
            ui.inventory.Add(g, n); n = 1; message.text = ""; Draw(); if (ui.onBuy != null) ui.onBuy.Invoke(g);
        }
        void Update()
        {
            var k = Keyboard.current; if (k == null || Time.unscaledTime - openedAt < .1f) return;
            if (k.escapeKey.wasPressedThisFrame) { ui.CloseMenu(); return; } if (goods.Length == 0) return;
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Pick(sel + 1); if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) Pick(sel - 1);
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) { n = Mathf.Min(n + 1, MaxBuy(goods[sel])); Draw(); } if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) { n = Mathf.Max(1, n - 1); Draw(); }
            if (k.fKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame) Buy();
        }
    }
}
