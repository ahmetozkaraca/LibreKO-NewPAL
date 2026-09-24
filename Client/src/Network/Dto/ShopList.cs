namespace LibreKO.Network;

public readonly record struct ShopEntry(byte Line, byte Index, int ItemId);

public sealed record ShopList(int SellingGroup, ShopEntry[] Entries)
{
    public const int EntrySize = 6;

    public static ShopList Read(Packet packet)
    {
        var sellingGroup = packet.ReadInt();
        var count = packet.ReadUShort();
        if (packet.RemainingBytes != count * EntrySize)
            throw new InvalidDataException("Shop list length does not match its entry count.");

        var entries = new ShopEntry[count];
        for (var index = 0; index < entries.Length; index++)
            entries[index] = new ShopEntry(packet.ReadByte(), packet.ReadByte(), packet.ReadInt());
        return new ShopList(sellingGroup, entries);
    }
}
