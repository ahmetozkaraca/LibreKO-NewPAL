using FluentAssertions;
using LibreKO.Common.Domain.Entities;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Common.Tests;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;
using LibreKO.Game.Protocol.Writers;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class MageKitTests : EconomyTestBase, IDisposable
{
    private const int Burn = 109503;
    private const int FlameBolt = 109518;
    private const int BurningGround = 109533;
    private const int MeteorFall = 110571;
    private const int FrostField = 109633;
    private const int FrostRing = 109660;
    private const int Chill = 109609;

    private const short KarusMage = 103;
    private const short KarusWarrior = 101;
    private const int StaffId = 180310000;
    private const short StaffDamage = 100;
    private const short BurnHit = 70;
    private const short BoltHit = 100;
    private const int FarPercent = 35;
    private const short BurningTick = 8;
    private const short MeteorTick = 12;
    private const byte BurningRadius = 8;
    private const byte BurningSeconds = 6;
    private const byte MeteorDelayTenths = 15;
    private const byte FrostRadius = 8;
    private const short FrostSlow = 30;
    private const byte RingRadius = 5;
    private const short BurnCast = 5;
    private const int LayoutFixedBytes = 37;
    private const int LayoutTailBytes = 9;
    private const int EffectData = 7;
    private const int CentreX = 0;
    private const int CentreZ = 2;
    private const ushort MageAttack = 1_000;
    private const int MonsterHp = 1_000_000;
    private const short FoeHp = 30_000;
    private const int WholePercent = 100;
    private const int ArmourSoftening = 240;
    private const int ArmourPenetration = 2;
    private const float OutOfField = 30f;
    private const int ImmunitySeconds = 6;
    private const short ShieldedMana = 1_000;
    private const byte ManaShare = 50;
    private const int Blow = 100;
    private const byte MageLevel = 80;
    private const byte OtherStat = 60;
    private const int BytesBeforeRadius = LayoutFixedBytes - sizeof(byte) - LayoutTailBytes + sizeof(byte);
    private const int IceBlock = 110810;
    private const byte ForeignPage = 3;

    private static readonly int[] AllSkills = [Burn, FlameBolt, BurningGround, MeteorFall, FrostField, FrostRing, Chill];

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-mage-" + Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new();

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void AMageTakesItsAttackFromMagicPowerNotStrength()
    {
        var gameData = Substitute.For<IGameDataService>();
        gameData.GetItem(StaffId).Returns(new ItemData { Num = StaffId, Kind = (byte)ItemKind.Staff, Damage = StaffDamage });
        var coefficient = CreateBasicCoefficient(KarusMage);
        coefficient.AttackStat = AttackStat.Magic;

        var weak = TotalHit(coefficient, gameData, strength: 50, magic: 50);
        var strongMind = TotalHit(coefficient, gameData, strength: 50, magic: 150);
        var strongArm = TotalHit(coefficient, gameData, strength: 150, magic: 50);

        strongMind.Should().BeGreaterThan(weak, "magic power drives a mage's attack");
        strongArm.Should().Be(weak, "strength no longer feeds a mage's attack");
    }

    [Fact]
    public void TheCatalogPointsTheMageAtMagicPowerAndItsStaffCoefficient()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var tuned = filter.FilterCoefficients(new Dictionary<short, CoefficientData>
        {
            [KarusMage] = CreateBasicCoefficient(KarusMage),
            [KarusWarrior] = CreateBasicCoefficient(KarusWarrior),
        });

        tuned[KarusMage].AttackStat.Should().Be(AttackStat.Magic);
        tuned[KarusMage].Staff.Should().Be(StaffCoefficient);
        tuned[KarusWarrior].AttackStat.Should().Be(AttackStat.Retail);
        tuned[KarusWarrior].Staff.Should().Be(CreateBasicCoefficient(KarusWarrior).Staff, "only a mage's staff is retuned");
    }

    [Fact]
    public void SpellsAndFieldsTakeTheirShapeFromTheCatalog()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();
        var magic = FilteredMagic(provider);
        var overTime = filter.FilterOverTime(new Dictionary<int, MagicType3Data>());
        var buffs = filter.FilterBuffs(new Dictionary<int, MagicType4Data>());

        magic[Burn].PrimaryType.Should().Be(MagicSkillType.OverTime);
        ((SkillMoral)magic[Burn].Moral).Should().Be(SkillMoral.Enemy);
        magic[Burn].CastTime.Should().Be((byte)BurnCast);
        ((SkillMoral)magic[BurningGround].Moral).Should().Be(SkillMoral.AreaEnemy, "a field is placed on the ground");
        ((SkillMoral)magic[FrostRing].Moral).Should().Be(SkillMoral.SelfArea, "the ring bursts around the mage");
        overTime[BurningGround].Radius.Should().Be(BurningRadius);
        overTime[BurningGround].Duration.Should().Be(BurningSeconds);
        overTime[Burn].Attribute.Should().Be((byte)MagicAttribute.Fire);
        buffs[FrostField].BuffType.Should().Be((byte)BuffType.Speed);
        buffs[FrostField].Speed.Should().Be((short)(WholePercent - FrostSlow));
    }

    [Fact]
    public async Task ASpellHitsHarderAsTheMagesAttackRises()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9801, out _);
        var monster = Monster(provider);

        var weak = await StrikeOnce(provider, mage, monster, Burn, MageAttack);
        var strong = await StrikeOnce(provider, mage, monster, Burn, MageAttack * 2);

        weak.Should().BeInRange(Expected(MageAttack, BurnHit), Expected(MageAttack, BurnHit) * 13 / 10 + 1);
        strong.Should().BeInRange(Expected(MageAttack * 2, BurnHit), Expected(MageAttack * 2, BurnHit) * 13 / 10 + 1);
    }

    [Fact]
    public async Task AFarSpellDealsOnlyItsShareOfTheCloseHit()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9802, out _);
        var monster = Monster(provider);
        var hit = (short)(BoltHit * FarPercent / WholePercent);

        var dealt = await StrikeOnce(provider, mage, monster, FlameBolt, MageAttack);

        dealt.Should().BeInRange(Expected(MageAttack, hit), Expected(MageAttack, hit) * 13 / 10 + 1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 20)]
    [InlineData(200, 40)]
    [InlineData(1000, 40)]
    public void ResistanceSoftensASpellUpToACap(int resistance, int cut) =>
        SpellDamage.ResistCut(resistance).Should().Be(cut);

    [Fact]
    public async Task AFireFieldBurnsAFoeOnlyWhileItStandsInside()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9803, out var sent);
        var foe = Foe(provider, 9804);

        await Cast(provider, mage, BurningGround, foe.X, foe.Z);
        sent.Should().Contain(packet => IsPlayStyle(packet, PlayStyleSubOpcode.Field));

        await Tick(provider);
        var afterFirst = foe.Hp;
        afterFirst.Should().BeLessThan(FoeHp, "the field burns whoever stands in it");

        foe.X += OutOfField;
        await Tick(provider);
        foe.Hp.Should().Be(afterFirst, "walking out of the field ends the burn");
    }

    [Fact]
    public async Task TwoFireFieldsDoNotStackOnOneFoe()
    {
        using var provider = Provider();
        var first = Mage(provider, 9805, out _);
        var second = Mage(provider, 9806, out _);
        var foe = Foe(provider, 9807);

        await Cast(provider, first, BurningGround, foe.X, foe.Z);
        await Cast(provider, second, BurningGround, foe.X, foe.Z);
        await Tick(provider);

        var single = Expected(MageAttack, BurningTick);
        (FoeHp - foe.Hp).Should().BeInRange(single, single * 13 / 10 + 1, "only the strongest fire field burns");
    }

    [Fact]
    public async Task AMageKeepsOnlyItsNewestFireField()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9808, out _);
        var foe = Foe(provider, 9809);

        await Cast(provider, mage, BurningGround, foe.X, foe.Z);
        await Cast(provider, mage, BurningGround, foe.X + OutOfField, foe.Z);
        await Tick(provider);

        foe.Hp.Should().Be(FoeHp, "the second cast moved the mage's field away");
    }

    [Fact]
    public async Task AMeteorFieldWaitsForItsDelay()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9810, out _);
        var foe = Foe(provider, 9811);

        await Cast(provider, mage, MeteorFall, foe.X, foe.Z);
        await Tick(provider);
        foe.Hp.Should().Be(FoeHp, "the meteors land after the delay");

        _clock.Advance(TimeSpan.FromSeconds(MeteorDelayTenths / 10.0));
        await Tick(provider);
        foe.Hp.Should().BeLessThan(FoeHp);
    }

    [Fact]
    public async Task AFrostFieldSlowsFoesInsideWithoutAControlGrace()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9812, out _);
        var foe = Foe(provider, 9813);

        await Cast(provider, mage, FrostField, foe.X, foe.Z);
        await Tick(provider);

        foe.ActiveBuffs.Should().ContainKey(FrostField);
        foe.ActiveBuffs[FrostField].BuffType.Should().Be(BuffType.Speed);
        foe.CrowdControlImmuneUntil.Should().BeEmpty("a player escapes a field by walking out, not by a grace");
        foe.Hp.Should().Be(foe.MaxHp, "frost fields deal no damage");
    }

    [Fact]
    public async Task AFrostRingRootsOnceAndGrantsTheControlGrace()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9814, out _);
        var foe = Foe(provider, 9815);

        await Cast(provider, mage, FrostRing, 0, 0);
        await Tick(provider);

        foe.ActiveBuffs.Should().ContainKey(FrostRing);
        foe.CrowdControlImmuneUntil.Should().ContainKey(BuffType.Freeze);
    }

    [Fact]
    public async Task AMageDoesNotSwingItsStaff()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9816, out var sent);
        var monster = Monster(provider);
        var combat = ActivatorUtilities.CreateInstance<CombatPacketCoordinator>(provider);

        await combat.HandleAttackAsync(mage.Client, Swing(monster.UniqueId));

        monster.Hp.Should().Be(MonsterHp);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_ATTACK, "the refusal is answered");
    }

    [Fact]
    public async Task ManaShieldPaysHalfTheBlowFromMana()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9817, out var sent);
        mage.MaxMp = ShieldedMana;
        mage.Mp = ShieldedMana;
        mage.ManaAbsorbPct = ManaShare;

        mage.ApplyDamage(Blow).Dealt.Should().Be(Blow * ManaShare / WholePercent);
        mage.Mp.Should().Be((short)(ShieldedMana - Blow * ManaShare / WholePercent));

        await provider.GetRequiredService<ICombatNotificationService>().SendHpChangeAsync(mage);
        sent.Should().Contain(packet => packet.GetOpcode() == (byte)GameOpcodes.GS_MSP_CHANGE, "the client sees the mana it paid");
    }

    [Fact]
    public void IceBlockTurnsAwayEveryBlowAndHoldsTheMage()
    {
        using var provider = Provider();
        var mage = Mage(provider, 9818, out _);
        mage.ActiveBuffs[IceBlock] = new ActiveBuff
        {
            MagicId = IceBlock,
            BuffType = BuffType.Encased,
            ExpireTicks = DateTime.UtcNow.AddMinutes(1).Ticks,
        };
        mage.RecalculateStatsWithBuffs(provider.GetRequiredService<IGameDataService>());

        mage.ApplyDamage(Blow).Dealt.Should().Be(0);
        mage.IsStunned.Should().BeTrue();
        mage.CanUseSkills.Should().BeFalse();
        MagicBuffClassifier.IsBuff(new MagicType4Data { BuffType = (byte)BuffType.Encased }).Should().BeTrue();
    }

    [Fact]
    public void TheLayoutMarksTheBasicSpellAndShowsItsFarHit()
    {
        using var provider = Provider();
        var magic = FilteredMagic(provider);
        provider.GetRequiredService<IGameDataService>().GetMagic(Arg.Any<int>()).Returns(call => magic[call.Arg<int>()]);
        var mage = Mage(provider, 9819, out _);
        var warrior = Mage(provider, 9820, out _);
        warrior.Class = KarusWarrior;

        var own = ReadLayout(provider.GetRequiredService<IPlayStyleService>().BuildLoginPackets(mage)[0]);
        var foreign = ReadLayout(provider.GetRequiredService<IPlayStyleService>().BuildLoginPackets(warrior)[0]);

        own[FlameBolt].Auto.Should().BeTrue();
        own[Burn].Auto.Should().BeFalse();
        own[FlameBolt].Description.Should().Contain($"{BoltHit * FarPercent / WholePercent}%");
        own[BurningGround].Radius.Should().Be(BurningRadius);
        foreign.Should().ContainKey(FrostField, "every player learns the slow a frost field puts on them");
        foreign[FrostField].Page.Should().Be(ForeignPage);
        foreign.Should().NotContainKey(Burn, "a spell of another class needs no values");
    }

    [Theory]
    [InlineData("\"Field\": { \"Radius\": 5, \"Duration\": 4, \"Tick\": 5, \"Element\": \"Fire\", \"Curse\": { \"Kind\": \"Slow\", \"Duration\": 2, \"Amount\": 30 } }")]
    [InlineData("\"Field\": { \"Radius\": 5, \"Duration\": 4, \"Tick\": 5 }")]
    [InlineData("\"Spell\": { \"Hit\": 0, \"Element\": \"Fire\" }")]
    [InlineData("\"Spell\": { \"Hit\": 50, \"Element\": \"Fire\" }, \"Auto\": true")]
    public void ASpellOrFieldThatCannotWorkIsRefused(string effect)
    {
        var root = Path.Combine(_catalogRoot, "bad");
        Directory.CreateDirectory(Path.Combine(root, ContentCatalog.ItemsFolder));
        File.WriteAllText(Path.Combine(root, ContentCatalog.ItemsFolder, "Weapons.json"), "[{ \"Id\": 110110000, \"Tier\": 1 }]");
        File.WriteAllText(Path.Combine(root, ContentCatalog.SkillsFile),
            $"[{{ \"Id\": {Burn}, \"Class\": \"Mage\", \"Page\": \"Style\", \"Style\": \"MageFire\", \"Requirement\": 5, {effect} }}]");

        var load = () => ContentCatalog.Load(root);

        load.Should().Throw<InvalidOperationException>();
    }

    private const double StaffCoefficient = 0.0003;

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetCoefficient(Arg.Any<short>()).Returns(call => CreateBasicCoefficient(call.Arg<short>()));
                gameData.GetMagic(Arg.Any<int>()).Returns(call => new MagicData { Id = call.Arg<int>() });
            },
            settings =>
            {
                settings.PlayStyles.Enabled = true;
                settings.PlayStyles.CrowdControlImmunitySeconds = ImmunitySeconds;
                settings.PlayStyles.AttackStats[CatalogClass.Mage] = AttackStat.Magic;
                settings.PlayStyles.Spells.StaffCoefficient = StaffCoefficient;
                settings.PlayStyles.Spells.FarPercent = FarPercent;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            },
            services => services.AddSingleton<TimeProvider>(_clock));

        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), "[{ \"Id\": 110110000, \"Tier\": 1 }]");
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Burn}}, "Class": "Mage", "Page": "Style", "Style": "MageFire", "Requirement": 5, "Chain": "MageBurn",
                "Cast": {{BurnCast}}, "Spell": { "Hit": {{BurnHit}}, "Element": "Fire" } },
              { "Id": {{FlameBolt}}, "Class": "Mage", "Page": "Style", "Style": "MageFire", "Requirement": 1, "Chain": "MageBolt",
                "Auto": true, "Description": "Strikes for {Hit}% of your attack.",
                "Spell": { "Hit": {{BoltHit}}, "Element": "Fire", "Far": true } },
              { "Id": {{BurningGround}}, "Class": "Mage", "Page": "Style", "Style": "MageFire", "Requirement": 20,
                "Field": { "Radius": {{BurningRadius}}, "Duration": {{BurningSeconds}}, "Tick": {{BurningTick}}, "Element": "Fire" } },
              { "Id": {{MeteorFall}}, "Class": "Mage", "Page": "Style", "Style": "MageFire", "Requirement": 70,
                "Field": { "Radius": {{BurningRadius}}, "Duration": 5, "Tick": {{MeteorTick}}, "Element": "Fire", "Delay": {{MeteorDelayTenths}} } },
              { "Id": {{FrostField}}, "Class": "Mage", "Page": "Style", "Style": "MageArcane", "Requirement": 20,
                "Field": { "Radius": {{FrostRadius}}, "Duration": 6, "Curse": { "Kind": "Slow", "Duration": 2, "Amount": {{FrostSlow}}, "Resist": "Cold" } } },
              { "Id": {{FrostRing}}, "Class": "Mage", "Page": "Style", "Style": "MageArcane", "Requirement": 60,
                "Field": { "Radius": {{RingRadius}}, "Duration": 1, "AroundCaster": true, "Curse": { "Kind": "Root", "Duration": 2, "Resist": "Cold" } } },
              { "Id": {{Chill}}, "Class": "Mage", "Page": "Style", "Style": "MageArcane", "Requirement": 10,
                "Curse": { "Kind": "Slow", "Duration": 5, "Amount": 30, "Resist": "Cold" } }
            ]
            """);
        var filter = provider.GetRequiredService<CatalogContentFilter>();
        filter.FilterItems(new Dictionary<int, ItemData>());
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(filter.FilterBuffs(new Dictionary<int, MagicType4Data>()));
        return provider;
    }

    private UserSession Mage(ServiceProvider provider, int characterId, out List<Packet> sent)
    {
        var mage = Player(provider, characterId, out sent);
        mage.Class = KarusMage;
        mage.Level = MageLevel;
        mage.ArenaId = ArenaZones.MoradonPersonArena;
        mage.Stats.TotalHit = MageAttack;
        return mage;
    }

    private static UserSession Foe(ServiceProvider provider, int characterId)
    {
        var foe = Player(provider, characterId, out _);
        foe.Nation = AccountNation.ElMorad;
        foe.ArenaId = ArenaZones.MoradonPersonArena;
        foe.MaxHp = FoeHp;
        foe.Hp = FoeHp;
        return foe;
    }

    private static NpcInstance Monster(ServiceProvider provider)
    {
        var monster = Npc(provider, npcType: 0);
        monster.IsMonster = true;
        monster.MaxHp = MonsterHp;
        monster.Hp = MonsterHp;
        return monster;
    }

    private static int Expected(int attack, short hit) =>
        attack * WholePercent * ArmourPenetration / ArmourSoftening * hit / WholePercent;

    private static async Task<int> StrikeOnce(ServiceProvider provider, UserSession mage, NpcInstance monster, int skillId, int attack)
    {
        mage.Stats.TotalHit = (ushort)attack;
        var before = monster.Hp;
        (await provider.GetRequiredService<ISpellService>().TryCastAsync(
            mage, skillId, monster.UniqueId, new int[EffectData], MagicCharge.Prepaid)).Should().BeTrue();
        return before - monster.Hp;
    }

    private static Task Cast(ServiceProvider provider, UserSession mage, int skillId, float x, float z)
    {
        var data = new int[EffectData];
        data[CentreX] = (int)x;
        data[CentreZ] = (int)z;
        return provider.GetRequiredService<ISpellService>().TryCastAsync(
            mage, skillId, MagicTargetingService.AreaTargetId, data, MagicCharge.Prepaid);
    }

    private async Task Tick(ServiceProvider provider) =>
        await provider.GetRequiredService<SpellFieldService>().ProcessTickAsync(_clock.GetUtcNow().UtcTicks);

    private static ushort TotalHit(CoefficientData coefficient, IGameDataService gameData, byte strength, byte magic)
    {
        var inventory = new ItemSlot[InventoryConstants.InventoryTotal];
        for (var slot = 0; slot < inventory.Length; slot++)
            inventory[slot] = new ItemSlot();
        inventory[InventoryConstants.RightHand].ItemId = StaffId;
        inventory[InventoryConstants.RightHand].Count = 1;
        return AbilityCalculator.Calculate(
            MageLevel, strength, OtherStat, OtherStat, OtherStat, KarusMage, coefficient, inventory, gameData, magic: magic).TotalHit;
    }

    private static Packet Swing(int targetId)
    {
        var packet = new Packet(GameOpcodes.GS_ATTACK);
        packet.WriteByte(AttackPacketWriter.TypeMelee);
        packet.WriteByte(0);
        packet.WriteInt(targetId);
        packet.WriteShort(100);
        packet.WriteShort(0);
        packet.WriteByte(0);
        packet.WriteByte(0);
        return packet;
    }

    private static bool IsPlayStyle(Packet packet, PlayStyleSubOpcode sub)
    {
        packet.ResetOffset();
        return packet.GetOpcode() == (byte)GameOpcodes.GS_PLAY_STYLE && packet.ReadByte() == (byte)sub;
    }

    private readonly record struct LayoutRow(byte Page, byte Radius, bool Auto, string Description);

    private static Dictionary<int, LayoutRow> ReadLayout(Packet layout)
    {
        layout.ResetOffset();
        layout.ReadByte();
        var rows = new Dictionary<int, LayoutRow>();
        var count = layout.ReadShort();
        for (var index = 0; index < count; index++)
        {
            var id = layout.ReadInt();
            var page = layout.ReadByte();
            layout.ReadBytes(BytesBeforeRadius);
            var radius = layout.ReadByte();
            layout.ReadInt();
            layout.ReadShort();
            var auto = layout.ReadByte() != 0;
            layout.ReadString();
            rows[id] = new LayoutRow(page, radius, auto, layout.ReadString());
        }

        return rows;
    }

    private static IReadOnlyDictionary<int, MagicData> FilteredMagic(ServiceProvider provider) =>
        provider.GetRequiredService<CatalogContentFilter>().FilterMagic(AllSkills.ToDictionary(
            id => id,
            id => new MagicData { Id = id, Type1 = (byte)MagicSkillType.OverTime, Moral = (byte)SkillMoral.Enemy, CastTime = 15 }));
}
