using FluentAssertions;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class ZoneDeathNoticeTests : GameTestBase
{
    private const byte Zone = 21;

    [Fact]
    public async Task WithoutALimitEveryDeathIsAnnouncedToTheWholeZone()
    {
        var clock = new ManualClock();
        using var provider = Provider(clock, perSecond: 0f);
        var (killer, victim, bystander) = Players(provider);
        var notices = provider.GetRequiredService<ICombatNotificationService>();

        await notices.SendDeathNoticeAsync(killer, victim);
        await notices.SendDeathNoticeAsync(killer, victim);

        await bystander.Client.Received(2).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ABurstOfDeathsOnlyReachesTheWholeZoneAtTheConfiguredRate()
    {
        var clock = new ManualClock();
        using var provider = Provider(clock, perSecond: 1f);
        var (killer, victim, bystander) = Players(provider);
        var notices = provider.GetRequiredService<ICombatNotificationService>();

        await notices.SendDeathNoticeAsync(killer, victim);
        await notices.SendDeathNoticeAsync(killer, victim);
        await notices.SendDeathNoticeAsync(killer, victim);

        await bystander.Client.Received(1).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());
        await killer.Client.Received(3).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());
        await victim.Client.Received(3).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());

        clock.Advance(TimeSpan.FromSeconds(1));
        await notices.SendDeathNoticeAsync(killer, victim);

        await bystander.Client.Received(2).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APartyMemberOfTheVictimAlwaysHearsOfTheDeath()
    {
        var clock = new ManualClock();
        using var provider = Provider(clock, perSecond: 1f);
        var (killer, victim, bystander) = Players(provider);
        victim.PartyIndex = 2;
        bystander.PartyIndex = 2;
        var notices = provider.GetRequiredService<ICombatNotificationService>();

        await notices.SendDeathNoticeAsync(killer, victim);
        await notices.SendDeathNoticeAsync(killer, victim);

        await bystander.Client.Received(2).SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>());
    }

    private static ServiceProvider Provider(ManualClock clock, float perSecond) => CreateProvider(
        _ => { },
        configureSettings: settings =>
        {
            settings.Interest.ZoneDeathNoticesPerSecond = perSecond;
            settings.Interest.ZoneDeathNoticeBurst = 1;
        },
        configureServices: services => services.AddSingleton<TimeProvider>(clock));

    private static (UserSession Killer, UserSession Victim, UserSession Bystander) Players(ServiceProvider provider)
    {
        var sessions = provider.GetRequiredService<SessionManager>();
        return (Join(sessions, 1, AccountNation.Karus), Join(sessions, 2, AccountNation.ElMorad), Join(sessions, 3, AccountNation.Karus));
    }

    private static UserSession Join(SessionManager sessions, int characterId, AccountNation nation)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var session = sessions.CreateSession(client, characterId, characterId);
        session.Name = $"Player{characterId}";
        session.Nation = nation;
        session.ZoneId = Zone;
        return session;
    }
}
