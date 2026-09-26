using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class TownNpcTests : EconomyTestBase
{
    private const short WoundedHp = 10;
    private const short FullMp = 80;
    private const short DrainedMp = 5;

    [Fact]
    public async Task AHealerRestoresHealthAndMana()
    {
        using var provider = HealerProvider(isMonster: false);
        var player = Wounded(provider, 9601, out var sent);

        await Talk(provider, player, Npc(provider, NpcData.TypeHealer));

        player.Hp.Should().Be(FullHp);
        player.Mp.Should().Be(FullMp);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_HP_CHANGE);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MSP_CHANGE);
    }

    [Fact]
    public async Task AMonsterHealerDoesNotServePlayers()
    {
        using var provider = HealerProvider(isMonster: true);
        var player = Wounded(provider, 9602, out _);

        await Talk(provider, player, Npc(provider, NpcData.TypeHealer));

        player.Hp.Should().Be(WoundedHp);
        player.Mp.Should().Be(DrainedMp);
    }

    [Fact]
    public async Task ANoticeBoardOpensTheDailyQuests()
    {
        using var provider = CreateProvider(_ => { }, gameData =>
            gameData.GetNpc(Arg.Any<int>(), Arg.Any<bool>()).Returns(new NpcData { NpcType = NpcData.TypeQuestBoard }));
        var player = Player(provider, 9603, out var sent);

        await Talk(provider, player, Npc(provider, NpcData.TypeQuestBoard));

        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_DAILY_QUEST);
    }

    private ServiceProvider HealerProvider(bool isMonster) => CreateProvider(_ => { }, gameData =>
        gameData.GetNpc(Arg.Any<int>(), Arg.Any<bool>())
            .Returns(new NpcData { NpcType = NpcData.TypeHealer, IsMonster = isMonster }));

    private static UserSession Wounded(ServiceProvider provider, int characterId, out List<Packet> sent)
    {
        var player = Player(provider, characterId, out sent);
        player.Hp = WoundedHp;
        player.MaxMp = FullMp;
        player.Mp = DrainedMp;
        return player;
    }

    private static Task Talk(ServiceProvider provider, UserSession player, NpcInstance npc)
    {
        var packet = new Packet(GameOpcodes.GS_NPC_EVENT);
        packet.WriteByte(0);
        packet.WriteInt(npc.UniqueId);
        return provider.GetRequiredService<IQuestNpcInteractionService>().HandleNpcEventAsync(player.Client, packet);
    }
}
