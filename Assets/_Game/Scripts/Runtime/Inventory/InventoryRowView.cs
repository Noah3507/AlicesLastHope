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
        /// <summary>줄바꿈 없는 원래 설명.</summary>
        public string DescriptionText => Item != null ? Item.description : string.Empty;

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
            if (descriptionText != null)
            {
                // 설명은 칸 폭에 맞춰 띄어쓰기 자리에서 줄을 나눈다(단어 중간 줄바꿈 방지, 7-2 사용자 검수).
                string description = item != null ? item.description : string.Empty;
                float width = descriptionText.rectTransform.rect.width - descriptionText.margin.x - descriptionText.margin.z;
                descriptionText.text = AlicesLastHope.UI.WordWrap.ByWords(descriptionText, description, width);
            }
            if (newBadge != null) newBadge.SetActive(isNew);
        }
    }
}
