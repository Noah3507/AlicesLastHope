using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Inventory
{
    /// <summary>인벤토리 한 줄(아이콘·이름·설명·NEW). 선택 표시는 없다(선택·사용 기능이 없으므로 가짜 선택을 두지 않음).</summary>
    [DisallowMultipleComponent]
    public sealed class InventoryRowView : MonoBehaviour
    {
        [SerializeField] Image icon;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text descriptionText;
        [SerializeField] GameObject newBadge;

        public TMP_Text NameLabel => nameText;
        public TMP_Text DescriptionLabel => descriptionText;
        public Image Icon => icon;
        public bool ShowsNew => newBadge != null && newBadge.activeSelf;
        public ItemDefinition Item { get; private set; }

        internal void Configure(Image iconImage, TMP_Text nameLabel, TMP_Text descriptionLabel, GameObject badge)
        {
            icon = iconImage;
            nameText = nameLabel;
            descriptionText = descriptionLabel;
            newBadge = badge;
        }

        public void Bind(ItemDefinition item, bool isNew)
        {
            Item = item;
            bool hasIcon = item != null && item.icon != null;
            if (icon != null)
            {
                icon.sprite = hasIcon ? item.icon : null;
                icon.enabled = hasIcon;
            }
            if (nameText != null) nameText.text = item != null ? item.displayName : string.Empty;
            if (descriptionText != null) descriptionText.text = item != null ? item.description : string.Empty;
            if (newBadge != null) newBadge.SetActive(isNew);
        }
    }
}
