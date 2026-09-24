using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class ShopListTests
{
    private const int SellingGroup = 255000;
    private const int Potion = 389010000;
    private const int Arrow = 391010000;

    private static Packet ShopPacket(int sellingGroup, ushort count, params ShopEntry[] entries)
    {
        var packet = new Packet(GameOpcodes.GS_TRADE_NPC);
        packet.WriteInt(sellingGroup);
        packet.WriteUShort(count);
        foreach (var entry in entries)
        {
            packet.WriteByte(entry.Line);
            packet.WriteByte(entry.Index);
            packet.WriteInt(entry.ItemId);
        }
        return packet;
    }

    [Fact]
    public void TheServersListIsReadInOrder()
    {
        var shop = ShopList.Read(ShopPacket(SellingGroup, 2, new ShopEntry(0, 3, Potion), new ShopEntry(1, 0, Arrow)));

        Assert.Equal(SellingGroup, shop.SellingGroup);
        Assert.Equal([new ShopEntry(0, 3, Potion), new ShopEntry(1, 0, Arrow)], shop.Entries);
    }

    [Fact]
    public void AnEmptyShopHasNoEntries()
    {
        Assert.Empty(ShopList.Read(ShopPacket(SellingGroup, 0)).Entries);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 2)]
    public void ACountThatDoesNotMatchTheEntriesIsRejected(ushort count, int written)
    {
        var entries = Enumerable.Repeat(new ShopEntry(0, 0, Potion), written).ToArray();

        Assert.Throws<InvalidDataException>(() => ShopList.Read(ShopPacket(SellingGroup, count, entries)));
    }
}
