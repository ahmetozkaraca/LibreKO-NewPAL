using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class AreaMeleeTests : GameTestBase
{
    private const int Sweep = 105515;
    private const short SweepDamage = 100;
    private const short FullRate = 100;
    private const int FullHp = 1000;
    private const float CentreX = 48.5f;
    private const float CentreZ = 48.5f;
    private const float EarlierCellX = 47.5f;
    private const float LaterCellX = 49.5f;

    [Fact]
    public async Task APlayerWhoCrossesIntoALaterCellMidSweepIsStruckOnlyOnce()
    {
        using var provider = CreateProvider(
            _ => { },
            gameData => gameData.MagicType1Table.Returns(new Dictionary<int, MagicType1Data>
            {
                [Sweep] = new() { Id = Sweep, HitRate = FullRate, AddDamage = SweepDamage },
            }),
            settings => settings.PlayStyles.DividesTrueDamageAgainstPlayers = false);
        var sessions = provider.GetRequiredService<SessionManager>();
        var caster = Player(sessions, 1, AccountNation.Karus, CentreX, CentreZ, _ => { });
        UserSession? victim = null;
        victim = Player(sessions, 2, AccountNation.ElMorad, EarlierCellX, EarlierCellX, _ =>
        {
            if (victim!.X == LaterCellX)
                return;

            victim.X = LaterCellX;
            victim.Z = LaterCellX;
            sessions.Regions.UpdateRegion(victim);
        });

        await provider.GetRequiredService<MagicMeleeService>().ExecuteAsync(
            caster, new MagicData { Id = Sweep }, Sweep, MagicTargetingService.AreaTargetId,
            new int[MagicProcessPacketWriter.PayloadSlotCount], MagicCharge.Prepaid);

        victim.RegionX.Should().Be(caster.RegionX, "the victim really moved into a cell the sweep had not walked yet");
        victim.Hp.Should().Be(FullHp - SweepDamage);
    }

    private static UserSession Player(
        SessionManager sessions, int characterId, AccountNation nation, float x, float z, Action<Packet> onPacket)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Do(onPacket), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        var session = sessions.CreateSession(client, characterId, characterId);
        session.Nation = nation;
        session.ZoneId = BattleZoneManager.ZONE_CHAOS_DUNGEON;
        session.X = x;
        session.Z = z;
        session.MaxHp = FullHp;
        session.Hp = FullHp;
        sessions.Regions.AddToRegion(session);
        return session;
    }
}
