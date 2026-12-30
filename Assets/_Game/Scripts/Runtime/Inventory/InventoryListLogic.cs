using System.Collections.Generic;

namespace AlicesLastHope.Inventory
{
    /// <summary>인벤토리 목록의 순서와 선택 규칙(순수 로직, Step 15).</summary>
    public static class InventoryListLogic
    {
        /// <summary>정식 인벤토리에 보일 물건(Step 18-1): 하트 물약 → 무기 → 자 → 버섯, 같은 종류는 획득 순서. 0개가 된 물약은 빼고 단축 칸 등록만 남긴다.</summary>
        public static List<ItemDefinition> Shown(PlayerInventory inventory)
        {
            var result = new List<ItemDefinition>();
            var listed = Order(inventory.Listed);
            foreach (var item in listed) if (item.kind == ItemKind.Consumable && inventory.CountOf(item.id) > 0) result.Add(item);
            if (inventory.FirstOfKind(ItemKind.Weapon) is { } weapon) result.Add(weapon);
            foreach (var item in listed) if (item.kind != ItemKind.Consumable) result.Add(item);
            return result;
        }

        /// <summary>가진 물건 순서: 하트 물약(소비) → 자(도구) → 버섯(재료). 같은 종류는 획득 순서. 무기는 장착 칸에 따로 보인다.</summary>
        public static List<ItemDefinition> Order(IReadOnlyList<ItemDefinition> listed)
        {
            var result = new List<ItemDefinition>();
            foreach (var kind in new[] { ItemKind.Consumable, ItemKind.KeyItem, ItemKind.Material })
                foreach (var item in listed)
                    if (item != null && item.kind == kind) result.Add(item);
            return result;
        }

        /// <summary>
        /// 열 때 고를 아이템: preferred(거인의 방 튜토리얼의 자) → 마지막으로 직접 고른 것 → 하트 물약 → 첫 줄 → 장착 무기 → 없음(null).
        /// 자동 선택이므로 새 물건 표시는 지우지 않는다.
        /// </summary>
        public static string Initial(IReadOnlyList<string> rows, string weaponId, string lastSelected, string preferred = null)
        {
            foreach (var id in new[] { preferred, lastSelected, ItemIds.HealPotion })
                if (!string.IsNullOrEmpty(id) && (Contains(rows, id) || id == weaponId)) return id;
            return rows.Count > 0 ? rows[0] : weaponId;
        }

        /// <summary>선택한 줄이 사라졌을 때: 바로 위 줄 → 첫 줄 → 장착 무기 → 없음.</summary>
        public static string AfterRemoval(IReadOnlyList<string> before, IReadOnlyList<string> after, string removed, string weaponId)
        {
            int index = -1;
            for (int i = 0; i < before.Count; i++) if (before[i] == removed) { index = i; break; }
            for (int i = index - 1; i >= 0; i--) if (Contains(after, before[i])) return before[i];
            return after.Count > 0 ? after[0] : weaponId;
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
            return false;
        }
    }

    /// <summary>같은 줄을 0.3초 안에 두 번 누르면 더블클릭(순수 로직). 첫 클릭으로 다른 줄이 접히면 누른 줄이 움직이므로, 거의 같은 자리의 두 번째 클릭도 같은 줄로 본다. 더블클릭 뒤에는 기록을 지워 세 번째 클릭이 다시 더블클릭이 되지 않는다.</summary>
    public sealed class RowClickTracker
    {
        public const float DoubleClickSeconds = 0.3f, SameSpotPixels = 8f;

        string lastId;
        float lastTime;
        UnityEngine.Vector2 lastAt;

        /// <summary>클릭을 기록한다. 더블클릭이면 true.</summary>
        public bool Click(string id, float now, UnityEngine.Vector2 at = default)
        {
            bool soon = lastId != null && now - lastTime <= DoubleClickSeconds;
            bool sameSpot = at != default && (at - lastAt).sqrMagnitude <= SameSpotPixels * SameSpotPixels;
            if (soon && (lastId == id || sameSpot))
            {
                Clear();
                return true;
            }
            if (string.IsNullOrEmpty(id)) { Clear(); return false; }
            lastId = id;
            lastAt = at;
            lastTime = now;
            return false;
        }

        public void Clear() => lastId = null;
    }
}
