using FluentAssertions;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class DurationExpiryAudienceTests : GameTestBase
{
    private const int SkillId = 490_100;
    private const byte Zone = 21;
    private const float X = 100f;

    [Fact]
    public async Task AnExpiredBuffIsOnlyReportedToItsOwner()
    {
        using var provider = CreateProvider(_ => { });
        var sessions = provider.GetRequiredService<SessionManager>();
        var owner = Join(sessions, 1);
        var bystander = Join(sessions, 2);
        owner.ActiveBuffs[SkillId] = new ActiveBuff { MagicId = SkillId, ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks };

        await provider.GetRequiredService<IMagicStatusEffectService>().CancelAsync(owner, SkillId);

        await owner.Client.Received().SendPacket(
            Arg.Is<Packet>(packet => IsExpiry(packet)), Arg.Any<CancellationToken>());
        await bystander.Client.DidNotReceive().SendPacket(
            Arg.Is<Packet>(packet => IsExpiry(packet)), Arg.Any<CancellationToken>());
    }

    private static bool IsExpiry(Packet packet) =>
        packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS
        && packet.GetBytes()[1] == (byte)MagicProcessOpcode.DurationExpired;

    private static UserSession Join(SessionManager sessions, int characterId)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var session = sessions.CreateSession(client, characterId, characterId);
        session.ZoneId = Zone;
        session.X = X + characterId;
        session.Z = X;
        sessions.Regions.AddToRegion(session);
        return session;
    }
}
