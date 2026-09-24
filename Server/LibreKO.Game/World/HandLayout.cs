﻿using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.Protocol;

namespace LibreKO.Game.World;

public readonly record struct HandSlots(int Right, int Left)
{
    public const int None = -1;

    public static readonly HandSlots Retail = new(InventoryConstants.RightHand, InventoryConstants.LeftHand);
}

public static class HandLayout
{
    public static HandSlots Resolve(IReadOnlyList<ItemSlot> inventory, bool shieldRaised, IGameDataService gameData)
    {
        if (shieldRaised && !inventory[InventoryConstants.ShieldSlot].IsEmpty)
        {
            var offHand = inventory[InventoryConstants.LeftHand].IsEmpty ? HandSlots.None : InventoryConstants.LeftHand;
            return new HandSlots(offHand, InventoryConstants.ShieldSlot);
        }

        var main = inventory[InventoryConstants.RightHand];
        if (main.IsEmpty)
            return HandSlots.Retail;

        return gameData.GetItem(main.ItemId)?.Slot switch
        {
            ItemInventoryRuleService.ItemSlot2HLeftHand => new HandSlots(HandSlots.None, InventoryConstants.RightHand),
            ItemInventoryRuleService.ItemSlot2HRightHand => new HandSlots(InventoryConstants.RightHand, HandSlots.None),
            _ => HandSlots.Retail,
        };
    }

    public static ItemSlot[] ForStats(ItemSlot[] inventory, HandSlots hands)
    {
        var view = (ItemSlot[])inventory.Clone();
        view[InventoryConstants.RightHand] = ItemAt(inventory, hands.Right);
        view[InventoryConstants.LeftHand] = ItemAt(inventory, hands.Left);
        view[InventoryConstants.ShieldSlot] = new ItemSlot();
        return view;
    }

    public static ItemSlot ItemAt(IReadOnlyList<ItemSlot> inventory, int slot) =>
        slot == HandSlots.None ? new ItemSlot() : inventory[slot];

    public static IReadOnlyList<int> ActiveItems(IReadOnlyList<ItemSlot> inventory, HandSlots hands) =>
        [ItemAt(inventory, hands.Right).ItemId, ItemAt(inventory, hands.Left).ItemId];
}
