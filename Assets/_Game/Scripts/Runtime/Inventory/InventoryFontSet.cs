using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 인벤토리·퀵슬롯·재화 HUD 전용 글꼴(Step 15, DD-140). 기존 화면이 쓰는 <c>UiFontSet</c>(Noto Sans KR)은 바꾸지 않는다.
    /// 씬의 글자는 Noto로 저장되고 화면이 깨어날 때 이 에셋의 글꼴로 바뀐다. 비어 있는 칸은 저장된 글꼴을 그대로 쓰므로, 글꼴 교체·제외는 이 에셋만 고치면 된다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/UI/Inventory Font Set", fileName = "InventoryFontSet")]
    public sealed class InventoryFontSet : ScriptableObject
    {
        [Tooltip("한글 본문(마루 부리 Regular).")]
        public TMP_FontAsset bodyFont;
        [Tooltip("한글 제목·선택한 이름(마루 부리 Bold).")]
        public TMP_FontAsset titleFont;
        [Tooltip("키캡의 영문·숫자(Cinzel).")]
        public TMP_FontAsset keyFont;

        public TMP_FontAsset Get(InventoryTextRole.Role role) => role switch
        {
            InventoryTextRole.Role.Title => titleFont,
            InventoryTextRole.Role.Key => keyFont,
            _ => bodyFont,
        };

        public void Apply(Transform root)
        {
            foreach (var text in root.GetComponentsInChildren<InventoryTextRole>(true)) text.Apply(this);
        }

        public IEnumerable<TMP_FontAsset> Fonts
        {
            get
            {
                if (bodyFont != null) yield return bodyFont;
                if (titleFont != null) yield return titleFont;
            }
        }
    }
}
