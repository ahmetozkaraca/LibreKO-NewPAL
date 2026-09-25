using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class MagicAreaStatusTests : GameTestBase
{
    private const int StaticNova = 109760;
    private const int FrostNova = 109660;
    private const int AreaGuard = 111620;
    private const int ShockStun = 106820;
    private const int SelfGuard = 101007;
    private const byte NovaRadius = 15;
    private const short StunSeconds = 3;
    private const short SlowSeconds = 12;
    private const short SlowedSpeed = 30;
    private const short GuardPct = 110;
    private const short NeutralPercent = 100;
    private const byte FullSpeed = 100;
    private const short MageClass = 110;
    private const int PayloadSlots = 7;
    private const int CentreXSlot = 0;
    private const int CentreZSlot = 2;
    private const byte MageLevel = 60;
    private const short Vitals = 500;
    private const int CrowdSize = 5;
    private const float CasterX = 100f;
    private const float CasterZ = 100f;
    private const float Inside = 5f;
    private const float Outside = 30f;
    private const byte RonarkLand = BattleZoneManager.ZONE_RONARK_LAND;
    private const byte Moradon = BattleZoneManager.ZONE_MORADON;

    private int _nextId = 9600;

    [Fact]
    public async Task AnAreaStunLandsOnEnemiesInsideTheRadiusButNeverOnItsCaster()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var enemy = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX + Inside, CasterZ);
        var ally = Player(provider, AccountNation.Karus, RonarkLand, CasterX - Inside, CasterZ);
        var distant = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX + Outside, CasterZ);

        await CastNova(provider, caster, StaticNova);

        enemy.ActiveBuffs.Should().ContainKey(StaticNova);
        enemy.IsStunned.Should().BeTrue();
        enemy.CanUseSkills.Should().BeFalse();
        caster.ActiveBuffs.Should().NotContainKey(StaticNova, "a hostile nova never turns on the mage who cast it");
        caster.IsStunned.Should().BeFalse();
        caster.CanUseSkills.Should().BeTrue();
        ally.ActiveBuffs.Should().NotContainKey(StaticNova);
        distant.ActiveBuffs.Should().NotContainKey(StaticNova, "the stun reaches only as far as its radius");
    }

    [Fact]
    public async Task AnAreaSlowLandsOnEnemiesInsideTheRadiusButNeverOnItsCaster()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var enemy = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX, CasterZ + Inside);
        var ally = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ - Inside);
        var distant = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX, CasterZ + Outside);

        await CastNova(provider, caster, FrostNova);

        enemy.ActiveBuffs.Should().ContainKey(FrostNova);
        enemy.SpeedAmount.Should().BeLessThan(FullSpeed);
        caster.ActiveBuffs.Should().NotContainKey(FrostNova);
        caster.SpeedAmount.Should().Be(FullSpeed);
        ally.ActiveBuffs.Should().NotContainKey(FrostNova);
        distant.ActiveBuffs.Should().NotContainKey(FrostNova);
    }

    [Fact]
    public async Task AnAreaSpellCentresOnThePointItWasCastAt()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var nearCaster = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX + Inside, CasterZ);
        var nearPoint = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX - Outside, CasterZ);
        var data = new int[PayloadSlots];
        data[CentreXSlot] = (int)(CasterX - Outside);
        data[CentreZSlot] = (int)CasterZ;

        await Status(provider).ExecuteAsync(
            caster, Nova(StaticNova), MagicSkillType.Buff, StaticNova, MagicTargetingService.AreaTargetId, data,
            MagicCharge.Prepaid);

        nearPoint.ActiveBuffs.Should().ContainKey(StaticNova);
        nearCaster.ActiveBuffs.Should().NotContainKey(StaticNova);
    }

    [Fact]
    public async Task AFriendlyAreaBuffReachesAlliesInsideTheRadiusAndNotEnemies()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var ally = Player(provider, AccountNation.Karus, RonarkLand, CasterX + Inside, CasterZ);
        var enemy = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX - Inside, CasterZ);
        var distantAlly = Player(provider, AccountNation.Karus, RonarkLand, CasterX + Outside, CasterZ);

        await CastAreaGuard(provider, caster);

        caster.ActiveBuffs.Should().ContainKey(AreaGuard);
        ally.ActiveBuffs.Should().ContainKey(AreaGuard);
        ally.ActiveBuffs[AreaGuard].BonusAcPct.Should().Be(GuardPct);
        enemy.ActiveBuffs.Should().NotContainKey(AreaGuard);
        distantAlly.ActiveBuffs.Should().NotContainKey(AreaGuard);
    }

    [Fact]
    public async Task AnImmuneOrWardedEnemyIsSkippedWhileTheOthersAreStunned()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var immune = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX + Inside, CasterZ);
        immune.CrowdControlImmuneUntil[BuffType.Stun] = DateTime.UtcNow.AddMinutes(1).Ticks;
        var warded = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX - Inside, CasterZ);
        warded.BlockCurses = true;
        var exposed = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX, CasterZ + Inside);
        var payments = 0;

        await Status(provider).ExecuteAsync(
            caster, Nova(StaticNova, primary: MagicSkillType.Buff), MagicSkillType.Buff, StaticNova,
            MagicTargetingService.AreaTargetId, new int[PayloadSlots],
            MagicCharge.Deferred(() => Task.FromResult(++payments > 0)));

        exposed.IsStunned.Should().BeTrue();
        immune.ActiveBuffs.Should().NotContainKey(StaticNova);
        warded.ActiveBuffs.Should().NotContainKey(StaticNova);
        payments.Should().Be(1, "one cast is paid for once however many it reaches");
    }

    [Fact]
    public async Task AnAllyAlreadyHoldingTheBuffIsSkippedWhileTheOthersAreBuffed()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var holder = Player(provider, AccountNation.Karus, RonarkLand, CasterX + Inside, CasterZ);
        holder.ActiveBuffs[SelfGuard] = new ActiveBuff
        {
            MagicId = SelfGuard,
            CasterId = holder.CharacterId,
            BuffType = BuffType.Ac,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };
        var ally = Player(provider, AccountNation.Karus, RonarkLand, CasterX - Inside, CasterZ);

        await CastAreaGuard(provider, caster);

        ally.ActiveBuffs.Should().ContainKey(AreaGuard);
        holder.ActiveBuffs.Keys.Should().Equal(SelfGuard);
    }

    [Fact]
    public async Task AnAreaCastThatReachesNobodyStillAnswersTheCaster()
    {
        using var provider = Provider();
        var sent = new List<Packet>();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ, sent);

        await Status(provider).ExecuteAsync(
            caster, Nova(StaticNova, primary: MagicSkillType.Buff), MagicSkillType.Buff, StaticNova,
            MagicTargetingService.AreaTargetId, new int[PayloadSlots], MagicCharge.Prepaid);

        caster.ActiveBuffs.Should().BeEmpty();
        MagicReplies(sent).Should().Contain(MagicProcessOpcode.Effecting).And.NotContain(MagicProcessOpcode.Fail);
    }

    [Fact]
    public async Task ATargetedStunStillLandsOnlyOnItsTarget()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var enemy = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX + Inside, CasterZ);
        var bystander = Player(provider, AccountNation.ElMorad, RonarkLand, CasterX - Inside, CasterZ);
        Buffs(provider)[ShockStun] = StunRow(ShockStun);

        await Status(provider).ExecuteAsync(
            caster, new MagicData { Id = ShockStun, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Enemy },
            MagicSkillType.Buff, ShockStun, enemy.CharacterId, new int[PayloadSlots], MagicCharge.Prepaid);

        enemy.IsStunned.Should().BeTrue();
        caster.ActiveBuffs.Should().BeEmpty();
        bystander.ActiveBuffs.Should().BeEmpty();
    }

    [Fact]
    public async Task ASelfBuffCastAtTheAreaStillLandsOnItsCaster()
    {
        using var provider = Provider();
        var caster = Player(provider, AccountNation.Karus, RonarkLand, CasterX, CasterZ);
        var ally = Player(provider, AccountNation.Karus, RonarkLand, CasterX + Inside, CasterZ);
        Buffs(provider)[SelfGuard] = new MagicType4Data
        {
            Id = SelfGuard, BuffType = (byte)BuffType.Ac, AcPct = GuardPct, Duration = SlowSeconds, Radius = NovaRadius,
        };

        await Status(provider).ExecuteAsync(
            caster, new MagicData { Id = SelfGuard, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Self },
            MagicSkillType.Buff, SelfGuard, MagicTargetingService.AreaTargetId, new int[PayloadSlots], MagicCharge.Prepaid);

        caster.ActiveBuffs.Should().ContainKey(SelfGuard);
        ally.ActiveBuffs.Should().BeEmpty();
    }

    [Fact]
    public async Task ACrowdOfOneNationCastingStunsOutsideAPvpZoneStunsNobody()
    {
        using var provider = Provider();
        var crowd = Enumerable.Range(0, CrowdSize)
            .Select(index => Player(provider, AccountNation.Karus, Moradon, CasterX + index, CasterZ))
            .ToList();

        foreach (var mage in crowd)
            await CastNova(provider, mage, StaticNova);

        crowd.Should().OnlyContain(mage => !mage.IsStunned && mage.CanUseSkills && !mage.ActiveBuffs.ContainsKey(StaticNova));
    }

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetCoefficient(Arg.Any<short>()).Returns(call => CreateBasicCoefficient(call.Arg<short>()));
                gameData.GetMagic(Arg.Any<int>()).Returns(call => new MagicData { Id = call.Arg<int>() });
                gameData.MagicType3Table.Returns(new Dictionary<int, MagicType3Data>
                {
                    [StaticNova] = new() { Id = StaticNova, Radius = NovaRadius },
                    [FrostNova] = new() { Id = FrostNova, Radius = NovaRadius },
                });
                gameData.MagicType4Table.Returns(new Dictionary<int, MagicType4Data>
                {
                    [StaticNova] = StunRow(StaticNova),
                    [FrostNova] = new()
                    {
                        Id = FrostNova, BuffType = (byte)BuffType.Speed2, Radius = NovaRadius, Duration = SlowSeconds,
                        Speed = SlowedSpeed, AttackSpeed = NeutralPercent, Attack = NeutralPercent, AcPct = NeutralPercent,
                    },
                    [AreaGuard] = new()
                    {
                        Id = AreaGuard, BuffType = (byte)BuffType.Ac, Radius = NovaRadius, Duration = SlowSeconds, AcPct = GuardPct,
                    },
                });
            });
        return provider;
    }

    private static MagicType4Data StunRow(int skillId) => new()
    {
        Id = skillId, BuffType = (byte)BuffType.Stun, Radius = NovaRadius, Duration = StunSeconds,
        Speed = NeutralPercent, AttackSpeed = NeutralPercent, Attack = NeutralPercent,
    };

    private static Dictionary<int, MagicType4Data> Buffs(ServiceProvider provider) =>
        (Dictionary<int, MagicType4Data>)provider.GetRequiredService<IGameDataService>().MagicType4Table;

    private static MagicData Nova(int skillId, MagicSkillType primary = MagicSkillType.OverTime) => new()
    {
        Id = skillId,
        Type1 = (byte)primary,
        Type2 = primary == MagicSkillType.Buff ? (byte)MagicSkillType.None : (byte)MagicSkillType.Buff,
        Moral = (byte)SkillMoral.AreaEnemy,
    };

    private static Task CastNova(ServiceProvider provider, UserSession caster, int skillId) =>
        provider.GetRequiredService<IMagicExecutionService>().ExecuteAsync(
            caster, Nova(skillId), skillId, MagicTargetingService.AreaTargetId, new int[PayloadSlots], MagicCharge.Prepaid);

    private static Task CastAreaGuard(ServiceProvider provider, UserSession caster) =>
        Status(provider).ExecuteAsync(
            caster, new MagicData { Id = AreaGuard, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.AreaFriend },
            MagicSkillType.Buff, AreaGuard, MagicTargetingService.AreaTargetId, new int[PayloadSlots], MagicCharge.Prepaid);

    private static IMagicStatusEffectService Status(ServiceProvider provider) =>
        provider.GetRequiredService<IMagicStatusEffectService>();

    private static List<MagicProcessOpcode> MagicReplies(List<Packet> sent) =>
        sent.Where(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MAGIC_PROCESS)
            .Select(packet =>
            {
                packet.ResetOffset();
                return (MagicProcessOpcode)packet.ReadByte();
            })
            .ToList();

    private UserSession Player(
        ServiceProvider provider, AccountNation nation, byte zoneId, float x, float z, List<Packet>? sent = null)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        client.SendPacket(Arg.Do<Packet>(packet => sent?.Add(packet)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var sessionManager = provider.GetRequiredService<SessionManager>();
        var id = _nextId++;
        var player = sessionManager.CreateSession(client, characterId: id, accountId: id);
        player.Name = $"Mage{id}";
        player.Class = MageClass;
        player.Level = MageLevel;
        player.Nation = nation;
        player.ZoneId = zoneId;
        player.X = x;
        player.Z = z;
        player.Hp = Vitals;
        player.MaxHp = Vitals;
        player.Mp = Vitals;
        player.MaxMp = Vitals;
        sessionManager.Regions.AddToRegion(player);
        return player;
    }
}
