using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>아이템 종류(7-2 임시 최소 범위). 정식 인벤토리 기획 전까지 이 두 가지만 둔다(Docs/Systems/Inventory.md).</summary>
    public enum ItemKind
    {
        /// <summary>진행용 열쇠 아이템(접이식 자).</summary>
        KeyItem = 0,
        /// <summary>무기(티스푼). 전투 시스템이 생기면 <see cref="PlayerInventory.FirstOfKind"/>로 연결한다.</summary>
        Weapon = 1,
    }

    /// <summary>아이템 정의 데이터(이름·설명·아이콘·종류). 보유 로직과 UI는 이 데이터만 참조한다.</summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Item Definition", fileName = "Item_")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Tooltip("고유 식별자(예: item.folding_ruler). 중복 보유 판정에 쓴다.")]
        public string id;
        public string displayName;
        [TextArea] public string description;
        [Tooltip("없으면 UI는 이름 문구만 보여 준다(아이콘 미제작, 임시).")]
        public Sprite icon;
        public ItemKind kind = ItemKind.KeyItem;

        public override string ToString() => string.IsNullOrEmpty(id) ? name : id;
    }
}
