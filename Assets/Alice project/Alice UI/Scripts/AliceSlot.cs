using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>물건 칸 하나 (소지품·단축 칸·상점 공용)</summary>
    public class AliceSlot : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        public Image frame, rose, icon; public TMP_Text count; public Sprite normal, empty, selected;
        public float roseEmpty = .03f, roseItem = .008f, roseSelected = .11f;
        public Action<AliceSlot> onHover, onClick;
        public AliceItem Item { get; private set; }
        public int Index { get; set; }
        bool sel, has; float dim = 1f;

        public void Set(AliceItem item, int n, bool showCount = true)
        {
            Item = item; has = item != null; icon.enabled = has && item.icon; if (has) icon.sprite = item.icon;
            if (count) { count.gameObject.SetActive(has && showCount && (item.kind == AliceItemKind.Consumable || n > 1)); count.text = n.ToString(); }
            dim = has && item.kind == AliceItemKind.Consumable && n <= 0 ? .35f : 1f; Draw();
        }
        public void Dim(float a) { dim = a; Draw(); }
        public void Select(bool on) { sel = on; Draw(); }
        void Draw()
        {
            frame.sprite = sel ? selected : has ? normal : empty; icon.color = new Color(1, 1, 1, dim);
            if (rose) rose.color = new Color(1, 1, 1, sel ? roseSelected : has ? roseItem : roseEmpty);
        }
        public void OnPointerEnter(PointerEventData e) { if (onHover != null) onHover(this); }
        public void OnPointerClick(PointerEventData e) { if (onClick != null) onClick(this); }
    }
}
