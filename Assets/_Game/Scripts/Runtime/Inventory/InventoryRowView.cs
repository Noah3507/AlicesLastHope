using AlicesLastHope.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 인벤토리 한 줄과 그 아래로 펼쳐지는 설명(Step 15, B안). 보유 로직을 모르고 받은 값만 그린다.
    /// 모든 연출은 0~1 진행도를 목표로 이어서 움직이므로(unscaled time) 빠르게 선택을 바꿔도 중간 상태가 남지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryRowView : MonoBehaviour
    {
        public const float RowHeight = 75f, DescriptionHeight = 156f, BarWidth = 4f;
        public const float BarSeconds = 0.1f, ExpandSeconds = 0.15f, PopSeconds = 0.15f, RemoveSeconds = 0.15f;
        public const float FailureSeconds = 1.5f, ShakeSeconds = 0.2f, ShakePixels = 4f;
        const float CountRight = 18f, BadgeGap = 18f, NewGap = 10f, StoryLine = 27f;

        public static readonly Color NameColor = Rgb(0xFFF4D9), SelectedNameColor = Rgb(0xEED097);
        public static readonly Color GoldColor = Rgb(0xD9C08A), StoryColor = Rgb(0xC9BBA0), FailureColor = Rgb(0xE8806E);

        static Color Rgb(int v) => new(((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f, 1f);

        [SerializeField] CanvasGroup group;
        [Tooltip("흔들리는 줄 내용(75px).")]
        [SerializeField] RectTransform body;
        [SerializeField] Image background;
        [SerializeField] RectTransform bar;
        [SerializeField] Image icon;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text countText;
        [SerializeField] Image badge;
        [SerializeField] Image newBadge;
        [Tooltip("펼친 설명(높이 0→156, 넘치는 부분은 잘린다).")]
        [SerializeField] RectTransform details;
        [SerializeField] TMP_Text effectText;
        [SerializeField] TMP_Text descriptionText;
        [SerializeField] TMP_Text infoText;
        [Tooltip("퀵슬롯 번호 그림 1~4.")]
        [SerializeField] Sprite[] badgeSprites = System.Array.Empty<Sprite>();

        InventoryFontSet fonts;
        TMP_FontAsset regularFont;
        float barT, expandT, removeT = -1f, collapseT;
        float usePop = -1f, badgePop = -1f, shake = -1f, failureLeft;
        int slot = -1;
        string info = string.Empty;

        public TMP_Text NameLabel => nameText;
        public TMP_Text DescriptionLabel => descriptionText;
        public TMP_Text EffectLabel => effectText;
        public TMP_Text InfoLabel => infoText;
        public TMP_Text CountLabel => countText;
        public Image Icon => icon;
        public RectTransform Body => body;
        public RectTransform Details => details;
        public bool ShowsNew => newBadge != null && newBadge.gameObject.activeSelf;
        public bool ShowsBadge => badge != null && badge.gameObject.activeSelf;
        public bool ShowsFailure => failureLeft > 0f;
        public ItemDefinition Item { get; private set; }
        public string Id => Item != null ? Item.id : null;
        /// <summary>줄바꿈 없는 원래 이야기 문구.</summary>
        public string DescriptionText => Item != null ? Item.description : string.Empty;
        public bool IsSelected { get; private set; }
        public bool IsRemoving => removeT >= 0f;
        public bool IsRemoved => removeT >= 1f && collapseT >= 1f;
        /// <summary>지금 차지하는 높이(줄 + 펼친 설명).</summary>
        public float Height => RowHeight * (1f - Smooth(collapseT)) + DescriptionHeight * Smooth(expandT);
        public float ExpandedHeight => DescriptionHeight * Smooth(expandT);
        /// <summary>연출이 끝난 뒤 차지할 높이.</summary>
        public float TargetHeight => IsRemoving ? 0f : RowHeight + (IsSelected ? DescriptionHeight : 0f);

        static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        internal void SetFonts(InventoryFontSet set) => fonts = set;

        /// <summary>재사용 전에 모든 연출 상태를 지운다.</summary>
        internal void ResetState()
        {
            Item = null;
            IsSelected = false;
            barT = expandT = collapseT = 0f;
            removeT = usePop = badgePop = shake = -1f;
            failureLeft = 0f;
            slot = -1;
            ApplyVisuals();
        }

        /// <param name="slotIndex">등록된 퀵슬롯(0~3). 없으면 -1.</param>
        /// <param name="animate">등록 칸이 바뀌었을 때 배지를 강조할지.</param>
        public void Bind(ItemDefinition item, int count, bool isNew, int slotIndex, bool animate)
        {
            bool itemChanged = Item != item;
            Item = item;
            bool weapon = item != null && item.kind == ItemKind.Weapon;
            bool empty = item != null && !weapon && count <= 0;
            if (icon != null)
            {
                icon.sprite = item != null ? item.icon : null;
                icon.enabled = item != null && item.icon != null;
                icon.color = new Color(1f, 1f, 1f, empty ? 0.4f : 1f);
            }
            SetText(nameText, item != null ? item.displayName : InventoryView.NoWeaponText);
            SetText(countText, item == null ? string.Empty : weapon ? item.category : "× " + count);
            if (countText != null) countText.color = empty ? FailureColor : weapon ? StoryColor : NameColor;
            if (itemChanged)
            {
                SetText(effectText, item != null ? item.effect : string.Empty);
                WrapStory();
                failureLeft = 0f;
            }
            info = item == null ? string.Empty
                : weapon ? item.category
                : item.category + " / 소지 " + count + (slotIndex >= 0 ? " / 퀵슬롯 " + (slotIndex + 1) + "번" : string.Empty);
            if (animate && !itemChanged && slotIndex >= 0 && slotIndex != slot) badgePop = 0f;
            slot = slotIndex;
            if (badge != null)
            {
                bool show = slot >= 0 && slot < badgeSprites.Length;
                if (show) badge.sprite = badgeSprites[slot];
                badge.gameObject.SetActive(show);
            }
            if (newBadge != null) newBadge.gameObject.SetActive(isNew);
            if (removeT >= 0f) { removeT = -1f; collapseT = 0f; } // 사라지는 중에 다시 얻었다
            ApplyVisuals();
        }

        static void SetText(TMP_Text label, string text)
        {
            if (label != null && label.text != text) label.text = text;
        }

        /// <summary>이야기는 최대 2줄: 두 문장이 각각 한 줄에 들어가면 문장 사이에서, 아니면 띄어쓰기 자리에서 나눈다.</summary>
        void WrapStory()
        {
            if (descriptionText == null) return;
            string story = DescriptionText;
            float width = descriptionText.rectTransform.rect.width;
            var face = descriptionText.font != null ? descriptionText.font.faceInfo : default;
            if (face.pointSize > 0f) // 줄 간격을 27px로 맞춘다
                descriptionText.lineSpacing = (StoryLine / descriptionText.fontSize - face.lineHeight / face.pointSize * face.scale) * 100f;
            int stop = story.IndexOf(". ", System.StringComparison.Ordinal);
            if (stop > 0)
            {
                string a = story.Substring(0, stop + 1), b = story.Substring(stop + 2);
                if (descriptionText.GetPreferredValues(a).x <= width && descriptionText.GetPreferredValues(b).x <= width)
                {
                    descriptionText.text = a + "\n" + b;
                    return;
                }
            }
            descriptionText.text = WordWrap.ByWords(descriptionText, story, width);
        }

        public void SetSelected(bool selected, bool snap)
        {
            if (IsSelected != selected)
            {
                IsSelected = selected;
                failureLeft = 0f;
                shake = -1f;
            }
            if (snap) barT = expandT = selected ? 1f : 0f;
            ApplyVisuals();
        }

        public void ShowFailure(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            failureLeft = FailureSeconds;
            shake = 0f;
            SetText(infoText, message);
            ApplyVisuals();
        }

        public void ClearFailure()
        {
            failureLeft = 0f;
            shake = -1f;
            ApplyVisuals();
        }

        public void PlayUseSuccess() => usePop = 0f;

        /// <summary>줄 제거 연출을 시작한다(0.15초 사라지고 0.15초 동안 아래 줄이 올라온다).</summary>
        internal void BeginRemove()
        {
            if (IsRemoving) return;
            IsSelected = false;
            removeT = 0f;
        }

        internal void Tick(float dt)
        {
            barT = Mathf.MoveTowards(barT, IsSelected ? 1f : 0f, dt / BarSeconds);
            expandT = Mathf.MoveTowards(expandT, IsSelected ? 1f : 0f, dt / ExpandSeconds);
            if (removeT >= 1f) collapseT = Mathf.MoveTowards(collapseT, 1f, dt / RemoveSeconds);
            else if (removeT >= 0f) removeT = Mathf.MoveTowards(removeT, 1f, dt / RemoveSeconds);
            Advance(ref usePop, dt / PopSeconds);
            Advance(ref badgePop, dt / PopSeconds);
            Advance(ref shake, dt / ShakeSeconds);
            if (failureLeft > 0f) failureLeft -= dt;
            ApplyVisuals();
        }

        static void Advance(ref float t, float step)
        {
            if (t < 0f) return;
            t += step;
            if (t >= 1f) t = -1f;
        }

        void ApplyVisuals()
        {
            if (group != null) group.alpha = removeT >= 0f ? 1f - removeT : 1f;
            if (background != null) { var c = GoldColor; c.a = 0.1f * barT; background.color = c; }
            if (bar != null) bar.sizeDelta = new Vector2(BarWidth, RowHeight * barT);
            if (body != null) body.anchoredPosition = new Vector2(shake >= 0f ? ShakePixels * Mathf.Sin(shake * Mathf.PI * 4f) : 0f, 0f);
            if (details != null)
            {
                details.sizeDelta = new Vector2(details.sizeDelta.x, ExpandedHeight);
                bool show = expandT > 0f && Item != null;
                if (details.gameObject.activeSelf != show) details.gameObject.SetActive(show);
            }
            if (icon != null) icon.rectTransform.localScale = Vector3.one * (usePop >= 0f ? Mathf.Lerp(1.15f, 1f, usePop) : 1f);
            if (badge != null) badge.rectTransform.localScale = Vector3.one * (badgePop >= 0f ? Mathf.Lerp(1.3f, 1f, badgePop) : 1f);
            if (infoText != null)
            {
                bool failing = failureLeft > 0f;
                if (!failing) SetText(infoText, info);
                infoText.color = failing ? FailureColor : GoldColor;
            }
            if (nameText != null)
            {
                nameText.color = Item == null ? StoryColor : IsSelected ? SelectedNameColor : NameColor;
                if (regularFont == null) regularFont = nameText.font;
                var font = IsSelected && fonts != null && fonts.titleFont != null ? fonts.titleFont : fonts != null && fonts.bodyFont != null ? fonts.bodyFont : regularFont;
                if (font != null && nameText.font != font) nameText.font = font;
            }
            PlaceMarks();
        }

        /// <summary>새 물건 표시는 이름 바로 오른쪽, 번호 배지는 수량 바로 왼쪽.</summary>
        void PlaceMarks()
        {
            if (ShowsNew && nameText != null)
            {
                newBadge.rectTransform.anchoredPosition = new Vector2(nameText.rectTransform.anchoredPosition.x + nameText.preferredWidth + NewGap, newBadge.rectTransform.anchoredPosition.y);
                newBadge.color = new Color(1f, 1f, 1f, 0.8f + 0.2f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f));
            }
            if (ShowsBadge && countText != null)
                badge.rectTransform.anchoredPosition = new Vector2(-(CountRight + countText.preferredWidth + BadgeGap + badge.rectTransform.sizeDelta.x * 0.5f), 0f);
        }
    }
}
