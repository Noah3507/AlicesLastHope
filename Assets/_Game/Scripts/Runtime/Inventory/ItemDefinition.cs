using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>아이템 종류. 직렬화 값이므로 기존 번호를 바꾸지 않고 뒤에만 추가한다.</summary>
    public enum ItemKind
    {
        /// <summary>진행용 열쇠 아이템(접이식 자).</summary>
        KeyItem = 0,
        /// <summary>무기(티스푼). 전투 시스템은 <see cref="PlayerInventory.FirstOfKind"/>로 찾는다.</summary>
        Weapon = 1,
        /// <summary>쓰면 1개씩 줄어드는 소비 아이템(회복 물약).</summary>
        Consumable = 2,
        /// <summary>제작 재료(버섯). 직접 쓸 수 없다.</summary>
        Material = 3,
    }

    /// <summary>아이템 정의 데이터(이름·설명·아이콘·종류). 보유 로직과 UI는 이 데이터만 참조한다.</summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Item Definition", fileName = "Item_")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Tooltip("고유 식별자(예: item.folding_ruler). 보유 판정·세션 이월에 쓴다.")]
        public string id;
        public string displayName;
        [Tooltip("펼친 설명의 이야기 문구(최대 2줄).")]
        [TextArea] public string description;
        [Tooltip("펼친 설명의 효과 문구(1줄).")]
        public string effect;
        [Tooltip("정보 줄의 분류(물약·도구·재료·무기).")]
        public string category;
        public Sprite icon;
        public ItemKind kind = ItemKind.KeyItem;
        [Tooltip("소비 아이템이 회복하는 체력.")]
        [Min(0)] public int healAmount;

        /// <summary>여러 개를 가질 수 있는지. 아니면 같은 아이템을 다시 넣을 수 없다.</summary>
        public bool IsStackable => kind == ItemKind.Consumable || kind == ItemKind.Material;

        public override string ToString() => string.IsNullOrEmpty(id) ? name : id;
    }
}
