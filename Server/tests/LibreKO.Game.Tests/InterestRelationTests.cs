using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class InterestRelationTests : GameTestBase
{
    private const byte Zone = 21;
    private const byte PollEcho = 1;
    private const float Z = 100f;

    [Fact]
    public async Task PollingATargetsHealthMakesItTheViewersTarget()
    {
        using var provider = CreateProvider(_ => { });
        var sessions = provider.GetRequiredService<SessionManager>();
        var viewer = Join(sessions, 1, 100f);
        var target = Join(sessions, 2, 110f);
        var policy = provider.GetRequiredService<InterestPolicy>();

        await provider.GetRequiredService<ICombatPacketCoordinator>().HandleTargetHpAsync(viewer.Client, TargetHpRequest(target.CharacterId));

        policy.IsFullRate(viewer, target, policy.Now).Should().BeTrue();
        policy.IsFullRate(target, viewer, policy.Now).Should().BeTrue("the target is being watched by the viewer");
    }

    [Fact]
    public async Task PollingAnUnknownIdRemembersNothing()
    {
        using var provider = CreateProvider(_ => { });
        var sessions = provider.GetRequiredService<SessionManager>();
        var viewer = Join(sessions, 1, 100f);
        var bystander = Join(sessions, 2, 110f);
        var policy = provider.GetRequiredService<InterestPolicy>();

        await provider.GetRequiredService<ICombatPacketCoordinator>().HandleTargetHpAsync(viewer.Client, TargetHpRequest(bystander.CharacterId + 1));

        viewer.Interest.Targets(bystander.CharacterId + 1, since: 0).Should().BeFalse();
    }

    [Fact]
    public async Task APlayerHitMakesTheAttackerFullRateForTheVictim()
    {
        using var provider = CreateProvider(_ => { });
        var sessions = provider.GetRequiredService<SessionManager>();
        var attacker = Join(sessions, 1, 100f);
        var victim = Join(sessions, 2, 110f);
        var policy = provider.GetRequiredService<InterestPolicy>();

        await provider.GetRequiredService<ICombatNotificationService>().SendPlayerTargetHpAsync(attacker, victim, damage: 5);

        policy.IsFullRate(victim, attacker, policy.Now).Should().BeTrue();
        policy.AlwaysShows(victim, attacker, policy.Now).Should().BeTrue();
    }

    private static Packet TargetHpRequest(int targetId)
    {
        var packet = new Packet(GameOpcodes.GS_TARGET_HP);
        packet.WriteInt(targetId);
        packet.WriteByte(PollEcho);
        packet.ResetOffset();
        return packet;
    }

    private static UserSession Join(SessionManager sessions, int characterId, float x)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Any<Packet>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        var session = sessions.CreateSession(client, characterId, characterId);
        session.ZoneId = Zone;
        session.X = x;
        session.Z = Z;
        session.Hp = InterestWorld.FullHp;
        session.MaxHp = InterestWorld.FullHp;
        sessions.Regions.AddToRegion(session);
        return session;
    }
}
