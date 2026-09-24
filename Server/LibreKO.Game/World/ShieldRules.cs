using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.Protocol;

namespace LibreKO.Game.World;

public static class ShieldRules
{
    public static bool IsDormant(IReadOnlyList<ItemSlot> inventory, IGameDataService gameData)
    {
        var right = inventory[InventoryConstants.RightHand];
        var left = inventory[InventoryConstants.LeftHand];
        if (right.IsEmpty || left.IsEmpty)
            return false;

        return gameData.GetItem(right.ItemId)?.Slot == ItemInventoryRuleService.ItemSlot2HRightHand
            && gameData.GetItem(left.ItemId)?.IsShield() == true;
    }

    public static ItemSlot[] ForStats(ItemSlot[] inventory, IGameDataService gameData)
    {
        if (!IsDormant(inventory, gameData))
            return inventory;

        var view = (ItemSlot[])inventory.Clone();
        view[InventoryConstants.LeftHand] = new ItemSlot();
        return view;
    }

    public static ItemSlot Visible(UserSession session, int slot, IGameDataService gameData) =>
        slot == InventoryConstants.LeftHand && IsDormant(session.Inventory, gameData)
            ? new ItemSlot()
            : session.GetEquippedItem(slot);
}
