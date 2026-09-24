using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public enum ArrangeResult : byte
{
    Failed = 0,
    Succeeded = 1,
}

public enum ShieldStanceResult : byte
{
    Refused = 0,
    Changed = 1,
    State = 2,
    CoolingDown = 3,
    Busy = 4,
    Disabled = 5,
}

public sealed class ItemMovePacketWriter
{
    public const int InventoryEntryBytes = 19;

    public sealed class StatBlock
    {
        public short TotalHit { get; set; }
        public short TotalAc { get; set; }
        public int MaxWeight { get; set; }
        public short MaxHp { get; set; }
        public short MaxMp { get; set; }
        public short StrengthBonus { get; set; }
        public short StaminaBonus { get; set; }
        public short DexterityBonus { get; set; }
        public short IntelligenceBonus { get; set; }
        public short CharismaBonus { get; set; }
        public short FireResistance { get; set; }
        public short ColdResistance { get; set; }
        public short LightningResistance { get; set; }
        public short MagicResistance { get; set; }
        public short DiseaseResistance { get; set; }
        public short PoisonResistance { get; set; }
    }

    public const byte ShieldLowered = 0;
    public const byte ShieldRaised = 1;

    public readonly record struct HandEntry(int ItemId, ushort Durability, ushort Count, byte Flag);

    public readonly record struct InventoryEntry(
        int ItemId,
        ushort Durability,
        ushort Count,
        byte Flag,
        ushort RentalMinutes,
        int Serial,
        int ExpiresAt);

    private readonly List<InventoryEntry> _inventory = [];
    private readonly List<HandEntry> _hands = [];
    private bool _shieldRaised;

    public byte Command { get; set; }
    public byte SubCommand { get; set; }
    public StatBlock? Stats { get; set; }

    public static ItemMovePacketWriter Move(byte subCommand) =>
        new() { Command = (byte)ItemMoveSubOpcode.Move, SubCommand = subCommand };

    public static ItemMovePacketWriter Arranged() =>
        new() { Command = (byte)ItemMoveSubOpcode.ArrangeInventory, SubCommand = (byte)ArrangeResult.Succeeded };

    public static ItemMovePacketWriter ArrangeRefused() =>
        new() { Command = (byte)ItemMoveSubOpcode.ArrangeInventory, SubCommand = (byte)ArrangeResult.Failed };

    public static ItemMovePacketWriter ShieldStance(ShieldStanceResult result, bool shieldRaised) =>
        new() { Command = (byte)ItemMoveSubOpcode.ShieldStance, SubCommand = (byte)result, _shieldRaised = shieldRaised };

    public ItemMovePacketWriter AddHandSlot(int itemId, short durability, ushort count, byte flag)
    {
        _hands.Add(new HandEntry(itemId, durability < 0 ? (ushort)0 : (ushort)durability, count, flag));
        return this;
    }

    public ItemMovePacketWriter AddInventorySlot(int itemId, short durability, ushort count, byte flag)
    {
        _inventory.Add(new InventoryEntry(
            itemId,
            durability < 0 ? (ushort)0 : (ushort)durability,
            count,
            flag,
            RentalMinutes: 0,
            Serial: 0,
            ExpiresAt: 0));

        return this;
    }

    public Packet Build()
    {
        var packet = new Packet(GameOpcodes.GS_ITEM_MOVE);
        packet.WriteByte(Command);
        packet.WriteByte(SubCommand);

        if (Command == (byte)ItemMoveSubOpcode.ArrangeInventory)
        {
            foreach (var entry in _inventory)
            {
                packet.WriteInt(entry.ItemId);
                packet.WriteUShort(entry.Durability);
                packet.WriteUShort(entry.Count);
                packet.WriteByte(entry.Flag);
                packet.WriteUShort(entry.RentalMinutes);
                packet.WriteInt(entry.Serial);
                packet.WriteInt(entry.ExpiresAt);
            }

            return packet;
        }

        if (Command == (byte)ItemMoveSubOpcode.ShieldStance)
        {
            packet.WriteByte(_shieldRaised ? ShieldRaised : ShieldLowered);
            foreach (var entry in _hands)
            {
                packet.WriteInt(entry.ItemId);
                packet.WriteUShort(entry.Durability);
                packet.WriteUShort(entry.Count);
                packet.WriteByte(entry.Flag);
            }

            WriteStats(packet, Stats ?? new StatBlock());
            return packet;
        }

        if (SubCommand == (byte)ItemMoveSubOpcode.Failed || Stats is null)
            return packet;

        WriteStats(packet, Stats);
        return packet;
    }

    private static void WriteStats(Packet packet, StatBlock stats)
    {
        packet.WriteShort(stats.TotalHit);
        packet.WriteShort(stats.TotalAc);
        packet.WriteInt(stats.MaxWeight);
        packet.WriteByte(0);
        packet.WriteByte(0);
        packet.WriteShort(stats.MaxHp);
        packet.WriteShort(stats.MaxMp);
        packet.WriteShort(stats.StrengthBonus);
        packet.WriteShort(stats.StaminaBonus);
        packet.WriteShort(stats.DexterityBonus);
        packet.WriteShort(stats.IntelligenceBonus);
        packet.WriteShort(stats.CharismaBonus);
        packet.WriteShort(stats.FireResistance);
        packet.WriteShort(stats.ColdResistance);
        packet.WriteShort(stats.LightningResistance);
        packet.WriteShort(stats.MagicResistance);
        packet.WriteShort(stats.DiseaseResistance);
        packet.WriteShort(stats.PoisonResistance);
    }
}
