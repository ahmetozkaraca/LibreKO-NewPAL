using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using NSubstitute;
using Xunit;

namespace LibreKO.Game.Tests;

public class GenieHammerTests
{
    [Theory]
    [InlineData(true, 10, 30, true)]
    [InlineData(true, 10, 1, true)]
    [InlineData(true, 11, 30, false)]
    [InlineData(false, 0, 30, false)]
    [InlineData(true, 0, 0, false)]
    public async Task RepairRequiresActiveGenieWornGearAndACharge(bool active, short durability, short charges, bool expected)
    {
        var client = Substitute.For<IClient>();
        var session = new UserSession(client, 1, 1) { Hp = 100, Level = 60, GenieActive = active };
        session.GenieTime.Load(7200);
        var data = Substitute.For<IGameDataService>();
        data.GetItem(100).Returns(new ItemData { Num = 100, Duration = 100 });
        data.GetItem(101).Returns(new ItemData { Num = 101, Duration = 100 });
        data.GetItem(810227000).Returns(new ItemData { Num = 810227000, Duration = 30, ReqLevelMax = 100 });
        session.Inventory[6].ItemId = 100;
        session.Inventory[6].Durability = durability;
        session.Inventory[7].ItemId = 101;
        session.Inventory[7].Durability = 75;
        var hammer = session.Inventory[InventoryConstants.InventoryStart];
        hammer.ItemId = 810227000; hammer.Count = 1; hammer.Durability = charges;
        var service = new GenieHammerService(data, Substitute.For<IUserNotificationService>(), TimeProvider.System);
        Assert.Equal(expected, await service.UseAsync(session, 10));
        Assert.Equal(expected ? 100 : durability, session.Inventory[6].Durability);
        Assert.Equal(expected ? 100 : 75, session.Inventory[7].Durability);
        Assert.Equal(expected ? charges - 1 : charges, hammer.Durability);
        if (expected)
        {
            Assert.False(await service.UseAsync(session, 10));
            Assert.Equal(charges - 1, hammer.Durability);
        }
    }

    private const int WornItem = 100;
    private const int OtherWornItem = 101;
    private const int Hammer = 810227000;
    private const int WornSlot = 6;
    private const int OtherWornSlot = 7;
    private const short FullDurability = 100;
    private const short HammerDurability = 30;
    private const short WornDurability = 10;
    private const short OtherDurability = 75;
    private const short HammerCharges = 30;
    private const byte HammerMaxLevel = 100;
    private const byte PlayerLevel = 60;
    private const short PlayerHp = 100;
    private const int RepairThreshold = 10;
    private const int GenieSeconds = 7200;

    private readonly ManualClock _clock = new();

    [Fact]
    public async Task AStallBeingSetUpLocksTheHammerLikeAnyOtherInventoryChange()
    {
        var (session, service) = Create();
        session.Trade.IsSellingMerchantPreparing = true;

        Assert.False(await service.UseAsync(session, RepairThreshold));
        Assert.Equal(WornDurability, session.Inventory[WornSlot].Durability);
        Assert.Equal(HammerCharges, session.Inventory[InventoryConstants.InventoryStart].Durability);
    }

    [Fact]
    public async Task AHammerExpiresByTheServerClock()
    {
        var (session, service) = Create();
        var hammer = session.Inventory[InventoryConstants.InventoryStart];
        hammer.ExpiresAt = _clock.GetUtcNow().ToUnixTimeSeconds() + 1;

        Assert.True(await service.UseAsync(session, RepairThreshold));

        session.Inventory[WornSlot].Durability = WornDurability;
        _clock.Advance(TimeSpan.FromSeconds(1));

        Assert.False(await service.UseAsync(session, RepairThreshold));
        Assert.Equal(WornDurability, session.Inventory[WornSlot].Durability);
    }

    private (UserSession Session, GenieHammerService Service) Create()
    {
        var session = new UserSession(Substitute.For<IClient>(), 1, 1) { Hp = PlayerHp, Level = PlayerLevel, GenieActive = true };
        session.GenieTime.Load(GenieSeconds);
        var data = Substitute.For<IGameDataService>();
        data.GetItem(WornItem).Returns(new ItemData { Num = WornItem, Duration = FullDurability });
        data.GetItem(OtherWornItem).Returns(new ItemData { Num = OtherWornItem, Duration = FullDurability });
        data.GetItem(Hammer).Returns(new ItemData { Num = Hammer, Duration = HammerDurability, ReqLevelMax = HammerMaxLevel });
        session.Inventory[WornSlot].ItemId = WornItem;
        session.Inventory[WornSlot].Durability = WornDurability;
        session.Inventory[OtherWornSlot].ItemId = OtherWornItem;
        session.Inventory[OtherWornSlot].Durability = OtherDurability;
        var hammer = session.Inventory[InventoryConstants.InventoryStart];
        hammer.ItemId = Hammer;
        hammer.Count = ItemTransfer.SingleItem;
        hammer.Durability = HammerCharges;
        return (session, new GenieHammerService(data, Substitute.For<IUserNotificationService>(), _clock));
    }
}
