using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.World;

public readonly record struct CharacterMigration(bool CharacterChanged, bool WarehouseChanged, bool AccountChanged);

public interface ICharacterContentMigration
{
    CharacterMigration Apply(Character character, Warehouse warehouse, Account account);
}

public sealed class CharacterContentMigration(
    IOptions<GameServerSettings> settings,
    IItemRemap itemRemap,
    IContentCatalogSource catalogSource,
    IPlayStyleService playStyles,
    IGameDataService gameData) : ICharacterContentMigration
{
    private const int ClassesPerNation = 100;
    private const int EmptySkillSlot = 0;

    public CharacterMigration Apply(Character character, Warehouse warehouse, Account account)
    {
        var characterChanged = ConvertDisabledClass(character);
        if (catalogSource.Current is not { } catalog)
            return new CharacterMigration(characterChanged, false, false);

        characterChanged |= Remap(character.Items, InventoryConstants.InventoryTotal, items => character.Items = items);
        characterChanged |= CleanSkillBar(character, catalog);
        characterChanged |= ClearSkillPoints(character);
        var warehouseChanged = Remap(warehouse.Items, UserSession.WarehouseMax, items => warehouse.Items = items);
        var accountChanged = Remap(account.VipWarehouseItems, UserSession.VipWarehouseMax, items => account.VipWarehouseItems = items);
        if (settings.Value.WeaponRules.Enabled && ArrangeHands(character, warehouse, catalog, out var warehouseTouched))
        {
            characterChanged = true;
            warehouseChanged |= warehouseTouched;
        }

        return new CharacterMigration(characterChanged, warehouseChanged, accountChanged);
    }

    private bool ArrangeHands(Character character, Warehouse warehouse, ContentCatalog catalog, out bool warehouseChanged)
    {
        warehouseChanged = false;
        var slots = LoadSlots(character.Items, InventoryConstants.InventoryTotal);
        var loose = new List<(int From, ItemSlot Item)>();

        var shieldStrapped = false;
        Lift(slots, InventoryConstants.LegacySpareSlot, loose);
        if (!Fits(slots, InventoryConstants.ShieldSlot, HandRules.FitsShield))
            Lift(slots, InventoryConstants.ShieldSlot, loose);
        if (!slots[InventoryConstants.LeftHand].IsEmpty
            && Fits(slots, InventoryConstants.LeftHand, HandRules.FitsShield)
            && slots[InventoryConstants.ShieldSlot].IsEmpty)
        {
            ItemTransfer.Move(slots[InventoryConstants.LeftHand], slots[InventoryConstants.ShieldSlot]);
            shieldStrapped = true;
        }

        if (!Fits(slots, InventoryConstants.RightHand, item => HandRules.FitsMain(item, catalog, character.Class)))
            Lift(slots, InventoryConstants.RightHand, loose);
        if (!Fits(slots, InventoryConstants.LeftHand, item => HandRules.FitsOffHand(item, catalog, character.Class)))
            Lift(slots, InventoryConstants.LeftHand, loose);

        if (loose.Count == 0 && !shieldStrapped)
            return false;

        ItemSlot[]? stored = null;
        foreach (var (from, item) in loose)
        {
            var target = HandFor(slots, item, catalog, character.Class)
                ?? FirstEmpty(slots, InventoryConstants.InventoryStart, InventoryConstants.HaveMax);
            if (target == null)
            {
                stored ??= LoadSlots(warehouse.Items, UserSession.WarehouseMax);
                target = FirstEmpty(stored, 0, stored.Length) ?? slots[from];
                warehouseChanged |= target != slots[from];
            }

            ItemTransfer.Move(item, target);
        }

        character.Items = UserSessionBinaryState.SerializeSlots(slots);
        if (warehouseChanged)
            warehouse.Items = UserSessionBinaryState.SerializeSlots(stored!);
        return true;
    }

    private bool Fits(ItemSlot[] slots, int index, Func<ItemData, bool> rule) =>
        slots[index].IsEmpty || (gameData.GetItem(slots[index].ItemId) is { } item && rule(item));

    private ItemSlot? HandFor(ItemSlot[] slots, ItemSlot loose, ContentCatalog catalog, short classId)
    {
        if (gameData.GetItem(loose.ItemId) is not { } item)
            return null;

        if (slots[InventoryConstants.RightHand].IsEmpty && HandRules.FitsMain(item, catalog, classId))
            return slots[InventoryConstants.RightHand];

        return slots[InventoryConstants.ShieldSlot].IsEmpty && HandRules.FitsShield(item)
            ? slots[InventoryConstants.ShieldSlot]
            : null;
    }

    private static void Lift(ItemSlot[] slots, int index, List<(int From, ItemSlot Item)> loose)
    {
        if (slots[index].IsEmpty)
            return;

        var held = new ItemSlot();
        ItemTransfer.Move(slots[index], held);
        loose.Add((index, held));
    }

    private static ItemSlot? FirstEmpty(ItemSlot[] slots, int start, int count)
    {
        for (var index = start; index < start + count; index++)
        {
            if (slots[index].IsEmpty)
                return slots[index];
        }

        return null;
    }

    private static ItemSlot[] LoadSlots(byte[]? data, int slotCount)
    {
        var slots = new ItemSlot[slotCount];
        for (var index = 0; index < slots.Length; index++)
            slots[index] = new ItemSlot();
        UserSessionBinaryState.LoadSlots(slots, data);
        return slots;
    }

    private bool ConvertDisabledClass(Character character)
    {
        if (settings.Value.Player.AllowsClass(character.Class))
            return false;

        var nation = (int)ClassIdHelper.GetNation(character.Class);
        var warrior = (ClassSubtype)ClassIdHelper.GetSubtype(character.Class) switch
        {
            ClassSubtype.KurianNovice => ClassSubtype.WarriorNovice,
            ClassSubtype.KurianMastered => ClassSubtype.WarriorMastered,
            _ => ClassSubtype.WarriorBeginner,
        };
        character.Class = (short)(nation * ClassesPerNation + (int)warrior);
        character.Race = (CharacterRace)character.Race switch
        {
            CharacterRace.KarusKurian => (byte)CharacterRace.KarusArchTuarek,
            CharacterRace.ElMoradPorutu => (byte)CharacterRace.ElMoradBarbarian,
            _ => character.Race,
        };
        return true;
    }

    private bool Remap(byte[]? data, int slotCount, Action<byte[]> store)
    {
        if (data is not { Length: > 0 })
            return false;

        var slots = LoadSlots(data, slotCount);

        var changed = false;
        foreach (var slot in slots)
        {
            if (slot.IsEmpty)
                continue;

            var replacement = itemRemap.Resolve(slot.ItemId);
            if (replacement == slot.ItemId)
                continue;

            changed = true;
            if (replacement == ContentCatalog.NoReplacement)
                slot.Clear();
            else
                slot.ItemId = replacement;
        }

        if (changed)
            store(UserSessionBinaryState.SerializeSlots(slots));
        return changed;
    }

    private bool CleanSkillBar(Character character, ContentCatalog catalog)
    {
        var data = character.SkillData;
        if (data is not { Length: > 0 })
            return false;

        var changed = false;
        var cleaned = (byte[])data.Clone();
        for (var offset = 0; offset + SkillDataPacketWriter.BytesPerSlot <= cleaned.Length; offset += SkillDataPacketWriter.BytesPerSlot)
        {
            var entry = BitConverter.ToInt32(cleaned, offset);
            var kept = entry >= NpcItemData.FirstDirectItem ? itemRemap.Resolve(entry) : KeptSkill(entry, catalog);
            if (kept == entry)
                continue;

            changed = true;
            BitConverter.TryWriteBytes(cleaned.AsSpan(offset), kept);
        }

        if (changed)
            character.SkillData = cleaned;
        return changed;
    }

    private bool ClearSkillPoints(Character character)
    {
        if (!playStyles.Enabled || character.SkillPointData.All(points => points == 0))
            return false;

        character.SkillPointData = new byte[character.SkillPointData.Length];
        return true;
    }

    private int KeptSkill(int skillId, ContentCatalog catalog) =>
        playStyles.Enabled && skillId != EmptySkillSlot && skillId < MagicSkillRequirement.ItemSkillFirstId
            && !catalog.Skills.ContainsKey(skillId)
            ? EmptySkillSlot
            : skillId;
}
