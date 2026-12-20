using AlicesLastHope.Inventory;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>CombatTest 시작 시 시험용 티스푼을 이 씬의 인벤토리에 넣는다(개발 전용, 세션·저장과 무관). Ctrl+Shift+4로 회수·재부여할 수 있다.</summary>
    public sealed class DevCombatStartItems : MonoBehaviour
    {
        [SerializeField] PlayerInventory inventory;
        [SerializeField] ItemDefinition[] items;

        public void Configure(PlayerInventory target, params ItemDefinition[] give)
        {
            inventory = target;
            items = give;
        }

        void Start()
        {
            if (inventory == null || items == null) return;
            foreach (var item in items) if (item != null) inventory.Add(item);
        }
    }
}
