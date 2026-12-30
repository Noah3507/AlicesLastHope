using UnityEngine;

namespace AliceUISystem
{
    public enum AliceItemKind { [InspectorName("소모품")] Consumable, [InspectorName("장비")] Equipment, [InspectorName("간직한 물건")] Keepsake }

    /// <summary>
    /// 아이템 하나의 이미지와 문구. 여기서 바꾸면 소지품·단축 칸·상점·획득 문구에 전부 반영됩니다.
    /// 새 아이템: 프로젝트 창 우클릭 → Create → Alice → 아이템
    /// </summary>
    [CreateAssetMenu(menuName = "Alice/아이템", fileName = "Item_New")]
    public class AliceItem : ScriptableObject
    {
        [AliceLabel("이미지 (정사각형 PNG, 배경 투명)")] public Sprite icon;
        [AliceLabel("이름")] public string displayName = "새 아이템";
        [AliceLabel("종류")] public AliceItemKind kind;
        [AliceLabel("설명", 3)] public string description;
        [AliceLabel("효과 한 줄")] public string effect;
        [AliceLabel("상점 주인의 한마디")] public string shopLine;
        [AliceLabel("상점 가격 (크로노)")] public int price;
        [AliceLabel("최대로 가질 수 있는 수")] public int maxCount = 99;
        [Tooltip("소지품 창의 큰 이미지 뒤에서 번지는 빛의 색")]
        [AliceLabel("뒤에 번지는 빛의 색")] public Color glow = new Color(0.59f, 0.16f, 0.14f, 0.34f);
        [Tooltip("하트 물약이면 되찾는 체력처럼, 게임 쪽에서 쓰는 숫자")]
        [AliceLabel("효과 수치 (게임 쪽에서 사용)")] public int amount;
    }
}
