using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public interface IItemMoveService
{
    Task HandleAsync(IClient client, Packet packet);
}

public class ItemMoveService(
    SessionManager sessionManager,
    IGameDataService gameDataService,
    IWorldPacketCoordinator worldPacketCoordinator,
    IItemInventoryRuleService itemInventoryRuleService,
    IItemEquipmentEffectService itemEquipmentEffectService,
    IUserNotificationService userNotificationService,
    IOptions<GameServerSettings> settings,
    IPlayStyleService playStyles,
    TimeProvider clock,
    ILogger<ItemMoveService> logger) : IItemMoveService
{
    private enum ItemMoveRequest : byte
    {
        Move = 1,
        Arrange = 2,
        ClientRefused = 3,
        ToggleShield = 4,
    }

    private static readonly int[] HandLookSlots = [InventoryConstants.RightHand, InventoryConstants.LeftHand];

    private readonly record struct ShieldToggle(
        ShieldStanceResult Result,
        int[] RemovedItemIds,
        int[] EquippedItemIds);

    private readonly record struct MoveOutcome(
        bool Moved,
        int SourceItemIdBeforeMove,
        int DestinationItemIdBeforeMove,
        int SourceItemId,
        short SourceDurability,
        int DestinationItemId,
        short DestinationDurability,
        int[] HandItemsRemoved,
        int[] HandItemsEquipped);

    public async Task HandleAsync(IClient client, Packet packet)
    {
        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        var requestType = (ItemMoveRequest)packet.ReadByte();
        if (requestType == ItemMoveRequest.ClientRefused)
        {
            logger.LogDebug("Rejected item move for {Name}: invalid request type {RequestType}", session.Name, requestType);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        if (requestType == ItemMoveRequest.Arrange)
        {
            var arranged = session.WithLock(s =>
            {
                if (ItemTransfer.IsInventoryLocked(s))
                    return null;

                ArrangeBag(s);
                return ItemMovePacketMapper.BuildArrangedResponse(s);
            });

            if (arranged == null)
            {
                logger.LogDebug("Refused to arrange the bag for {Name}: busy", session.Name);
                await session.Client.SendPacket(ItemMovePacketMapper.BuildArrangeRefusedResponse());
                return;
            }

            logger.LogDebug("Arranged the bag for {Name}", session.Name);
            await session.Client.SendPacket(arranged);
            return;
        }

        if (requestType == ItemMoveRequest.ToggleShield)
        {
            await HandleShieldToggleAsync(session);
            return;
        }

        if (requestType != ItemMoveRequest.Move)
        {
            logger.LogDebug("Rejected item move for {Name}: unknown request type {RequestType}", session.Name, requestType);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        var directionByte = packet.ReadByte();
        if (!Enum.IsDefined(typeof(ItemMoveDirection), directionByte))
        {
            logger.LogDebug("Rejected item move for {Name}: invalid direction {Direction}", session.Name, directionByte);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        var direction = (ItemMoveDirection)directionByte;
        var itemId = packet.ReadInt();
        var sourcePosition = packet.ReadByte();
        var destinationPosition = packet.ReadByte();
        var resolvedSourcePosition = sourcePosition;
        var resolvedDestinationPosition = destinationPosition;

        if (!TryResolveEquipmentPositions(
                itemInventoryRuleService,
                direction,
                ref resolvedSourcePosition,
                ref resolvedDestinationPosition))
        {
            logger.LogDebug(
                "Rejected item move for {Name}: could not resolve positions dir={Direction} src={Source} dst={Destination}",
                session.Name,
                direction,
                sourcePosition,
                destinationPosition);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        var itemData = gameDataService.GetItem(itemId);
        if (itemData == null)
        {
            logger.LogDebug("Rejected item move for {Name}: item {ItemId} not found", session.Name, itemId);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        var outcome = session.WithLock(s =>
        {
            if (ItemTransfer.IsInventoryLocked(s)
                || !itemInventoryRuleService.TryResolveMoveIndices(
                    s,
                    itemData,
                    direction,
                    resolvedSourcePosition,
                    resolvedDestinationPosition,
                    out var sourceIndex,
                    out var destinationIndex))
                return default;

            var sourceItem = s.Inventory[sourceIndex];
            var destinationItem = s.Inventory[destinationIndex];
            if (sourceItem.IsEmpty || sourceItem.ItemId != itemId)
                return default;

            var sourceItemIdBeforeMove = sourceItem.ItemId;
            var destinationItemIdBeforeMove = destinationItem.ItemId;
            var handsBefore = ActiveHandItems(s);
            if (destinationItem.IsEmpty)
                ItemTransfer.Move(sourceItem, destinationItem);
            else
                ItemTransfer.Swap(sourceItem, destinationItem);

            if (s.Inventory[InventoryConstants.ShieldSlot].IsEmpty)
                s.ShieldRaised = false;
            var handsAfter = ActiveHandItems(s);
            if (!handsBefore.SequenceEqual(handsAfter))
                s.RecalculateStatsWithBuffs(gameDataService);

            return new MoveOutcome(
                true,
                sourceItemIdBeforeMove,
                destinationItemIdBeforeMove,
                sourceItem.ItemId,
                sourceItem.Durability,
                destinationItem.ItemId,
                destinationItem.Durability,
                [.. handsBefore.Except(handsAfter)],
                [.. handsAfter.Except(handsBefore)]);
        });

        if (!outcome.Moved)
        {
            logger.LogDebug(
                "Rejected item move for {Name}: dir={Direction} item={ItemId} src={Source}->{ResolvedSource} dst={Destination}->{ResolvedDestination} trading={Trading} merchanting={Merchanting} gathering={Gathering}",
                session.Name,
                direction,
                itemId,
                sourcePosition,
                resolvedSourcePosition,
                destinationPosition,
                resolvedDestinationPosition,
                session.Trade.IsTrading,
                session.Trade.IsMerchanting,
                session.IsGathering);
            await SendItemMoveResponseAsync(session, 0);
            return;
        }

        var shieldSlotMove = direction is ItemMoveDirection.InventoryToShieldSlot or ItemMoveDirection.ShieldSlotToInventory;
        if (shieldSlotMove)
            await itemEquipmentEffectService.ApplyHandChangeEffectsAsync(
                session, outcome.HandItemsRemoved, outcome.HandItemsEquipped);
        else
            await itemEquipmentEffectService.ApplyMoveEffectsAsync(
                session,
                direction,
                outcome.SourceItemIdBeforeMove,
                outcome.DestinationItemIdBeforeMove);

        await SendItemMoveResponseAsync(session, 1);
        await userNotificationService.SendWeightChangeAsync(session);

        if (shieldSlotMove)
        {
            await session.Client.SendPacket(ItemMovePacketMapper.BuildShieldStanceResponse(session, ShieldStanceResult.State));
            await playStyles.RefreshActiveStyleAsync(session);
            await BroadcastHandsAsync(session);
            return;
        }

        if (!itemInventoryRuleService.IsEquipmentChange(direction))
            return;

        await playStyles.RefreshActiveStyleAsync(session);

        switch (direction)
        {
            case ItemMoveDirection.InventoryToSlot:
                await BroadcastEquipmentLookAsync(session, resolvedDestinationPosition);
                break;

            case ItemMoveDirection.SlotToInventory:
                await BroadcastEquipmentLookAsync(session, resolvedSourcePosition);
                break;

            case ItemMoveDirection.SlotToSlot:
                await BroadcastEquipmentLookAsync(session, resolvedSourcePosition);
                await BroadcastEquipmentLookAsync(session, resolvedDestinationPosition);
                break;

            case ItemMoveDirection.InventoryToCospre:
                if (itemInventoryRuleService.TryGetCospreVisualSlot(destinationPosition, out var equippedLookSlot))
                {
                    await worldPacketCoordinator.BroadcastUserLookChangeAsync(
                        session,
                        equippedLookSlot,
                        outcome.DestinationItemId,
                        outcome.DestinationDurability);
                }

                break;

            case ItemMoveDirection.CospreToInventory:
                if (itemInventoryRuleService.TryGetCospreVisualSlot(sourcePosition, out var removedLookSlot))
                {
                    await worldPacketCoordinator.BroadcastUserLookChangeAsync(
                        session,
                        removedLookSlot,
                        outcome.SourceItemId,
                        outcome.SourceDurability);
                }

                break;
        }
    }

    private async Task BroadcastEquipmentLookAsync(UserSession session, byte slot)
    {
        if (HandLookSlots.Contains(slot))
        {
            await BroadcastHandsAsync(session);
            return;
        }

        var look = session.Inventory[slot];
        await worldPacketCoordinator.BroadcastUserLookChangeAsync(session, slot, look.ItemId, look.Durability);
    }

    private async Task BroadcastHandsAsync(UserSession session)
    {
        foreach (var hand in HandLookSlots)
        {
            var look = session.GetEquippedItem(hand);
            await worldPacketCoordinator.BroadcastUserLookChangeAsync(session, (byte)hand, look.ItemId, look.Durability);
        }
    }

    private async Task HandleShieldToggleAsync(UserSession session)
    {
        if (!settings.Value.WeaponRules.Enabled)
        {
            await session.Client.SendPacket(ItemMovePacketMapper.BuildShieldStanceResponse(session, ShieldStanceResult.Disabled));
            return;
        }

        var now = clock.GetUtcNow();
        var toggle = session.WithLock(s => TryToggleShield(s, now));
        if (toggle.Result != ShieldStanceResult.Changed)
        {
            logger.LogDebug("Refused a shield toggle for {Name}: {Result}", session.Name, toggle.Result);
            await session.Client.SendPacket(ItemMovePacketMapper.BuildShieldStanceResponse(session, toggle.Result));
            return;
        }

        await itemEquipmentEffectService.ApplyHandChangeEffectsAsync(session, toggle.RemovedItemIds, toggle.EquippedItemIds);
        await session.Client.SendPacket(ItemMovePacketMapper.BuildShieldStanceResponse(session, ShieldStanceResult.Changed));
        await playStyles.RefreshActiveStyleAsync(session);
        await BroadcastHandsAsync(session);
    }

    private ShieldToggle TryToggleShield(UserSession session, DateTimeOffset now)
    {
        if (ItemTransfer.IsInventoryLocked(session) || session.Hp <= 0 || session.CastingSkillId != 0)
            return new ShieldToggle(ShieldStanceResult.Busy, [], []);

        var cooldown = TimeSpan.FromSeconds(settings.Value.WeaponRules.SwapCooldownSeconds);
        if (now < session.ShieldToggledAt + cooldown)
            return new ShieldToggle(ShieldStanceResult.CoolingDown, [], []);

        if (!session.ShieldRaised && session.Inventory[InventoryConstants.ShieldSlot].IsEmpty)
            return new ShieldToggle(ShieldStanceResult.Refused, [], []);

        var before = ActiveHandItems(session);
        session.ShieldRaised = !session.ShieldRaised;
        session.ShieldToggledAt = now;
        session.RecalculateStatsWithBuffs(gameDataService);
        var after = ActiveHandItems(session);
        return new ShieldToggle(ShieldStanceResult.Changed, [.. before.Except(after)], [.. after.Except(before)]);
    }

    private IReadOnlyList<int> ActiveHandItems(UserSession session) =>
        HandLayout.ActiveItems(
            session.Inventory, HandLayout.Resolve(session.Inventory, session.ShieldRaised, gameDataService));

    private static void ArrangeBag(UserSession session)
    {
        var arranged = ItemTransfer.BagSnapshot(session.Inventory)
            .OrderByDescending(item => item.ItemId)
            .ToArray();

        for (var offset = 0; offset < arranged.Length; offset++)
            arranged[offset].WriteTo(session.Inventory[InventoryConstants.InventoryStart + offset]);
    }

    private static async Task SendItemMoveResponseAsync(UserSession session, byte subcommand)
    {
        await session.Client.SendPacket(ItemMovePacketMapper.BuildResponse(session, subcommand));
    }

    private static bool TryResolveEquipmentPositions(
        IItemInventoryRuleService itemInventoryRuleService,
        ItemMoveDirection direction,
        ref byte sourcePosition,
        ref byte destinationPosition)
    {
        return direction switch
        {
            ItemMoveDirection.InventoryToSlot => itemInventoryRuleService.TryResolveEquipmentPosition(destinationPosition, out destinationPosition),
            ItemMoveDirection.SlotToInventory => itemInventoryRuleService.TryResolveEquipmentPosition(sourcePosition, out sourcePosition),
            ItemMoveDirection.SlotToSlot => itemInventoryRuleService.TryResolveEquipmentPosition(sourcePosition, out sourcePosition)
                                && itemInventoryRuleService.TryResolveEquipmentPosition(destinationPosition, out destinationPosition),
            _ => true,
        };
    }
}
