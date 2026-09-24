using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Infrastructure.Persistence;
using LibreKO.Common.Tests;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class PremiumStoreTests : GameTestBase
{
    private const int AccountId = 40;
    private const int CharacterId = 41;
    private const int Price = 100;
    private const int StartingCash = 1000;
    private const byte StoreOpen = 1;
    private const byte StoreBuy = 8;
    private const byte StoreBuyItem = 1;
    private const byte StoreCatalog = 3;
    private const byte StoreCategories = 4;
    private const byte RetailGoldPremium = 5;
    private const int RetailGoldExpPercent = 20;
    private const int RetailRowPercentForOurType = 50;
    private const int RetailDropPercent = 1;
    private const int Level = 10;
    private const long BaseExp = 1000;

    [Fact]
    public async Task TheStoreListsOnlyThePremiumProduct()
    {
        using var provider = Store(db => db.PusItems.Add(new PusItemData
        {
            Id = 7, ItemId = 800079000, Name = "HP Scroll", Price = 100, Category = 1, Description = "Retail listing",
        }));
        var (session, sent, _) = Online(provider);

        await Send(provider, session, [StoreOpen]);

        var catalog = sent.Single(packet => Header(packet) == (StoreOpen, StoreCatalog));
        catalog.ReadUShort().Should().Be(1);
        catalog.ReadInt().Should().Be(StoreSettings.PremiumEntryId);
        catalog.ReadInt().Should().Be(StoreSettings.GoldPremiumVoucherItemId);
        catalog.ReadSByteString().Should().Be("Premium");
        catalog.ReadSByteString();
        catalog.ReadByte().Should().Be(StoreSettings.PremiumCategoryId);
        catalog.ReadInt().Should().Be(Price);

        var categories = sent.Single(packet => Header(packet) == (StoreOpen, StoreCategories));
        categories.ReadByte().Should().Be(1);
        categories.ReadByte().Should().Be(StoreSettings.PremiumCategoryId);
    }

    [Fact]
    public async Task BuyingPremiumChargesKnightCashAndGrantsThirtyDays()
    {
        using var provider = Store();
        var (session, sent, clock) = Online(provider);

        await Buy(provider, session, StoreSettings.PremiumEntryId, 1);

        session.KnightCash.Should().Be(StartingCash - Price);
        session.PremiumType.Should().Be(StoreSettings.PremiumType);
        session.PremiumExpiry.Should().Be(clock.GetUtcNow().UtcDateTime.AddDays(StoreSettings.DefaultPremiumDays));
        session.AccountStatus.Should().Be(UserSession.AccountStatusPremium);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_PREMIUM);
        var result = sent.Single(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_SHOPPING_MALL);
        result.ReadByte().Should().Be(StoreBuy);
        result.ReadByte().Should().Be(StoreBuyItem);
        result.ReadByte().Should().Be(ShoppingMallPacketWriter.Succeeded);
        result.ReadInt().Should().Be(StartingCash - Price);

        await using var scope = provider.CreateAsyncScope();
        var account = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Accounts.SingleAsync();
        account.KnightCash.Should().Be(StartingCash - Price);
        account.PremiumType.Should().Be(StoreSettings.PremiumType);
    }

    [Fact]
    public async Task BuyingAgainExtendsThePremiumThatIsRunning()
    {
        using var provider = Store();
        var (session, _, clock) = Online(provider);

        await Buy(provider, session, StoreSettings.PremiumEntryId, 1);
        await Buy(provider, session, StoreSettings.PremiumEntryId, 2);

        session.KnightCash.Should().Be(StartingCash - 3 * Price);
        session.PremiumExpiry.Should().Be(clock.GetUtcNow().UtcDateTime.AddDays(3 * StoreSettings.DefaultPremiumDays));
    }

    [Theory]
    [InlineData(StoreSettings.PremiumEntryId, Price - 1)]
    [InlineData(StoreSettings.PremiumEntryId + 1, StartingCash)]
    public async Task ARefusedPurchaseChangesNothingAndSaysSo(int entryId, int knightCash)
    {
        using var provider = Store();
        var (session, sent, _) = Online(provider);
        session.KnightCash = knightCash;

        await Buy(provider, session, entryId, 1);

        session.KnightCash.Should().Be(knightCash);
        session.PremiumType.Should().Be(0);
        var result = sent.Should().ContainSingle().Which;
        result.ReadByte().Should().Be(StoreBuy);
        result.ReadByte().Should().Be(StoreBuyItem);
        result.ReadByte().Should().Be(ShoppingMallPacketWriter.Failed);
    }

    [Theory]
    [InlineData(true, StoreSettings.PremiumType, StoreSettings.DefaultPremiumBonusPercent)]
    [InlineData(false, StoreSettings.PremiumType, RetailRowPercentForOurType)]
    [InlineData(true, RetailGoldPremium, RetailGoldExpPercent)]
    public async Task ThePremiumExpBonusComesFromTheStoreSettings(bool singlePremium, byte premiumType, int expectedPercent)
    {
        using var provider = CreateProvider(_ => { },
            gameData =>
            {
                gameData.GetMaxExpForLevel(Level).Returns(long.MaxValue / 2);
                gameData.PremiumItemExpTable.Returns(
                [
                    new PremiumItemExpData { Type = StoreSettings.PremiumType, MinLevel = 1, MaxLevel = 83, Percent = RetailRowPercentForOurType },
                    new PremiumItemExpData { Type = RetailGoldPremium, MinLevel = 1, MaxLevel = 83, Percent = RetailGoldExpPercent },
                ]);
            },
            settings => settings.Store.SinglePremium = singlePremium);
        var (session, _, _) = Online(provider);
        session.Level = Level;
        session.PremiumService = premiumType;
        session.PremiumExpiry = DateTime.UtcNow.AddDays(1);

        await provider.GetRequiredService<IPlayerProgressionService>().AwardExperienceAsync(session, BaseExp);

        session.Experience.Should().Be(BaseExp * (100 + expectedPercent) / 100);
    }

    [Theory]
    [InlineData(true, StoreSettings.PremiumType, StoreSettings.DefaultPremiumBonusPercent)]
    [InlineData(false, StoreSettings.PremiumType, RetailDropPercent)]
    [InlineData(true, RetailGoldPremium, RetailDropPercent)]
    public void ThePremiumDropBonusComesFromTheStoreSettings(bool singlePremium, byte premiumType, int expectedPercent)
    {
        var gameData = Substitute.For<IGameDataService>();
        gameData.GetPremiumProperty(Arg.Any<byte>(), PremiumPropertyType.Drop).Returns(RetailDropPercent);

        PremiumBonus.DropPercent(new StoreSettings { SinglePremium = singlePremium }, gameData, premiumType)
            .Should().Be(expectedPercent);
    }

    [Fact]
    public void TheRetailStoreIsTheDefault()
    {
        new StoreSettings().SinglePremium.Should().BeFalse();
        new StoreSettings().IsStorePremium(StoreSettings.PremiumType).Should().BeFalse();
    }

    private static ServiceProvider Store(Action<AppDbContext>? seed = null)
    {
        var clock = new ManualClock();
        clock.Advance(DateTimeOffset.UtcNow - clock.GetUtcNow());
        return CreateProvider(
            db =>
            {
                db.Accounts.Add(new Account { Id = AccountId, Login = "buyer", Password = "secret", KnightCash = StartingCash });
                db.Characters.Add(new Character { Id = CharacterId, AccountId = AccountId, Name = "Buyer" });
                seed?.Invoke(db);
            },
            configureSettings: settings =>
            {
                settings.Store.SinglePremium = true;
                settings.Store.PremiumPrice = Price;
            },
            configureServices: services => services.AddSingleton<TimeProvider>(clock));
    }

    private static (UserSession Session, List<Packet> Sent, TimeProvider Clock) Online(ServiceProvider provider)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var sent = new List<Packet>();
        client.SendPacket(Arg.Do<Packet>(packet => sent.Add(packet)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var session = provider.GetRequiredService<SessionManager>().CreateSession(client, CharacterId, AccountId);
        session.Name = "Buyer";
        session.Hp = 100;
        session.KnightCash = StartingCash;
        return (session, sent, provider.GetRequiredService<TimeProvider>());
    }

    private static async Task Buy(ServiceProvider provider, UserSession session, int entryId, byte count)
    {
        var request = new Packet(GameOpcodes.GS_SHOPPING_MALL);
        request.WriteByte(StoreBuy);
        request.WriteByte(StoreBuyItem);
        request.WriteByte(StoreBuyItem);
        request.WriteInt(entryId);
        request.WriteByte(count);
        await provider.GetRequiredService<IShoppingMallPacketCoordinator>().HandleAsync(session.Client, request);
    }

    private static Task Send(ServiceProvider provider, UserSession session, byte[] body)
    {
        var request = new Packet(GameOpcodes.GS_SHOPPING_MALL);
        request.WriteBytes(body);
        return provider.GetRequiredService<IShoppingMallPacketCoordinator>().HandleAsync(session.Client, request);
    }

    private static (byte, byte) Header(Packet packet)
    {
        packet.ResetOffset();
        return (packet.ReadByte(), packet.ReadByte());
    }
}
