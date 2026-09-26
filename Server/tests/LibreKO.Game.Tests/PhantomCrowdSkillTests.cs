using System.Collections.Concurrent;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Infrastructure.Persistence.Seed.Entities;
using LibreKO.Game.Configuration;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public class PhantomCrowdSkillTests : GameTestBase
{
    private const int AnchorId = 42;
    private const int StrangerId = 43;
    private const int FirstPhantom = 9000;
    private const byte Moradon = 21;
    private const byte RonarkLand = BattleZoneManager.ZONE_RONARK_LAND;
    private const float AnchorX = 400f;
    private const float AnchorZ = 300f;
    private const float TightRadius = 5f;
    private const short AnchorHp = 1500;
    private const short AnchorMp = 800;
    private const short MageMaster = 110;
    private const short ElMoradMageMaster = 210;
    private const byte KarusSmall = 3;
    private const byte ElmoradWoman = 13;
    private const double Tick = 0.1;
    private const byte NoWeaponNeeded = MagicWeaponRequirement.NoWeaponNeeded;
    private const int SelfBuff = 110610;
    private const int FireNova = 110560;
    private const int FireBolt = 110515;
    private const int KindledEarth = 109533;
    private const int Wildfire = 109545;
    private const int SkyCinders = 110571;
    private const int Whiteout = 109645;
    private const int RimeBurst = 109660;
    private const int HealingDraught = 490011;
    private const int ShippedNovas = 7;

    private static readonly IReadOnlyDictionary<int, MagicData> SeedMagic =
        new MagicSeed().GetSeedData().ToDictionary(skill => skill.Id);

    private sealed record MagicRequest(MagicProcessOpcode Opcode, int SkillId, int CasterId, int TargetId);

    private sealed class Rig(ServiceProvider provider, ManualClock clock, ConcurrentQueue<MagicRequest> requests, UserSession anchor)
        : IDisposable
    {
        public ManualClock Clock { get; } = clock;
        public UserSession Anchor { get; } = anchor;
        public PhantomCrowd Crowd => provider.GetRequiredService<PhantomCrowd>();
        public PhantomCrowdCommands Commands => provider.GetRequiredService<PhantomCrowdCommands>();
        public SessionManager Sessions => provider.GetRequiredService<SessionManager>();
        public IReadOnlyList<UserSession> Phantoms => Sessions.GetAll().Where(PhantomCrowd.IsPhantom).OrderBy(p => p.CharacterId).ToList();

        public List<MagicRequest> Take(MagicProcessOpcode opcode)
        {
            List<MagicRequest> taken = [];
            while (requests.TryDequeue(out var request))
                if (request.Opcode == opcode)
                    taken.Add(request);
            return taken;
        }

        public async Task TickAsync(double seconds = Tick)
        {
            Clock.Advance(TimeSpan.FromSeconds(seconds));
            await Crowd.TickAsync(Tick, CancellationToken.None);
        }

        public Task<IReadOnlyList<string>> RunAsync(string arg) => Commands.RunAsync(Anchor, arg);

        public void Dispose() => provider.Dispose();
    }

    private static Rig CreateRig(
        IReadOnlyDictionary<int, MagicData> magic, byte zone = Moradon, float radius = TightRadius, bool recordMagic = true)
    {
        var clock = new ManualClock();
        var requests = new ConcurrentQueue<MagicRequest>();
        var recorder = Substitute.For<IMagicPacketCoordinator>();
        recorder.HandleAsync(Arg.Any<IClient>(), Arg.Any<Packet>()).Returns(call =>
        {
            var packet = call.Arg<Packet>();
            var opcode = (MagicProcessOpcode)packet.ReadByte();
            var skillId = packet.ReadInt();
            var casterId = packet.ReadInt();
            requests.Enqueue(new MagicRequest(opcode, skillId, casterId, packet.ReadInt()));
            return Task.CompletedTask;
        });
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.MagicTable.Returns(magic);
                gameData.GetMagic(Arg.Any<int>()).Returns(call => magic.GetValueOrDefault(call.Arg<int>()));
            },
            settings =>
            {
                settings.Phantoms.Enabled = true;
                settings.Phantoms.FirstId = FirstPhantom;
                settings.Phantoms.Radius = radius;
            },
            services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.AddSingleton(Substitute.For<IWorldMovementService>());
                if (recordMagic)
                    services.AddSingleton(recorder);
            });

        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var sessions = provider.GetRequiredService<SessionManager>();
        var anchor = sessions.CreateSession(client, AnchorId, AnchorId);
        anchor.Name = "Anchor";
        anchor.ZoneId = zone;
        anchor.X = AnchorX;
        anchor.Z = AnchorZ;
        anchor.Level = 60;
        anchor.Nation = AccountNation.Karus;
        anchor.Race = KarusSmall;
        anchor.Class = MageMaster;
        anchor.MaxHp = AnchorHp;
        anchor.Hp = AnchorHp;
        anchor.MaxMp = AnchorMp;
        sessions.Regions.AddToRegion(anchor);
        return new Rig(provider, clock, requests, anchor);
    }

    private static Dictionary<int, MagicData> TestMagic() => new[]
    {
        new MagicData
        {
            Id = SelfBuff, Type1 = (byte)MagicSkillType.Buff, Moral = (byte)SkillMoral.Self, TargetEffect = 1,
            ItemGroup = NoWeaponNeeded,
        },
        new MagicData
        {
            Id = FireNova, Type1 = (byte)MagicSkillType.OverTime, Moral = (byte)SkillMoral.AreaEnemy,
            TargetEffect = 2901, Range = 25, CastTime = 15, ReCastTime = 153, ItemGroup = NoWeaponNeeded,
        },
        new MagicData
        {
            Id = FireBolt, Type1 = (byte)MagicSkillType.OverTime, Moral = (byte)SkillMoral.Enemy, FlyingEffect = 191,
            TargetEffect = 101, Range = 25, ItemGroup = NoWeaponNeeded,
        },
    }.ToDictionary(skill => skill.Id);

    private static UserSession Stranger(Rig rig, AccountNation nation)
    {
        var client = Substitute.For<IClient>();
        client.Id.Returns(Guid.NewGuid());
        var stranger = rig.Sessions.CreateSession(client, StrangerId, StrangerId);
        stranger.Name = "Stranger";
        stranger.ZoneId = rig.Anchor.ZoneId;
        stranger.X = AnchorX + 1;
        stranger.Z = AnchorZ + 1;
        stranger.Nation = nation;
        stranger.Class = ElMoradMageMaster;
        stranger.MaxHp = AnchorHp;
        stranger.Hp = AnchorHp;
        rig.Sessions.Regions.AddToRegion(stranger);
        return stranger;
    }

    [Fact]
    public void EveryPresetFromTheMagicTableHoldsOnlyItemFreeSkillsWithAVisibleEffect()
    {
        foreach (var preset in Enum.GetValues<PhantomPreset>().Where(preset => preset != PhantomPreset.Auto))
        {
            var skills = PhantomSkills.Preset(preset, SeedMagic.Values, _ => true);

            skills.Should().NotBeEmpty($"the {preset} preset must give the crowd something to cast");
            skills.Should().OnlyContain(skill => skill.UseItem == 0 && (skill.FlyingEffect != 0 || skill.TargetEffect != 0));
            skills.Should().OnlyContain(skill => skill.Id < MagicSkillRequirement.ItemSkillFirstId);
        }

        PhantomSkills.Preset(PhantomPreset.Bolt, SeedMagic.Values, _ => true).Should().OnlyContain(skill => skill.FlyingEffect != 0);
        PhantomSkills.Preset(PhantomPreset.Melee, SeedMagic.Values, _ => true)
            .Should().OnlyContain(skill => skill.PrimaryType == MagicSkillType.Melee);
        PhantomSkills.Preset(PhantomPreset.All, SeedMagic.Values, _ => true).Select(skill => skill.Id).Should().NotContain(HealingDraught);
    }

    [Fact]
    public void TheNovaPresetHoldsTheMageNovasOfEveryElement()
    {
        var novas = PhantomSkills.Preset(PhantomPreset.Nova, SeedMagic.Values, _ => true);

        novas.Select(skill => skill.Id).Should().Contain(new[] { KindledEarth, Wildfire, SkyCinders, Whiteout, RimeBurst });
        novas.Should().HaveCount(ShippedNovas).And.OnlyContain(skill => ClassIdHelper.IsMage(MagicSkillRequirement.OwnerClassOf(skill))
            && ((SkillMoral)skill.Moral == SkillMoral.AreaEnemy || (SkillMoral)skill.Moral == SkillMoral.SelfArea));
        novas.Select(skill => skill.TargetEffect).Should().OnlyHaveUniqueItems("every area spell shows its own effect");
    }

    [Fact]
    public void TheMixedPresetSpansClassesWithDistinctEffects()
    {
        var mixed = PhantomSkills.Preset(PhantomPreset.Mixed, SeedMagic.Values, _ => true);

        mixed.Select(skill => (skill.FlyingEffect, skill.TargetEffect)).Should().OnlyHaveUniqueItems();
        mixed.Should().Contain(skill => PhantomSkills.IsNova(skill));
        mixed.Select(skill => ClassIdHelper.GroupOf(MagicSkillRequirement.OwnerClassOf(skill))).Distinct()
            .Should().HaveCountGreaterThanOrEqualTo(3);
    }

    [Fact]
    public void ClassesTheServerDisablesStayOutOfThePresets()
    {
        var all = PhantomSkills.Preset(PhantomPreset.All, SeedMagic.Values, classId => !ClassIdHelper.IsPortuKurian(classId));

        all.Should().NotContain(skill => ClassIdHelper.IsPortuKurian(MagicSkillRequirement.OwnerClassOf(skill)));
    }

    [Fact]
    public async Task TheSkillsCommandTakesPresetsAndIdsAndRefusesUnknownOnes()
    {
        using var rig = CreateRig(SeedMagic);

        await rig.RunAsync("skills nova");
        rig.Crowd.Rotation.Name.Should().Be("nova");
        rig.Crowd.Rotation.Skills.Should().OnlyContain(skill => PhantomSkills.IsNova(skill));

        await rig.RunAsync($"skills {KindledEarth},{Whiteout}");
        rig.Crowd.Rotation.Name.Should().Be(PhantomCrowd.CustomRotation);
        rig.Crowd.Rotation.Skills.Select(skill => skill.Id).Should().Equal(KindledEarth, Whiteout);

        var unknown = await rig.RunAsync("skills fireworks");
        var missing = await rig.RunAsync($"skills {KindledEarth},99");
        var scroll = await rig.RunAsync($"skills {HealingDraught}");

        unknown.Should().ContainSingle().Which.Should().Contain("fireworks");
        missing.Should().ContainSingle().Which.Should().Contain("99");
        scroll.Should().ContainSingle().Which.Should().Contain("not castable");
        rig.Crowd.Rotation.Skills.Select(skill => skill.Id).Should().Equal(KindledEarth, Whiteout);

        var described = await rig.RunAsync("skills");
        described.Should().HaveCount(3);
        described[2].Should().Contain($"nova {ShippedNovas}").And.Contain("mixed");
    }

    [Fact]
    public async Task RateSyncHoldWarAndStatusCommandsChangeTheCrowd()
    {
        using var rig = CreateRig(TestMagic());
        await rig.RunAsync("3");

        await rig.RunAsync("rate 0.01");
        rig.Crowd.CastSeconds.Should().Be(PhantomSettings.MinCastSeconds);
        await rig.RunAsync("rate 999");
        rig.Crowd.CastSeconds.Should().Be(PhantomSettings.MaxCastSeconds);
        (await rig.RunAsync("rate soon")).Single().Should().StartWith("Usage");
        rig.Crowd.CastSeconds.Should().Be(PhantomSettings.MaxCastSeconds);

        await rig.RunAsync("sync on");
        rig.Crowd.Synced.Should().BeTrue();
        await rig.RunAsync("hold");
        rig.Crowd.Holding.Should().BeTrue();
        await rig.RunAsync("go");
        rig.Crowd.Holding.Should().BeFalse();
        await rig.RunAsync("war on");
        rig.Crowd.AtWar.Should().BeTrue();
        (await rig.RunAsync("sync maybe")).Single().Should().StartWith("Usage");

        var status = await rig.RunAsync("status");
        status.Should().ContainSingle().Which.Should().Contain("3 active");
    }

    [Fact]
    public async Task AWaveMakesEveryPhantomCastInTheSameTickEvenWhileHolding()
    {
        using var rig = CreateRig(TestMagic());
        await rig.Crowd.SummonAsync(rig.Anchor, 5);
        rig.Crowd.Holding = true;
        rig.Take(MagicProcessOpcode.Casting);

        rig.Crowd.QueueWave([rig.Crowd.PresetSkills(PhantomPreset.Nova, rig.Anchor)[0], TestMagic()[SelfBuff]])
            .Should().Be(5);
        await rig.TickAsync();

        var wave = rig.Take(MagicProcessOpcode.Casting);
        wave.Select(cast => cast.CasterId).Should().BeEquivalentTo(Enumerable.Range(FirstPhantom, 5));
        wave.Select(cast => cast.SkillId).Distinct().Should().BeEquivalentTo(new[] { FireNova, SelfBuff });
        wave.Where(cast => cast.SkillId == FireNova).Should().OnlyContain(cast => cast.TargetId == MagicTargetingService.AreaTargetId);

        await rig.TickAsync(PhantomSettings.MaxCastSeconds);
        rig.Take(MagicProcessOpcode.Casting).Should().BeEmpty("holding stops the automatic casts and a wave fires once");
    }

    [Fact]
    public async Task AWaveAbortsACastInFlightBeforeStartingItsOwn()
    {
        using var rig = CreateRig(TestMagic());
        await rig.Crowd.SummonAsync(rig.Anchor, 1);
        rig.Crowd.Use(PhantomCrowd.CustomRotation, [TestMagic()[FireNova]]);
        rig.Crowd.SetSync(true);
        await rig.TickAsync();
        rig.Take(MagicProcessOpcode.Casting).Should().ContainSingle();

        rig.Crowd.QueueWave([TestMagic()[SelfBuff]]);
        await rig.TickAsync();

        rig.Take(MagicProcessOpcode.Fail).Should().ContainSingle().Which.SkillId.Should().Be(FireNova);
    }

    [Fact]
    public async Task SyncMakesTheWholeCrowdCastOnTheSameBeat()
    {
        using var rig = CreateRig(TestMagic());
        await rig.Crowd.SummonAsync(rig.Anchor, 4);
        rig.Crowd.Use(PhantomCrowd.CustomRotation, [TestMagic()[SelfBuff]]);
        rig.Crowd.SetCastSeconds(1);
        rig.Crowd.SetSync(true);

        await rig.TickAsync();
        rig.Take(MagicProcessOpcode.Casting).Should().HaveCount(4);

        await rig.TickAsync(0.5);
        rig.Take(MagicProcessOpcode.Casting).Should().BeEmpty();

        await rig.TickAsync(0.6);
        rig.Take(MagicProcessOpcode.Casting).Select(cast => cast.CasterId)
            .Should().BeEquivalentTo(Enumerable.Range(FirstPhantom, 4));
    }

    [Fact]
    public async Task HoldPausesAutomaticCastsAndGoResumesThem()
    {
        using var rig = CreateRig(TestMagic());
        await rig.Crowd.SummonAsync(rig.Anchor, 3);
        rig.Crowd.Use(PhantomCrowd.CustomRotation, [TestMagic()[SelfBuff]]);
        rig.Crowd.SetCastSeconds(PhantomSettings.MinCastSeconds);
        rig.Crowd.Holding = true;

        for (var tick = 0; tick < 5; tick++)
            await rig.TickAsync(1);
        rig.Take(MagicProcessOpcode.Casting).Should().BeEmpty();

        rig.Crowd.Holding = false;
        await rig.TickAsync(1);
        rig.Take(MagicProcessOpcode.Casting).Should().HaveCount(3);
    }

    [Fact]
    public async Task WarSplitsTheNationsAndHostileSkillsOnlyPickEnemyPhantoms()
    {
        using var rig = CreateRig(TestMagic(), RonarkLand);
        var stranger = Stranger(rig, AccountNation.ElMorad);
        await rig.Crowd.SummonAsync(rig.Anchor, 4);

        (await rig.Crowd.SetWarAsync(true)).Should().Be(2);

        var phantoms = rig.Phantoms;
        phantoms.Select(p => p.Nation).Should().Equal(
            AccountNation.Karus, AccountNation.ElMorad, AccountNation.Karus, AccountNation.ElMorad);
        phantoms[1].Class.Should().Be(ElMoradMageMaster);
        phantoms[1].Race.Should().Be(ElmoradWoman);

        rig.Crowd.Use(PhantomCrowd.CustomRotation, [TestMagic()[FireBolt]]);
        rig.Crowd.SetCastSeconds(PhantomSettings.MinCastSeconds);
        List<MagicRequest> casts = [];
        for (var tick = 0; tick < 20; tick++)
        {
            await rig.TickAsync(1);
            casts.AddRange(rig.Take(MagicProcessOpcode.Casting));
        }

        casts.Should().NotBeEmpty();
        casts.Select(cast => cast.TargetId).Should().NotContain(new[] { AnchorId, stranger.CharacterId });
        casts.Should().OnlyContain(cast =>
            rig.Sessions.GetByCharacterId(cast.TargetId)!.Nation != rig.Sessions.GetByCharacterId(cast.CasterId)!.Nation);

        (await rig.Crowd.SetWarAsync(false)).Should().Be(2);
        rig.Phantoms.Should().OnlyContain(p => p.Nation == AccountNation.Karus && p.Class == MageMaster && p.Race == KarusSmall);
    }

    [Fact]
    public async Task WithoutWarHostileSingleTargetSkillsAreSkipped()
    {
        using var rig = CreateRig(TestMagic(), RonarkLand);
        Stranger(rig, AccountNation.ElMorad);
        await rig.Crowd.SummonAsync(rig.Anchor, 3);
        rig.Crowd.Use(PhantomCrowd.CustomRotation, [TestMagic()[FireBolt]]);
        rig.Crowd.SetCastSeconds(PhantomSettings.MinCastSeconds);

        for (var tick = 0; tick < 10; tick++)
            await rig.TickAsync(1);

        rig.Take(MagicProcessOpcode.Casting).Should().BeEmpty("a phantom never aims at a real player");
    }

    [Fact]
    public async Task InWarPhantomsAreHealedAndAFallenOneComesBackWhereItFell()
    {
        using var rig = CreateRig(TestMagic(), RonarkLand, recordMagic: false);
        await rig.Crowd.SummonAsync(rig.Anchor, 2);
        await rig.Crowd.SetWarAsync(true);
        var hurt = rig.Phantoms[0];
        var fallen = rig.Phantoms[1];
        var (fellX, fellZ, fellNation) = (fallen.X, fallen.Z, fallen.Nation);
        hurt.ApplyDamage(hurt.MaxHp / 2);
        fallen.ApplyDamage(fallen.MaxHp);

        await rig.TickAsync();

        hurt.Hp.Should().Be(hurt.MaxHp);
        rig.Crowd.Count.Should().Be(2);
        var back = rig.Sessions.GetByCharacterId(fallen.CharacterId)!;
        back.Should().NotBeSameAs(fallen);
        PhantomCrowd.IsPhantom(back).Should().BeTrue();
        back.Hp.Should().Be(back.MaxHp).And.BeGreaterThan((short)0);
        (back.X, back.Z, back.Nation).Should().Be((fellX, fellZ, fellNation));
    }
}
