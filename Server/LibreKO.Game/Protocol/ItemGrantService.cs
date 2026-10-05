using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Game.World;

namespace LibreKO.Game.Protocol;

public interface IItemGrantService
{
    Task<int> GrantAsync(UserSession session, ItemData item, int count);
}

public class ItemGrantService(
    IGameDataService gameDataService,
    IUserNotificationService userNotificationService) : IItemGrantService
{
    private readonly record struct Placement(int SlotIndex, ItemStack Stack, bool IsNew);

    public async Task<int> GrantAsync(UserSession session, ItemData item, int count)
    {
        if (count <= 0)
            return 0;

        var stackable = ItemTransfer.IsStackable(item);
        var placements = session.WithLock(s => Place(s, item, count, stackable));
        if (placements.Count == 0)
            return 0;

        foreach (var placement in placements)
        {
            await userNotificationService.SendStackChangeAsync(
                session, (byte)placement.SlotIndex, placement.Stack.ItemId, placement.Stack.Count,
                placement.Stack.Durability, placement.IsNew);
        }

        await userNotificationService.SendWeightChangeAsync(session);
        return stackable ? Math.Min(count, InventoryConstants.MaxStackCount) : placements.Count;
    }

    private List<Placement> Place(UserSession session, ItemData item, int count, bool stackable)
    {
        var placements = new List<Placement>();
        if (ItemTransfer.IsInventoryLocked(session))
            return placements;

        var perSlot = stackable ? (ushort)Math.Min(count, InventoryConstants.MaxStackCount) : ItemTransfer.SingleItem;
        var slots = stackable ? 1 : count;
        var incoming = ItemStack.Fresh(item.Num, item.Duration, perSlot);
        for (var placed = 0; placed < slots; placed++)
        {
            var slotIndex = ItemTransfer.FindBagSlot(session.Inventory, incoming, stackable);
            if (slotIndex == ItemTransfer.NoSlot)
                break;

            var slot = session.Inventory[slotIndex];
            var isNew = slot.IsEmpty;
            ItemTransfer.Put(slot, incoming);
            placements.Add(new Placement(slotIndex, ItemStack.Of(slot), isNew));
        }

        if (placements.Count > 0)
            session.RecalculateStatsWithBuffs(gameDataService);
        return placements;
    }
}
