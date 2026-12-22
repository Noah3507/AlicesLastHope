using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>코드가 직접 다루는 아이템 식별자. 자·티스푼 식별자는 7-2부터 쓰던 값 그대로다.</summary>
    public static class ItemIds
    {
        public const string FoldingRuler = "item.folding_ruler";
        public const string Teaspoon = "item.teaspoon";
        /// <summary>장미 물약(기획서의 하트 물약과 같은 아이템, DD-141).</summary>
        public const string HealPotion = "item.heal_potion";
        public const string Mushroom = "item.mushroom";

        /// <summary>퀵슬롯에 등록할 수 있는지(장미 물약만).</summary>
        public static bool CanQuickSlot(string id) => id == HealPotion;
        /// <summary>한 번 얻은 뒤에는 수량이 0이어도 목록에 남는지(장미 물약만).</summary>
        public static bool KeepsAtZero(string id) => id == HealPotion;
    }

    public enum QuickSlotChange
    {
        Refused = 0,
        Registered = 1,
        Moved = 2,
        Unregistered = 3,
    }

    /// <summary>
    /// 인벤토리 데이터(Step 15, DD-138). 아이템 정의·UI·씬을 모르는 순수 데이터라 씬 전용(거인의 방·CombatTest)과 세션(마력숲) 양쪽에 같은 형태로 쓴다.
    /// 수량, 획득 순서, 새 물건 표시, 해금, 퀵슬롯 4칸, 마지막 선택, 물약 최초 획득·자동 등록 기록, 크로노와 드롭 기록을 함께 가진다.
    /// 상태를 먼저 바꾼 뒤 <see cref="Changed"/>를 한 번 보낸다. 처리기 예외는 상태와 다른 처리기에 영향을 주지 않는다.
    /// </summary>
    public sealed class InventoryModel
    {
        public const int QuickSlotCount = 4;

        sealed class Entry
        {
            public string id;
            public int count;
            public bool isNew;
        }

        readonly List<Entry> entries = new();
        readonly string[] quickSlots = new string[QuickSlotCount];

        public event Action Changed;

        public bool IsUnlocked { get; private set; }
        /// <summary>사용자가 마지막으로 고른 아이템(자동 선택은 기록하지 않는다).</summary>
        public string LastSelectedId { get; private set; }
        public bool PotionEverAcquired { get; private set; }
        /// <summary>최초 물약의 1번 칸 자동 등록을 이미 했는지. 사용자가 해제해도 새 게임까지 유지된다.</summary>
        public bool PotionAutoRegistered { get; private set; }
        public int Chrono { get; private set; }
        public ChronoLedger Drops { get; } = new();

        // ------------------------------------------------------------------ 아이템

        /// <summary>목록에 있는 식별자(획득 순서). 수량 0인 장미 물약도 포함한다.</summary>
        public IEnumerable<string> ListedIds
        {
            get { foreach (var e in entries) yield return e.id; }
        }

        public bool IsListed(string id) => Find(id) != null;
        public int CountOf(string id) => Find(id)?.count ?? 0;
        public bool Has(string id) => CountOf(id) > 0;
        public bool IsNew(string id) => Find(id)?.isNew ?? false;
        public bool HasUnseen
        {
            get { foreach (var e in entries) if (e.isNew) return true; return false; }
        }

        Entry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var e in entries) if (e.id == id) return e;
            return null;
        }

        /// <summary>count개를 더한다. 빈 식별자·0 이하·합이 넘치는 수량은 거부(false).</summary>
        public bool Add(string id, int count = 1, bool markNew = true)
        {
            if (string.IsNullOrEmpty(id) || count <= 0) return false;
            var e = Find(id);
            if (e != null && e.count > int.MaxValue - count) return false;
            if (e == null) entries.Add(e = new Entry { id = id, isNew = markNew });
            e.count += count;
            if (id == ItemIds.HealPotion)
            {
                PotionEverAcquired = true;
                if (!PotionAutoRegistered)
                {
                    PotionAutoRegistered = true;
                    if (SlotOf(id) < 0 && string.IsNullOrEmpty(quickSlots[0])) quickSlots[0] = id;
                }
            }
            Raise();
            return true;
        }

        /// <summary>정확히 count개를 뺀다. 모자라거나 0 이하면 아무것도 바꾸지 않고 false.</summary>
        public bool TryConsume(string id, int count = 1)
        {
            var e = Find(id);
            if (e == null || count <= 0 || e.count < count) return false;
            e.count -= count;
            if (e.count == 0) DropEmpty(e);
            Raise();
            return true;
        }

        /// <summary>이 아이템의 보유 수량을 모두 없앤다. 가진 것이 없으면 false.</summary>
        public bool RemoveAll(string id)
        {
            var e = Find(id);
            return e != null && e.count > 0 && TryConsume(id, e.count);
        }

        void DropEmpty(Entry e)
        {
            if (ItemIds.KeepsAtZero(e.id)) return;
            entries.Remove(e);
            int slot = SlotOf(e.id);
            if (slot >= 0) quickSlots[slot] = null;
            if (LastSelectedId == e.id) LastSelectedId = null;
        }

        public void MarkSeen(string id)
        {
            var e = Find(id);
            if (e == null || !e.isNew) return;
            e.isNew = false;
            Raise();
        }

        public void MarkAllSeen()
        {
            if (!HasUnseen) return;
            foreach (var e in entries) e.isNew = false;
            Raise();
        }

        public void Unlock()
        {
            if (IsUnlocked) return;
            IsUnlocked = true;
            Raise();
        }

        /// <summary>마지막 선택을 기록한다(표시 전용이라 Changed를 보내지 않는다).</summary>
        public void RememberSelection(string id) => LastSelectedId = IsListed(id) ? id : null;

        // ------------------------------------------------------------------ 퀵슬롯

        /// <summary>slot(0~3)에 등록된 식별자. 비었거나 범위 밖이면 null.</summary>
        public string QuickSlot(int slot) => slot >= 0 && slot < QuickSlotCount && !string.IsNullOrEmpty(quickSlots[slot]) ? quickSlots[slot] : null;

        /// <summary>등록된 칸(0~3). 없으면 -1.</summary>
        public int SlotOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < QuickSlotCount; i++) if (quickSlots[i] == id) return i;
            return -1;
        }

        /// <summary>숫자 키 규칙: 빈 칸이면 등록, 같은 칸이면 해제, 다른 칸이면 이동. 한 아이템은 한 칸에만 있다.</summary>
        public QuickSlotChange ToggleQuickSlot(string id, int slot)
        {
            if (slot < 0 || slot >= QuickSlotCount || !IsListed(id) || !ItemIds.CanQuickSlot(id)) return QuickSlotChange.Refused;
            int current = SlotOf(id);
            QuickSlotChange result;
            if (current == slot)
            {
                quickSlots[slot] = null;
                result = QuickSlotChange.Unregistered;
            }
            else
            {
                if (current >= 0) quickSlots[current] = null;
                quickSlots[slot] = id;
                result = current >= 0 ? QuickSlotChange.Moved : QuickSlotChange.Registered;
            }
            Raise();
            return result;
        }

        // ------------------------------------------------------------------ 크로노

        public bool AddChrono(int amount)
        {
            if (amount <= 0 || Chrono > int.MaxValue - amount) return false;
            Chrono += amount;
            Raise();
            return true;
        }

        /// <summary>기록된 드롭을 한 번만 줍는다. 드롭 기록과 보유량을 함께 바꾼다. 없거나 이미 주웠으면 0.</summary>
        public int CollectDrop(string dropId)
        {
            int amount = Drops.Collect(dropId);
            if (amount > 0) AddChrono(amount);
            return amount;
        }

        // ------------------------------------------------------------------ 복사·초기화

        /// <summary>다른 모델의 내용을 통째로 복사한다(티컵 탈출 확정). 이후 두 모델은 서로 영향을 주지 않는다.</summary>
        public void CopyFrom(InventoryModel other)
        {
            if (other == null || ReferenceEquals(other, this)) return;
            entries.Clear();
            foreach (var e in other.entries) entries.Add(new Entry { id = e.id, count = e.count, isNew = e.isNew });
            Array.Copy(other.quickSlots, quickSlots, QuickSlotCount);
            IsUnlocked = other.IsUnlocked;
            LastSelectedId = other.LastSelectedId;
            PotionEverAcquired = other.PotionEverAcquired;
            PotionAutoRegistered = other.PotionAutoRegistered;
            Chrono = other.Chrono;
            Drops.CopyFrom(other.Drops);
            Raise();
        }

        /// <summary>
        /// 식별자 목록으로 고유 아이템을 바꾼다(기존 <c>GameSessionState.SaveInventory(ids, unlocked)</c> 계약). 장미 물약 수량은 예전처럼 이 저장의 영향을 받지 않는다.
        /// </summary>
        public void ReplaceUniqueItems(IEnumerable<string> ids, bool unlocked)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i].id == ItemIds.HealPotion) continue;
                int slot = SlotOf(entries[i].id);
                if (slot >= 0) quickSlots[slot] = null;
                entries.RemoveAt(i);
            }
            if (ids != null)
                foreach (var id in ids)
                    if (!string.IsNullOrEmpty(id) && Find(id) == null) entries.Add(new Entry { id = id, count = 1 });
            if (!IsListed(LastSelectedId)) LastSelectedId = null;
            IsUnlocked = unlocked;
            Raise();
        }

        void Raise()
        {
            var handlers = Changed;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }

    /// <summary>
    /// 적 드롭의 일회성 기록(DD-143). 식별자는 "조우#적 순번"(예: mf.enc2#0)이라 씬을 다시 불러와도 같은 적을 가리킨다.
    /// 주운 드롭은 새 게임까지 다시 생기지 않는다. 떨어졌지만 줍지 않은 드롭은 위치와 함께 남는다.
    /// </summary>
    public sealed class ChronoLedger
    {
        public readonly struct Drop
        {
            public readonly string id;
            public readonly int amount;
            public readonly Vector3 position;
            public Drop(string dropId, int value, Vector3 at) { id = dropId; amount = value; position = at; }
        }

        readonly HashSet<string> collected = new();
        readonly List<Drop> pending = new();

        public IReadOnlyList<Drop> Pending => pending;
        public int CollectedCount => collected.Count;
        public bool IsCollected(string id) => !string.IsNullOrEmpty(id) && collected.Contains(id);

        public static string IdOf(string encounterId, int enemyIndex) => encounterId + "#" + enemyIndex;

        bool IsPending(string id)
        {
            foreach (var d in pending) if (d.id == id) return true;
            return false;
        }

        /// <summary>처치 드롭을 기록한다. 이미 주웠거나 아직 바닥에 있으면 false(새로 만들지 않는다).</summary>
        public bool TryRecord(string id, int amount, Vector3 position)
        {
            if (string.IsNullOrEmpty(id) || amount <= 0 || collected.Contains(id) || IsPending(id)) return false;
            pending.Add(new Drop(id, amount, position));
            return true;
        }

        internal int Collect(string id)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].id != id) continue;
                int amount = pending[i].amount;
                pending.RemoveAt(i);
                return collected.Add(id) ? amount : 0;
            }
            return 0;
        }

        /// <summary>조우의 줍지 않은 드롭 기록을 버린다(미완료 조우 재시작: 적이 다시 나오므로 다시 떨어질 수 있게).</summary>
        public int DiscardPending(string encounterId) => pending.RemoveAll(d => BelongsTo(d.id, encounterId));

        public static bool BelongsTo(string dropId, string encounterId) =>
            !string.IsNullOrEmpty(dropId) && !string.IsNullOrEmpty(encounterId) && dropId.StartsWith(encounterId + "#", StringComparison.Ordinal);

        internal void CopyFrom(ChronoLedger other)
        {
            collected.Clear();
            collected.UnionWith(other.collected);
            pending.Clear();
            pending.AddRange(other.pending);
        }
    }
}
