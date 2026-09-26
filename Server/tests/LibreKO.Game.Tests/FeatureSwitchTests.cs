using System.Runtime.CompilerServices;
using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Catalog;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.Startup;
using LibreKO.Game.World;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class FeatureSwitchTests : GameTestBase
{
    private const int LotteryId = 1;
    private const int MinutesPerDay = 24 * 60;
    private const int MinutesPerHour = 60;
    private const int RetailRentalCatalogSize = 3;

    private static readonly GameFeature OurDisabledFeatures =
        GameFeature.VipWarehouse | GameFeature.Rental | GameFeature.Lottery | GameFeature.CollectionRace
        | GameFeature.Attendance | GameFeature.RewardDraws | GameFeature.Auction | GameFeature.Bounty
        | GameFeature.Tournament | GameFeature.Forces | GameFeature.GlobalMap | GameFeature.NationTax
        | GameFeature.KingSystem | GameFeature.Siege | GameFeature.Rebirth | GameFeature.Genie
        | GameFeature.Pets | GameFeature.Disguise | GameFeature.BeautyShop | GameFeature.ChatRooms
        | GameFeature.FishingHall | GameFeature.ChaoticGenerator | GameFeature.RingUpgrade | GameFeature.ItemCombine;

    [Fact]
    public void EverySystemIsOnByDefaultLikeRetail()
    {
        var features = new GameServerSettings().Features;

        features.Disabled.Should().Be(GameFeature.None);
        foreach (var feature in Enum.GetValues<GameFeature>())
            features.IsEnabled(feature).Should().BeTrue();
    }

    [Fact]
    public void TheShippedSettingsSwitchOffOurRemovedSystems()
    {
        var settings = ShippedSettings();

        settings.Features.Disabled.Should().Be(OurDisabledFeatures);
        settings.Store.SinglePremium.Should().BeTrue();
        settings.Store.PremiumDays.Should().Be(StoreSettings.DefaultPremiumDays);
        settings.Store.PremiumExpPercent.Should().Be(StoreSettings.DefaultPremiumBonusPercent);
        settings.Store.PremiumDropPercent.Should().Be(StoreSettings.DefaultPremiumBonusPercent);
    }

    [Fact]
    public void TheFeaturePacketCarriesTheDisabledMask()
    {
        var mask = (uint)(GameFeature.Lottery | GameFeature.Pets);

        var packet = ClientSettingsPacketWriter.DisabledFeatures(mask);

        packet.GetOpcode().Should().Be((byte)GameOpcodes.GS_CLIENT_SETTINGS);
        packet.ReadByte().Should().Be(ClientSettingsPacketCoordinator.SubDisabledFeatures);
        packet.ReadUInt().Should().Be(mask);
        packet.RemainingBytes.Should().Be(0);
    }

    [Fact]
    public async Task LoadingTheWorldTellsTheClientWhichSystemsAreOff()
    {
        var disabled = GameFeature.Lottery | GameFeature.Pets;
        using var provider = CreateProvider(
            db =>
            {
                db.Accounts.Add(new Account { Login = "switches", Password = "pw", Nation = AccountNation.Karus });
                db.SaveChanges();
                db.Characters.Add(new Character
                {
                    AccountId = db.Accounts.Single().Id, Name = "Switches", Race = 1, Class = 101, Level = 10,
                    Hp = 100, Mp = 100, MapId = 1, Items = new byte[InventoryConstants.InventoryTotal * 8],
                    SkillPointData = new byte[9],
                });
            },
            configureSettings: settings =>
            {
                settings.Features.Lottery = false;
                settings.Features.Pets = false;
            });
        var accountId = await GetAccountIdAsync(provider, "switches");
        var sent = new List<Packet>();
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.IsCryptoEnabled.Returns(true);
        client.AccountId.Returns(accountId);
        client.CharacterId.Returns(await GetCharacterIdAsync(provider, "Switches"));
        client.SendPacket(Arg.Do<Packet>(sent.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        (await provider.GetRequiredService<IAccountLockService>().AcquireAsync(client, accountId)).Granted.Should().BeTrue();

        var load = new Packet(GameOpcodes.GS_GAMESTART);
        load.WriteByte((byte)GameStartSubOpcode.Load);
        await provider.GetRequiredService<IPacketHandler>().HandlePacket(client, load);

        var switches = sent.Single(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_CLIENT_SETTINGS);
        switches.ReadByte().Should().Be(ClientSettingsPacketCoordinator.SubDisabledFeatures);
        switches.ReadUInt().Should().Be((uint)disabled);
        sent.IndexOf(switches).Should().BeLessThan(sent.FindLastIndex(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_GAMESTART));
    }

    [Theory]
    [InlineData(GameOpcodes.GS_LOTTERY, nameof(FeatureSettings.Lottery), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_LOTTERY, nameof(FeatureSettings.Lottery), new byte[] { 1 }, new byte[] { 1, 0 })]
    [InlineData(GameOpcodes.GS_VIP_WAREHOUSE, nameof(FeatureSettings.VipWarehouse), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_VIP_WAREHOUSE, nameof(FeatureSettings.VipWarehouse), new byte[] { 11, 1, 2, 3, 4 }, new byte[] { 1, 3 })]
    [InlineData(GameOpcodes.GS_RENTAL, nameof(FeatureSettings.Rental), new byte[] { 1 }, new byte[] { 1, 0, 0 })]
    [InlineData(GameOpcodes.GS_COLLECTION_RACE, nameof(FeatureSettings.CollectionRace), new byte[0], new byte[] { 4 })]
    [InlineData(GameOpcodes.GS_EVENT_BOARD, nameof(FeatureSettings.Attendance), new byte[] { 4, 0, 0, 0, 0 }, new byte[] { 4, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(GameOpcodes.GS_EVENT_BOARD, nameof(FeatureSettings.RewardDraws), new byte[] { 8 }, new byte[] { 8, 0 })]
    [InlineData(GameOpcodes.GS_FORTUNE, nameof(FeatureSettings.RewardDraws), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_AUCTION, nameof(FeatureSettings.Auction), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_BOUNTY, nameof(FeatureSettings.Bounty), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_TOURNAMENT, nameof(FeatureSettings.Tournament), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_FORCES, nameof(FeatureSettings.Forces), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_GLOBAL_MAP, nameof(FeatureSettings.GlobalMap), new byte[] { 1 }, new byte[] { 1, 0, 0 })]
    [InlineData(GameOpcodes.GS_NATION_TAX, nameof(FeatureSettings.NationTax), new byte[] { 1 }, new byte[] { 1, 0, 0 })]
    [InlineData(GameOpcodes.GS_KING, nameof(FeatureSettings.KingSystem), new byte[] { 1, 1 }, new byte[] { 1, 1, 0 })]
    [InlineData(GameOpcodes.GS_KING, nameof(FeatureSettings.KingSystem), new byte[] { 3, 2 }, new byte[] { 3, 2, 0 })]
    [InlineData(GameOpcodes.GS_SIEGE, nameof(FeatureSettings.Siege), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_REBIRTH, nameof(FeatureSettings.Rebirth), new byte[] { 1 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_CLASS_CHANGE, nameof(FeatureSettings.Rebirth), new byte[] { 7 }, new byte[] { 7, 0 })]
    [InlineData(GameOpcodes.GS_GENIE, nameof(FeatureSettings.Genie), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_GUARD_PET, nameof(FeatureSettings.Pets), new byte[] { 1 }, new byte[] { 1, 0 })]
    [InlineData(GameOpcodes.GS_DISGUISE, nameof(FeatureSettings.Disguise), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_CHANGE_HAIR, nameof(FeatureSettings.BeautyShop), new byte[] { 1 }, new byte[] { 1 })]
    [InlineData(GameOpcodes.GS_CHATROOM, nameof(FeatureSettings.ChatRooms), new byte[] { 2 }, new byte[] { 2, 0 })]
    [InlineData(GameOpcodes.GS_FISHING_HALL, nameof(FeatureSettings.FishingHall), new byte[] { 1 }, new byte[] { 1, 0, 0 })]
    [InlineData(GameOpcodes.GS_ITEM_UPGRADE, nameof(FeatureSettings.ChaoticGenerator), new byte[] { 5 }, new byte[] { 5, 2 })]
    [InlineData(GameOpcodes.GS_RING_UPGRADE, nameof(FeatureSettings.RingUpgrade), new byte[] { 2 }, new byte[] { 2, 2 })]
    [InlineData(GameOpcodes.GS_ITEM_COMBINE, nameof(FeatureSettings.ItemCombine), new byte[] { 2 }, new byte[] { 2, 0 })]
    public async Task ADisabledSystemAnswersWithItsOwnRefusal(
        GameOpcodes opcode, string feature, byte[] request, byte[] expectedReply)
    {
        using var provider = CreateProvider(_ => { }, configureSettings: settings => Disable(settings, feature));
        var (session, sent) = Online(provider);

        await Route(provider, session, opcode, request);

        var reply = sent.Should().ContainSingle().Which;
        reply.GetOpcode().Should().Be((byte)opcode);
        reply.GetData().Should().StartWith(expectedReply);
    }

    [Fact]
    public async Task AnEnabledSystemStillReachesItsHandler()
    {
        using var provider = CreateProvider(_ => { });
        var (session, sent) = Online(provider);

        await Route(provider, session, GameOpcodes.GS_RENTAL, [MiscPacketCoordinator.RentalList]);

        var reply = sent.Should().ContainSingle().Which;
        reply.ReadByte().Should().Be(MiscPacketCoordinator.RentalList);
        reply.ReadUShort().Should().Be(RetailRentalCatalogSize);
    }

    [Theory]
    [InlineData(GameOpcodes.GS_ITEM_UPGRADE, (byte)ItemUpgradeSubOpcode.Upgrade, GameFeature.None)]
    [InlineData(GameOpcodes.GS_ITEM_UPGRADE, (byte)ItemUpgradeSubOpcode.BifrostExchange, GameFeature.ChaoticGenerator)]
    [InlineData(GameOpcodes.GS_CLASS_CHANGE, (byte)ClassChangeSubOpcode.StatReset, GameFeature.None)]
    [InlineData(GameOpcodes.GS_CLASS_CHANGE, (byte)ClassChangeSubOpcode.RebirthStatReset, GameFeature.Rebirth)]
    [InlineData(GameOpcodes.GS_EVENT_BOARD, (byte)EventBoardSubOpcode.AttendanceClaim, GameFeature.Attendance)]
    [InlineData(GameOpcodes.GS_EVENT_BOARD, (byte)EventBoardSubOpcode.RouletteOpen, GameFeature.RewardDraws)]
    [InlineData(GameOpcodes.GS_MOVE, 0, GameFeature.None)]
    public void ASharedOpcodeOnlyGatesTheSubOpcodesOfItsSystem(GameOpcodes opcode, byte sub, GameFeature expected)
    {
        var packet = new Packet(opcode);
        packet.WriteByte(sub);

        FeatureGate.FeatureOf(opcode, packet).Should().Be(expected);
        packet.ReadByte().Should().Be(sub, "the handler still reads the request from its start");
    }

    [Fact]
    public async Task AGameMasterCannotStartADisabledLottery()
    {
        using var provider = CreateProvider(_ => { },
            configureSettings: settings => settings.Features.Lottery = false,
            configureServices: services => services.AddFeatureGatedEventServices());
        var (gm, sent) = Online(provider);
        gm.IsGM = true;

        await provider.GetRequiredService<IAdminPacketCoordinator>().HandleGmCommandAsync(gm, "+lottery start 1");

        provider.GetRequiredService<ILotteryService>().ActiveEvent.Should().BeNull();
        var notice = sent.Should().ContainSingle().Which;
        notice.GetOpcode().Should().Be((byte)GameOpcodes.GS_CHAT);
        notice.GetData().Should().ContainInConsecutiveOrder(
            System.Text.Encoding.ASCII.GetBytes(FeatureGate.DisabledText(GameFeature.Lottery)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSchedulerOnlyAutoStartsAnEnabledLottery(bool enabled)
    {
        using var provider = CreateProvider(_ => { },
            gameData =>
            {
                var lottery = new LotteryEventData { Id = LotteryId, Name = "Lottery", DurationMinutes = 15, AutoStart = true };
                gameData.LotteryEventTable.Returns(new Dictionary<int, LotteryEventData> { [LotteryId] = lottery });
                gameData.LotterySchedulesByEvent.Returns(EveryMinuteOfTheDay().ToLookup(schedule => schedule.LotteryId));
                gameData.LotteryRewardsByEvent.Returns(Array.Empty<LotteryRewardData>().ToLookup(reward => reward.LotteryId));
            },
            settings => settings.Features.Lottery = enabled,
            services => services.AddFeatureGatedEventServices());
        var lotteryService = provider.GetRequiredService<ILotteryService>();

        await lotteryService.TickAsync();

        (lotteryService.ActiveEvent != null).Should().Be(enabled);
    }

    [Fact]
    public async Task ADisabledCollectionRaceTellsTheGameMasterAndStaysIdle()
    {
        var gameData = Substitute.For<IGameDataService>();
        var inner = new CollectionRaceService(new SessionManager(), gameData, Substitute.For<IUserNotificationService>(),
            Substitute.For<IPlayerProgressionService>(), Substitute.For<IMailService>(),
            Substitute.For<ILogger<CollectionRaceService>>());
        var settings = new GameServerSettings();
        settings.Features.CollectionRace = false;
        var races = new FeatureGatedCollectionRaceService(inner, Options.Create(settings));
        using var provider = CreateProvider(_ => { });
        var (gm, sent) = Online(provider);

        await races.StartRaceAsync(1, gm);
        await races.SyncPlayerAsync(gm);
        await races.TickAsync();

        races.ActiveRaces.Should().BeEmpty();
        _ = gameData.DidNotReceive().CollectionRaceTable;
        sent.Should().ContainSingle().Which.GetOpcode().Should().Be((byte)GameOpcodes.GS_CHAT);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABackgroundTickOnlyRunsForAnEnabledSystem(bool enabled)
    {
        var inner = Substitute.For<IHostedService>();
        var settings = new GameServerSettings();
        settings.Features.Pets = enabled;
        var hosted = new FeatureHostedService(inner, GameFeature.Pets, Options.Create(settings));

        await hosted.StartAsync(CancellationToken.None);
        await hosted.StopAsync(CancellationToken.None);

        await inner.Received(enabled ? 1 : 0).StartAsync(Arg.Any<CancellationToken>());
        await inner.Received(enabled ? 1 : 0).StopAsync(Arg.Any<CancellationToken>());
    }

    private static IEnumerable<LotteryScheduleData> EveryMinuteOfTheDay() =>
        Enumerable.Range(0, MinutesPerDay).Select(minute => new LotteryScheduleData
        {
            Id = minute + 1,
            LotteryId = LotteryId,
            Hour = (byte)(minute / MinutesPerHour),
            Minute = (byte)(minute % MinutesPerHour),
        });

    private static void Disable(GameServerSettings settings, string feature) =>
        typeof(FeatureSettings).GetProperty(feature)!.SetValue(settings.Features, false);

    private static (UserSession Session, List<Packet> Sent) Online(ServiceProvider provider)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var sent = new List<Packet>();
        client.SendPacket(Arg.Do<Packet>(packet => sent.Add(packet)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var session = provider.GetRequiredService<SessionManager>().CreateSession(client, characterId: 7, accountId: 8);
        session.Name = "Tester";
        session.Hp = 100;
        return (session, sent);
    }

    private static Task Route(ServiceProvider provider, UserSession session, GameOpcodes opcode, byte[] request)
    {
        var packet = new Packet(opcode);
        packet.WriteBytes(request);
        return provider.GetRequiredService<IInGameOpcodeRouter>().Resolve(opcode)!(session.Client, packet);
    }

    [Fact]
    public void TheShippedSettingsGiveEachClassItsOwnAttackStat()
    {
        var attackStats = ShippedSettings().PlayStyles.AttackStats;

        attackStats.Should().BeEquivalentTo(new Dictionary<CatalogClass, AttackStat>
        {
            [CatalogClass.Warrior] = AttackStat.Strength,
            [CatalogClass.Rogue] = AttackStat.Dexterity,
            [CatalogClass.Mage] = AttackStat.Magic,
            [CatalogClass.Priest] = AttackStat.Intelligence,
        });
    }

    private static GameServerSettings ShippedSettings([CallerFilePath] string source = "")
    {
        var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "LibreKO.Game", "appsettings.json"));
        var configuration = new ConfigurationBuilder().AddJsonFile(path).Build();
        var settings = new GameServerSettings();
        configuration.GetSection(GameServerSettings.SectionName).Bind(settings);
        return settings;
    }
}
