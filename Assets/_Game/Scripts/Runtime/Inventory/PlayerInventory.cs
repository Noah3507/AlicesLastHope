using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 플레이어 인벤토리 창구. 데이터는 <see cref="InventoryModel"/>이 가지고, 이 컴포넌트는 아이템 정의와 식별자를 잇는다(DD-138).
    /// 기본은 이 씬만의 모델이다(거인의 방·CombatTest: 씬을 다시 불러오면 처음부터). 마력숲은 <see cref="Bind"/>로 세션 모델에 연결한다.
    /// 파괴될 때 모델 구독을 풀어, 사라진 씬의 UI가 세션 변경을 계속 받지 않게 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInventory : MonoBehaviour
    {
        InventoryModel model;
        readonly Dictionary<string, ItemDefinition> definitions = new();
        readonly List<ItemDefinition> items = new();
        readonly List<ItemDefinition> listed = new();
        bool dirty = true;

        /// <summary>보유 목록·수량·새 표시·해금·퀵슬롯·크로노 중 무엇이든 바뀌었다.</summary>
        public event Action Changed;

        public InventoryModel Model
        {
            get
            {
                if (model == null) Attach(new InventoryModel());
                return model;
            }
        }

        /// <summary>1개 이상 가진 아이템(획득 순서).</summary>
        public IReadOnlyList<ItemDefinition> Items { get { Rebuild(); return items; } }
        /// <summary>목록에 보일 아이템(획득 순서). 한 번 얻은 회복 물약은 0개여도 들어 있다.</summary>
        public IReadOnlyList<ItemDefinition> Listed { get { Rebuild(); return listed; } }
        public int Count => Items.Count;
        /// <summary>인벤토리 기능(Tab)이 열렸는지. 첫 접이식 자 획득에서 연다.</summary>
        public bool IsUnlocked => Model.IsUnlocked;
        public bool HasUnseen => Model.HasUnseen;

        /// <summary>다른 모델에 연결한다(마력숲: 세션 모델). catalog는 식별자를 정의로 되돌리는 데 쓴다.</summary>
        public void Bind(InventoryModel target, IEnumerable<ItemDefinition> catalog = null)
        {
            RegisterDefinitions(catalog);
            if (target != null && !ReferenceEquals(target, model)) Attach(target);
            OnModelChanged();
        }

        public void RegisterDefinitions(IEnumerable<ItemDefinition> catalog)
        {
            if (catalog == null) return;
            foreach (var item in catalog) Register(item);
            dirty = true;
        }

        void Register(ItemDefinition item)
        {
            string key = KeyOf(item);
            if (key != null && !(definitions.TryGetValue(key, out var known) && known != null)) definitions[key] = item;
        }

        void Attach(InventoryModel target)
        {
            if (model != null) model.Changed -= OnModelChanged;
            model = target;
            model.Changed += OnModelChanged;
            dirty = true;
        }

        void OnDestroy()
        {
            if (model != null) model.Changed -= OnModelChanged;
        }

        /// <summary>식별자 없는 정의(시험용)는 에셋 이름과 인스턴스로 구분한다. 실제 아이템은 모두 식별자가 있다.</summary>
        static string KeyOf(ItemDefinition item) =>
            item == null ? null : !string.IsNullOrEmpty(item.id) ? item.id : "#instance:" + item.GetInstanceID();

        public ItemDefinition Definition(string id) =>
            !string.IsNullOrEmpty(id) && definitions.TryGetValue(id, out var item) && item != null ? item : null;

        public void Unlock() => Model.Unlock();

        /// <summary>1개 추가한다. null과, 고유 아이템의 중복 획득은 거부(false).</summary>
        public bool Add(ItemDefinition item) => Add(item, 1);

        public bool Add(ItemDefinition item, int count)
        {
            string key = KeyOf(item);
            if (key == null || count <= 0) return false;
            if (!item.IsStackable && (count > 1 || Model.Has(key))) return false;
            Register(item);
            return Model.Add(key, count);
        }

        /// <summary>이 아이템을 모두 없앤다. 가진 것이 없으면 false.</summary>
        public bool Remove(ItemDefinition item) => item != null && Model.RemoveAll(KeyOf(item));

        public bool TryConsume(string id, int count = 1) => Model.TryConsume(id, count);

        public bool Has(ItemDefinition item) => item != null && Model.Has(KeyOf(item));
        public bool Has(string id) => Model.Has(id);
        public int CountOf(string id) => Model.CountOf(id);

        /// <summary>얻은 뒤 아직 직접 골라 보지 않은 아이템인지(NEW 표시).</summary>
        public bool IsNew(ItemDefinition item) => item != null && Model.IsNew(KeyOf(item));
        public void MarkSeen(string id) => Model.MarkSeen(id);
        public void MarkAllSeen() => Model.MarkAllSeen();

        public string QuickSlot(int slot) => Model.QuickSlot(slot);
        public int SlotOf(string id) => Model.SlotOf(id);
        public QuickSlotChange ToggleQuickSlot(string id, int slot) => Model.ToggleQuickSlot(id, slot);

        /// <summary>이 종류의 첫 보유 아이템(없으면 null). 전투는 <c>FirstOfKind(ItemKind.Weapon)</c>으로 장착 무기를 얻는다.</summary>
        public ItemDefinition FirstOfKind(ItemKind kind)
        {
            foreach (var i in Items)
                if (i.kind == kind) return i;
            return null;
        }

        void Rebuild()
        {
            var m = Model;
            if (!dirty) return;
            dirty = false;
            items.Clear();
            listed.Clear();
            foreach (var id in m.ListedIds)
            {
                var item = Definition(id);
                if (item == null) continue;
                listed.Add(item);
                if (m.CountOf(id) > 0) items.Add(item);
            }
        }

        void OnModelChanged()
        {
            dirty = true;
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
