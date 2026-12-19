using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 플레이어 보유 아이템(7-2 임시 최소 인벤토리). UI(<see cref="InventoryView"/>)·진행 상태와 분리된 보유 로직만 둔다.
    /// 중복 추가를 거부하고, 바뀔 때마다 <see cref="Changed"/>를 알린다. 슬롯·정렬·분류·사용·소비는 없다(정식 기획 대기).
    /// 스테이지 씬마다 새로 만들어진다(씬 간 유지 없음. 다음 스테이지가 생기면 저장 방식과 함께 정한다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInventory : MonoBehaviour
    {
        readonly List<ItemDefinition> items = new();
        readonly HashSet<ItemDefinition> unseen = new();

        /// <summary>보유 목록이나 새 표시(NEW)가 바뀌었다.</summary>
        public event Action Changed;

        public IReadOnlyList<ItemDefinition> Items => items;
        public int Count => items.Count;
        /// <summary>인벤토리 기능(I 키)이 열렸는지. 기획상 첫 접이식 자 획득에서 연다.</summary>
        public bool IsUnlocked { get; private set; }
        public bool HasUnseen => unseen.Count > 0;

        public void Unlock()
        {
            if (IsUnlocked) return;
            IsUnlocked = true;
            RaiseChanged();
        }

        /// <summary>추가한다. null·같은 정의·같은 id는 거부(false).</summary>
        public bool Add(ItemDefinition item)
        {
            if (item == null || Has(item) || (!string.IsNullOrEmpty(item.id) && Has(item.id))) return false;
            items.Add(item);
            unseen.Add(item);
            RaiseChanged();
            return true;
        }

        public bool Remove(ItemDefinition item)
        {
            if (item == null || !items.Remove(item)) return false;
            unseen.Remove(item);
            RaiseChanged();
            return true;
        }

        public bool Has(ItemDefinition item) => item != null && items.Contains(item);

        public bool Has(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            foreach (var i in items)
                if (i != null && i.id == id) return true;
            return false;
        }

        /// <summary>획득 뒤 아직 인벤토리를 열어 보지 않은 아이템인지(NEW 표시).</summary>
        public bool IsNew(ItemDefinition item) => item != null && unseen.Contains(item);

        /// <summary>인벤토리를 연 뒤 부른다: 다음 열기부터 NEW가 사라진다.</summary>
        public void MarkAllSeen()
        {
            if (unseen.Count == 0) return;
            unseen.Clear();
            RaiseChanged();
        }

        /// <summary>
        /// 이 종류의 첫 보유 아이템(없으면 null). 무기 연결 지점: 전투 시스템은 <c>FirstOfKind(ItemKind.Weapon)</c>으로 장착 무기를 얻는다
        /// (티스푼, 기획 "등에 메고 공격 시 손에 소환" — 전투 단계 전까지 미구현).
        /// </summary>
        public ItemDefinition FirstOfKind(ItemKind kind)
        {
            foreach (var i in items)
                if (i != null && i.kind == kind) return i;
            return null;
        }

        void RaiseChanged()
        {
            var handlers = Changed;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }
    }
}
