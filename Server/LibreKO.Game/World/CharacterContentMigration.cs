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
    IPlayStyleService playStyles) : ICharacterContentMigration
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
        var warehouseChanged = Remap(warehouse.Items, UserSession.WarehouseMax, items => warehouse.Items = items);
        var accountChanged = Remap(account.VipWarehouseItems, UserSession.VipWarehouseMax, items => account.VipWarehouseItems = items);
        return new CharacterMigration(characterChanged, warehouseChanged, accountChanged);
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

        var slots = new ItemSlot[slotCount];
        for (var index = 0; index < slots.Length; index++)
            slots[index] = new ItemSlot();
        UserSessionBinaryState.LoadSlots(slots, data);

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

    private int KeptSkill(int skillId, ContentCatalog catalog) =>
        playStyles.Enabled && skillId != EmptySkillSlot && skillId < MagicSkillRequirement.ItemSkillFirstId
            && !catalog.Skills.ContainsKey(skillId)
            ? EmptySkillSlot
            : skillId;
}
