using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class TempleEventAuthorityTests : GameTestBase
{
    private const byte Moradon = (byte)ZoneId.Moradon;
    private const byte TempleEventJoin = 8;
    private const byte TempleEventDisband = 9;
    private const byte Refused = 0;
    private const byte Accepted = 1;
    private const int SubOpcodeByte = 1;
    private const int ResultByte = 2;
    private const int JoinWindowSeconds = 60;
    private const int ElapsedJoinSeconds = 20;
    private const int StockMoveHz = 10;
    private const int StockHeadingHz = 10;
    private const int GenieAttacksPerSecond = 2;
    private const int GenieSkillsPerSecond = 5;
    private const int GenieRunSeconds = 30;
    private const int KarusId = 4001;
    private const int ElmoradId = 4002;

    [Fact]
    public async Task ADeadPlayerAskingToJoinATempleEventIsToldNo()
    {
        var clock = new ManualClock();
        using var provider = CreateTempleProvider(clock);
        var (session, client, sent) = CreatePlayer(provider, KarusId, AccountNation.Karus);
        session.Hp = 0;

        await provider.GetRequiredService<IEventSystemsPacketCoordinator>().HandleEventAsync(client, EventRequest(TempleEventJoin));

        sent.Select(packet => packet.GetBytes())
            .Should().ContainSingle(bytes => bytes[SubOpcodeByte] == TempleEventJoin)
            .Which[ResultByte].Should().Be(Refused);
    }

    [Fact]
    public async Task ADeadPlayerCanStillWithdrawTheirRegistration()
    {
        var clock = new ManualClock();
        using var provider = CreateTempleProvider(clock);
        var scheduler = provider.GetRequiredService<EventSchedulerService>();
        var (session, client, sent) = CreatePlayer(provider, KarusId, AccountNation.Karus);
        await scheduler.CallTempleEventAsync(TempleEvent.Chaos, JoinWindowSeconds);
        scheduler.TryJoinTempleEvent(session).Should().BeTrue();
        session.Hp = 0;

        await provider.GetRequiredService<IEventSystemsPacketCoordinator>().HandleEventAsync(client, EventRequest(TempleEventDisband));

        sent.Select(packet => packet.GetBytes())
            .Should().ContainSingle(bytes => bytes[SubOpcodeByte] == TempleEventDisband)
            .Which[ResultByte].Should().Be(Accepted);
        session.ZoneId.Should().Be(Moradon);
        scheduler.TryJoinTempleEvent(session).Should().BeTrue();
    }

    [Fact]
    public async Task TheJoinWindowCountsDownOnTheServerClock()
    {
        var clock = new ManualClock();
        using var provider = CreateTempleProvider(clock);
        var scheduler = provider.GetRequiredService<EventSchedulerService>();

        await scheduler.CallTempleEventAsync(TempleEvent.Chaos, JoinWindowSeconds);
        clock.Advance(TimeSpan.FromSeconds(ElapsedJoinSeconds));

        scheduler.TempleRemainingJoinSeconds.Should().Be(JoinWindowSeconds - ElapsedJoinSeconds);
    }

    [Fact]
    public async Task LeavingBorderDefenseWarThroughTheEventWindowDropsTheFragmentAndEndsAnEmptiedSide()
    {
        var clock = new ManualClock();
        using var provider = CreateTempleProvider(clock);
        var war = (BorderDefenseWarService)provider.GetRequiredService<IBorderDefenseWarService>();
        var zones = provider.GetRequiredService<IZoneTransitionService>();
        var (karus, karusClient, _) = CreatePlayer(provider, KarusId, AccountNation.Karus);
        var (elmorad, _, _) = CreatePlayer(provider, ElmoradId, AccountNation.ElMorad);

        await war.StartMatchesAsync([KarusId, ElmoradId], TempleEventRules.BorderDefenseWarDurationSeconds);
        await zones.CompleteArrivalAsync(karus);
        await zones.CompleteArrivalAsync(elmorad);
        var match = war.GetMatch(karus.Room)!;
        match.AltarCarrierCharacterId = karus.CharacterId;

        await provider.GetRequiredService<IEventSystemsPacketCoordinator>().HandleEventAsync(karusClient, EventRequest(TempleEventDisband));

        karus.ZoneId.Should().Be(Moradon);
        match.AltarCarrierCharacterId.Should().BeNull();
        match.AltarRespawnAtUtc.Should().NotBeNull();
        match.IsFinishing.Should().BeTrue();
        match.WinnerNation.Should().Be(AccountNation.ElMorad);
    }

    [Fact]
    public async Task AFragmentCarrierWhoDiesWithoutAnEnemyKillerIsReportedToTheWar()
    {
        var clock = new ManualClock();
        var war = Substitute.For<IBorderDefenseWarService>();
        using var provider = CreateTempleProvider(clock, services => services.AddSingleton(war));
        var (victim, _, _) = CreatePlayer(provider, KarusId, AccountNation.Karus);
        victim.ZoneId = BorderDefenseWarService.BdwZoneId;

        await provider.GetRequiredService<ICombatRewardService>().AwardPlayerKillAsync(victim, null);

        await war.Received(1).OnPlayerKilledAsync(victim, null);
    }

    [Fact]
    public void TheStockGenieStreamIsNeverRateLimited()
    {
        var clock = new ManualClock();
        using var provider = CreateTempleProvider(clock);
        var (_, client, _) = CreatePlayer(provider, KarusId, AccountNation.Karus);
        var guard = provider.GetRequiredService<IPacketGuard>();
        var perSecond = StockMoveHz + StockHeadingHz + GenieAttacksPerSecond + GenieSkillsPerSecond;

        for (var second = 0; second < GenieRunSeconds; second++)
        {
            for (var packet = 0; packet < perSecond; packet++)
            {
                guard.Admit(client, GameOpcodes.GS_GENIE_SYSTEM).Should().BeTrue();
                clock.Advance(TimeSpan.FromSeconds(1.0 / perSecond));
            }
        }

        provider.GetRequiredService<IViolationMonitor>().ScoreOf(client.Id).Should().Be(0);
    }

    private static ServiceProvider CreateTempleProvider(ManualClock clock, Action<IServiceCollection>? configure = null)
        => CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.NpcPositions.Returns(new List<NpcPosData>());
                gameData.TempleEventSchedules.Returns(new List<TempleEventScheduleData>());
                gameData.TempleEventRewards.Returns(new List<TempleEventRewardData>());
                gameData.GetStartPosition(Arg.Any<short>()).Returns((StartPositionData?)null);
            },
            configureServices: services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                configure?.Invoke(services);
            });

    private static Packet EventRequest(byte subOpcode)
    {
        var packet = new Packet(GameOpcodes.GS_EVENT);
        packet.WriteByte(subOpcode);
        packet.ResetOffset();
        return packet;
    }

    private static (UserSession Session, IClient Client, List<Packet> Sent) CreatePlayer(
        ServiceProvider provider, int characterId, AccountNation nation)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.CharacterId.Returns(characterId);
        var sent = new List<Packet>();
        client.SendPacket(Arg.Do<Packet>(packet => sent.Add(packet)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var session = sessionManager.CreateSession(client, characterId, characterId + 1);
        session.Name = $"Contender{characterId}";
        session.Nation = nation;
        session.Level = TempleEventRules.BorderDefenseWarDefaultMinLevel;
        session.ZoneId = Moradon;
        session.X = 100;
        session.Z = 100;
        session.MaxHp = 100;
        session.Hp = 100;
        sessionManager.Regions.AddToRegion(session);
        return (session, client, sent);
    }
}
