using System;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>아이템 사용이 회복시키는 대상(실제로는 PlayerHealth). 순수 로직 시험을 위해 분리했다.</summary>
    public interface IHealTarget
    {
        bool IsAlive { get; }
        int Current { get; }
        int Max { get; }
        /// <summary>실제 회복량. 회복하지 못하면 0.</summary>
        int TryHeal(int amount);
    }

    public enum ItemUseFailure
    {
        None = 0,
        /// <summary>같은 프레임의 두 번째 요청이나 처리 중 재진입(안내 없음).</summary>
        Duplicate,
        Unknown,
        NoCount,
        Dead,
        FullHealth,
        /// <summary>지금은 행동할 수 없는 상태(피격 경직 등).</summary>
        NotNow,
        MaterialOnly,
        PlaceOnly,
        AlreadyEquipped,
    }

    public readonly struct ItemUseResult
    {
        public readonly ItemUseFailure failure;
        public ItemUseResult(ItemUseFailure reason) { failure = reason; }
        /// <summary>사용을 시작할 수 있거나 시작했다. 회복과 차감은 회복 시점에 일어난다.</summary>
        public bool Success => failure == ItemUseFailure.None;
        public string Message => ItemUseTexts.Get(failure);
    }

    public static class ItemUseTexts
    {
        public const string FullHealth = "체력이 가득 찼음";
        public const string NoCount = "보유한 물약이 없음";
        public const string MaterialOnly = "물약 제작용 재료로만 사용 가능";
        public const string PlaceOnly = "지정 구역에서 F키로 사용 가능";
        public const string AlreadyEquipped = "이미 장착 중";
        public const string PotionOnly = "하트 물약만 등록 가능";
        public const string NotNow = "지금은 사용할 수 없음";
        public static readonly string[] All = { FullHealth, NoCount, MaterialOnly, PlaceOnly, AlreadyEquipped, PotionOnly, NotNow };

        public static string Get(ItemUseFailure failure) => failure switch
        {
            ItemUseFailure.FullHealth => FullHealth,
            ItemUseFailure.NoCount => NoCount,
            ItemUseFailure.MaterialOnly => MaterialOnly,
            ItemUseFailure.PlaceOnly => PlaceOnly,
            ItemUseFailure.AlreadyEquipped => AlreadyEquipped,
            ItemUseFailure.NotNow or ItemUseFailure.Dead => NotNow,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// 아이템 사용의 유일한 경로(DD-141). 인벤토리 F·Enter와 플레이 중 퀵슬롯이 모두 <see cref="TryUse"/>를 부른다.
    /// 회복 행동을 시작만 하고, 회복과 1개 차감은 행동의 회복 시점에 <see cref="Apply"/> 한 곳에서 함께 처리한다(DD-145). 즉시 회복하는 경로는 없다.
    /// 한 프레임에 한 번만 시작하고, 회복 이벤트 처리기 안에서 다시 불러도 거부한다.
    /// </summary>
    public sealed class ItemUseService
    {
        readonly Func<InventoryModel> model;
        readonly Func<string, ItemDefinition> definition;
        readonly Func<IHealTarget> target;
        readonly Func<Func<int>, bool> startHeal;
        readonly Func<int> frame;
        int lastFrame = -1;
        bool busy;

        public ItemUseResult LastResult { get; private set; }
        /// <summary>실제로 회복하고 차감한 횟수.</summary>
        public int SuccessCount { get; private set; }
        public int LastHealed { get; private set; }

        /// <param name="healStarter">회복 행동을 시작한다. 받은 처리는 회복 시점에 한 번만 부르고, 취소되면 버린다. 시작하지 못하면 false.</param>
        public ItemUseService(Func<InventoryModel> inventory, Func<string, ItemDefinition> definitions, Func<IHealTarget> healTarget,
            Func<Func<int>, bool> healStarter, Func<int> frameCounter = null)
        {
            model = inventory;
            definition = definitions;
            target = healTarget;
            startHeal = healStarter;
            frame = frameCounter ?? (() => Time.frameCount);
        }

        /// <summary>지금 쓸 수 있는지만 본다(아무것도 바꾸지 않음).</summary>
        /// <param name="stateAllows">부르는 쪽이 확인한 행동 가능 여부(전투 행동 중이면 false).</param>
        public ItemUseResult Check(string itemId, bool stateAllows = true)
        {
            if (busy) return new ItemUseResult(ItemUseFailure.Duplicate);
            return new ItemUseResult(Refusal(model(), definition(itemId), stateAllows));
        }

        /// <summary>사용을 시작한다. 성공은 회복 행동이 시작됐다는 뜻이다.</summary>
        public ItemUseResult TryUse(string itemId, bool stateAllows = true)
        {
            if (busy || lastFrame == frame()) return new ItemUseResult(ItemUseFailure.Duplicate);
            busy = true;
            lastFrame = frame();
            try
            {
                var m = model();
                var item = definition(itemId);
                var failure = Refusal(m, item, stateAllows);
                if (failure == ItemUseFailure.None && !startHeal(() => Apply(m, item))) failure = ItemUseFailure.NotNow;
                return LastResult = new ItemUseResult(failure);
            }
            finally { busy = false; }
        }

        ItemUseFailure Refusal(InventoryModel m, ItemDefinition item, bool stateAllows)
        {
            if (m == null || item == null) return ItemUseFailure.Unknown;
            switch (item.kind)
            {
                case ItemKind.Weapon: return ItemUseFailure.AlreadyEquipped;
                case ItemKind.KeyItem: return ItemUseFailure.PlaceOnly;
                case ItemKind.Material: return ItemUseFailure.MaterialOnly;
            }
            if (m.CountOf(item.id) <= 0) return ItemUseFailure.NoCount;
            var t = target();
            if (t == null) return ItemUseFailure.NotNow;
            if (!t.IsAlive) return ItemUseFailure.Dead;
            if (t.Current >= t.Max) return ItemUseFailure.FullHealth;
            return stateAllows ? ItemUseFailure.None : ItemUseFailure.NotNow;
        }

        /// <summary>회복과 차감을 함께 처리한다. 회복하지 못하면 차감하지 않고 0을 돌려준다.</summary>
        int Apply(InventoryModel m, ItemDefinition item)
        {
            if (busy || m != model() || m.CountOf(item.id) <= 0) return 0; // 시작한 뒤 새 게임으로 모델이 바뀌었거나 수량이 없어졌다
            var t = target();
            if (t == null) return 0;
            busy = true;
            try
            {
                int healed = t.TryHeal(item.healAmount);
                if (healed <= 0) return 0;
                SuccessCount++;
                LastHealed = healed;
                if (!m.TryConsume(item.id)) Debug.LogError("[ItemUseService] healed but could not consume " + item.id);
                return healed;
            }
            finally { busy = false; }
        }
    }
}
