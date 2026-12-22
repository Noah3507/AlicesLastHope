using TMPro;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>인벤토리·신규 HUD 글자의 역할. <see cref="InventoryFontSet"/>이 이 표시를 보고 글꼴을 정한다.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class InventoryTextRole : MonoBehaviour
    {
        public enum Role { Body = 0, Title = 1, Key = 2 }

        public Role role;

        public void Apply(InventoryFontSet set)
        {
            var font = set != null ? set.Get(role) : null;
            var text = GetComponent<TMP_Text>();
            if (font != null && text != null && text.font != font) text.font = font;
        }
    }
}
