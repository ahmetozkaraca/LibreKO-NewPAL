using LibreKO.Common.Infrastructure.Network;

namespace LibreKO.Game.Protocol.Writers;

public sealed class NpcServicePacketWriter
{
    public const byte ClanCapeSub = 20;
    public const byte ClassChangeOpenSub = 1;

    public readonly record struct ShopEntry(byte Line, byte Index, int ItemId);

    public static Packet TradeNpc(int sellingGroup, IReadOnlyList<ShopEntry> entries) =>
        Shop(GameOpcodes.GS_TRADE_NPC, sellingGroup, entries);

    public static Packet RepairNpc(int sellingGroup, IReadOnlyList<ShopEntry> entries) =>
        Shop(GameOpcodes.GS_REPAIR_NPC, sellingGroup, entries);

    private static Packet Shop(GameOpcodes opcode, int sellingGroup, IReadOnlyList<ShopEntry> entries)
    {
        var packet = new Packet(opcode);
        packet.WriteInt(sellingGroup);
        packet.WriteUShort(checked((ushort)entries.Count));
        foreach (var entry in entries)
        {
            packet.WriteByte(entry.Line);
            packet.WriteByte(entry.Index);
            packet.WriteInt(entry.ItemId);
        }
        return packet;
    }

    public static Packet ClanCapeNpc()
    {
        var packet = new Packet(GameOpcodes.GS_KNIGHTS_PROCESS);
        packet.WriteByte(ClanCapeSub);
        return packet;
    }

    public static Packet WarehouseNpc(byte sub)
    {
        var packet = new Packet(GameOpcodes.GS_WAREHOUSE);
        packet.WriteByte(sub);
        return packet;
    }

    public static Packet ClassChangeNpc()
    {
        var packet = new Packet(GameOpcodes.GS_CLASS_CHANGE);
        packet.WriteByte(ClassChangeOpenSub);
        return packet;
    }
}
