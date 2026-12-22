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
        HealRefused,
    }

    public readonly struct ItemUseResult
    {
        public readonly ItemUseFailure failure;
        public readonly int healed;
        public ItemUseResult(ItemUseFailure reason, int amount = 0) { failure = reason; healed = amount; }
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
        public const string PotionOnly = "회복 물약만 등록 가능";
        public const string NotNow = "지금은 사용할 수 없음";
        public static readonly string[] All = { FullHealth, NoCount, MaterialOnly, PlaceOnly, AlreadyEquipped, PotionOnly, NotNow };

        public static string Get(ItemUseFailure failure) => failure switch
        {
            ItemUseFailure.FullHealth => FullHealth,
            ItemUseFailure.NoCount => NoCount,
            ItemUseFailure.MaterialOnly => MaterialOnly,
            ItemUseFailure.PlaceOnly => PlaceOnly,
            ItemUseFailure.AlreadyEquipped => AlreadyEquipped,
            ItemUseFailure.NotNow or ItemUseFailure.Dead or ItemUseFailure.HealRefused => NotNow,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// 아이템 사용의 유일한 경로(DD-141). 인벤토리 F·더블클릭과 플레이 중 퀵슬롯이 모두 <see cref="TryUse"/>를 부른다.
    /// 실제로 회복했을 때만 1개를 뺀다. 한 프레임에 한 번만 처리하고, 회복 이벤트 처리기 안에서 다시 불러도 거부한다.
    /// </summary>
    public sealed class ItemUseService
    {
        readonly Func<InventoryModel> model;
        readonly Func<string, ItemDefinition> definition;
        readonly Func<IHealTarget> target;
        readonly Func<int> frame;
        int lastFrame = -1;
        bool busy;

        public ItemUseResult LastResult { get; private set; }
        public int SuccessCount { get; private set; }

        public ItemUseService(Func<InventoryModel> inventory, Func<string, ItemDefinition> definitions, Func<IHealTarget> healTarget, Func<int> frameCounter = null)
        {
            model = inventory;
            definition = definitions;
            target = healTarget;
            frame = frameCounter ?? (() => Time.frameCount);
        }

        /// <param name="stateAllows">부르는 쪽이 확인한 행동 가능 여부(전투 행동 중이면 false).</param>
        public ItemUseResult TryUse(string itemId, bool stateAllows = true)
        {
            if (busy || lastFrame == frame()) return new ItemUseResult(ItemUseFailure.Duplicate);
            busy = true;
            lastFrame = frame();
            try
            {
                LastResult = Use(itemId, stateAllows);
                if (LastResult.Success) SuccessCount++;
                return LastResult;
            }
            finally { busy = false; }
        }

        ItemUseResult Use(string id, bool stateAllows)
        {
            var m = model();
            var item = definition(id);
            if (m == null || item == null) return new ItemUseResult(ItemUseFailure.Unknown);
            switch (item.kind)
            {
                case ItemKind.Weapon: return new ItemUseResult(ItemUseFailure.AlreadyEquipped);
                case ItemKind.KeyItem: return new ItemUseResult(ItemUseFailure.PlaceOnly);
                case ItemKind.Material: return new ItemUseResult(ItemUseFailure.MaterialOnly);
            }
            if (m.CountOf(id) <= 0) return new ItemUseResult(ItemUseFailure.NoCount);
            var t = target();
            if (t == null) return new ItemUseResult(ItemUseFailure.NotNow);
            if (!t.IsAlive) return new ItemUseResult(ItemUseFailure.Dead);
            if (t.Current >= t.Max) return new ItemUseResult(ItemUseFailure.FullHealth);
            if (!stateAllows) return new ItemUseResult(ItemUseFailure.NotNow);
            int healed = t.TryHeal(item.healAmount);
            if (healed <= 0) return new ItemUseResult(ItemUseFailure.HealRefused);
            if (!m.TryConsume(id)) Debug.LogError("[ItemUseService] healed but could not consume " + id);
            return new ItemUseResult(ItemUseFailure.None, healed);
        }
    }
}
