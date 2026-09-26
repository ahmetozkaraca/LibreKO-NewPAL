using System.Runtime.CompilerServices;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
using LibreKO.Common.Enums;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Catalog;
using LibreKO.Game.Protocol;
using LibreKO.Game.World;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LibreKO.Game.Tests;

public sealed class PlayStyleTests : EconomyTestBase, IDisposable
{
    private const int Sword = 120310000;
    private const int Bow = 160210000;
    private const int Staff = 180310000;

    private const int Stroke = 101001;
    private const int Hash = 105500;
    private const int Defense = 101007;
    private const int Scream = 106802;
    private const int Flame = 103005;
    private const int RetiredWarriorSkill = 105515;
    private const int HealingPotionSkill = 490010;
    private const int HealingPotion = 389010000;

    private const short KarusWarrior = 101;
    private const short KarusNoviceWarrior = 105;
    private const short KarusMasterWarrior = 106;
    private const short KarusRogue = 102;
    private const short KarusMage = 103;

    private const int Slash = 101003;
    private const int Hinder = 105605;
    private const byte HashRequirement = 5;
    private const byte ScreamRequirement = 62;
    private const byte MasterLevel = 65;
    private const short HinderMsp = 40;
    private const short HinderCooldown = 300;
    private const short HinderDuration = 20;
    private const short HinderAcPct = 120;
    private const byte AcBuff = 2;
    private const short NeutralPercent = 100;

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-styles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void TheWarriorsStanceDecidesItsActiveStyle()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9401, KarusWarrior, right: Sword);

        styles.ActiveStyle(warrior).Should().Be(WeaponStyle.WarriorAttack, "any warrior weapon fights in the attack style");
        warrior.ShieldRaised = true;
        styles.ActiveStyle(warrior).Should().Be(WeaponStyle.WarriorDefence);
        styles.ActiveStyle(Holding(provider, 9402, KarusRogue, left: Bow)).Should().Be(WeaponStyle.RogueAssassin);
        styles.ActiveStyle(Holding(provider, 9403, KarusWarrior)).Should().Be(WeaponStyle.None);
        styles.ActiveStyle(Holding(provider, 9404, KarusMage, right: Sword)).Should().Be(WeaponStyle.None,
            "a weapon of another class's style selects nothing");
    }

    [Theory]
    [InlineData(KarusWarrior, Hash, MagicAccess.Granted)]
    [InlineData(KarusMage, Stroke, MagicAccess.Granted)]
    [InlineData(KarusMage, Hash, MagicAccess.Forged)]
    [InlineData(KarusNoviceWarrior, RetiredWarriorSkill, MagicAccess.Unavailable)]
    [InlineData(KarusWarrior, HealingPotionSkill, MagicAccess.Granted)]
    public void TheCatalogDecidesWhoOwnsASkill(short classId, int skillId, MagicAccess expected)
    {
        using var provider = Provider();
        var player = Holding(provider, 9405, classId);

        Styles(provider).Access(player, Magic(skillId)).Should().Be(expected);
    }

    [Fact]
    public void AWarriorAttacksWithAnyWeaponAndDefendsBehindARaisedShield()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9406, KarusNoviceWarrior);
        warrior.Level = HashRequirement;

        styles.IsLearned(warrior, Magic(Hash)).Should().BeFalse("an unarmed warrior has no attack page");
        styles.IsLearned(warrior, Magic(Defense)).Should().BeFalse("the shield is lowered");

        Hold(warrior, InventoryConstants.RightHand, Sword);
        styles.IsLearned(warrior, Magic(Hash)).Should().BeTrue("a one-handed sword fights in the attack style too");

        warrior.ShieldRaised = true;
        styles.IsLearned(warrior, Magic(Defense)).Should().BeTrue();
        styles.IsLearned(warrior, Magic(Hash)).Should().BeTrue("a raised shield does not stop the attacks");
    }

    [Fact]
    public void AStyleSkillOpensWithTheCharacterLevel()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9407, KarusNoviceWarrior, right: TwoHander);

        warrior.Level = HashRequirement - 1;
        styles.IsLearned(warrior, Magic(Hash)).Should().BeFalse();

        warrior.Level = HashRequirement;
        styles.IsLearned(warrior, Magic(Hash)).Should().BeTrue();
    }

    [Fact]
    public void EveryOpenRankOfAChainStaysUsable()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9408, KarusNoviceWarrior, right: TwoHander);

        warrior.Level = HashRequirement - 1;
        styles.IsLearned(warrior, Magic(Hash)).Should().BeFalse();

        warrior.Level = HashRequirement;
        styles.IsLearned(warrior, Magic(Slash)).Should().BeTrue("a lower rank stays usable once a higher one opens");
        styles.IsLearned(warrior, Magic(Hash)).Should().BeTrue();
    }

    [Fact]
    public void TheRanksOfAChainShareOneCooldown()
    {
        using var provider = Provider();
        var timing = provider.GetRequiredService<IMagicTimingService>();
        var warrior = Holding(provider, 9414, KarusNoviceWarrior, right: TwoHander);

        timing.OnCastAccepted(warrior, new MagicData { Id = Hash, ReCastTime = ChainCooldown });

        timing.CheckCasting(warrior, new MagicData { Id = Slash, ReCastTime = ChainCooldown })
            .Should().Be(MagicTimingVerdict.OnCooldown, "Slash waits for the Hash that was just used");
        timing.CheckCasting(warrior, new MagicData { Id = Defense }).Should().NotBe(MagicTimingVerdict.OnCooldown);
        timing.RefundCooldown(warrior, Slash);
        timing.CheckCasting(warrior, new MagicData { Id = Hash, ReCastTime = ChainCooldown })
            .Should().NotBe(MagicTimingVerdict.OnCooldown, "a refund clears the shared cooldown");
    }

    [Fact]
    public void BasicSkillsFollowTheCharacterLevelAndMasteryTheMasterClass()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9409, KarusNoviceWarrior);
        warrior.Level = MasterLevel;

        styles.IsLearned(warrior, Magic(Stroke)).Should().BeTrue();
        styles.IsLearned(warrior, Magic(Scream)).Should().BeFalse("only a master can use the mastery page");

        warrior.Class = KarusMasterWarrior;
        styles.IsLearned(warrior, Magic(Scream)).Should().BeTrue();

        warrior.Level = ScreamRequirement - 1;
        styles.IsLearned(warrior, Magic(Scream)).Should().BeFalse();
    }

    [Fact]
    public void ATunedSkillReachesTheMagicAndBuffTables()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();

        var magic = filter.FilterMagic(new Dictionary<int, MagicData> { [Hinder] = new() { Id = Hinder } });
        var buffs = filter.FilterBuffs(new Dictionary<int, MagicType4Data>());

        magic[Hinder].Msp.Should().Be(HinderMsp);
        magic[Hinder].ReCastTime.Should().Be(HinderCooldown);
        magic[Hinder].PrimaryType.Should().Be(MagicSkillType.Buff, "a retail passive becomes an active buff");
        buffs[Hinder].BuffType.Should().Be(AcBuff);
        buffs[Hinder].Duration.Should().Be(HinderDuration);
        buffs[Hinder].AcPct.Should().Be(HinderAcPct);
        buffs[Hinder].Attack.Should().Be(NeutralPercent, "untouched multipliers stay neutral");
    }

    [Fact]
    public void ACatalogSkillNeverAsksForAnItem()
    {
        using var provider = Provider();
        var filter = provider.GetRequiredService<CatalogContentFilter>();
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder, "Arrows.json"), $"[{{ \"Id\": {Arrow} }}]");
        filter.FilterItems(new Dictionary<int, ItemData>());

        var magic = filter.FilterMagic(new Dictionary<int, MagicData>
        {
            [Hash] = new() { Id = Hash, UseItem = Arrow },
            [Hinder] = new() { Id = Hinder },
            [HealingPotionSkill] = new() { Id = HealingPotionSkill, UseItem = HealingPotion },
        });

        magic[Hash].UseItem.Should().Be(0, "a kept item is still not a skill requirement");
        magic[HealingPotionSkill].UseItem.Should().Be(HealingPotion, "a potion is not a catalog skill");
    }

    [Fact]
    public void TheLoginLayoutCarriesEachTimedSkillsDurationAndBuffType()
    {
        using var provider = Provider();
        provider.GetRequiredService<IGameDataService>().MagicType4Table.Returns(new Dictionary<int, MagicType4Data>
        {
            [Hinder] = new() { Id = Hinder, BuffType = AcBuff, Duration = HinderDuration },
        });
        provider.GetRequiredService<IGameDataService>().MagicType3Table.Returns(new Dictionary<int, MagicType3Data>
        {
            [Defense] = new() { Id = Defense, Duration = RegenerationDuration },
        });
        var warrior = Holding(provider, 9413, KarusWarrior, right: Sword);
        var durations = new Dictionary<int, short>();

        var layout = Styles(provider).BuildLoginPackets(warrior)[0];
        layout.ResetOffset();
        layout.ReadByte();
        var count = layout.ReadShort();
        for (var index = 0; index < count; index++)
        {
            var id = layout.ReadInt();
            layout.ReadBytes(LayoutFixedBytes - LayoutTailBytes
                - sizeof(short) - sizeof(byte) - sizeof(short) - sizeof(int) - sizeof(int) - sizeof(short));
            var duration = layout.ReadShort();
            var buffType = layout.ReadByte();
            layout.ReadShort();
            var icon = layout.ReadInt();
            var cooldownKey = layout.ReadInt();
            layout.ReadShort();
            layout.ReadBytes(LayoutTailBytes);
            layout.ReadString();
            layout.ReadString();
            durations[id] = duration;
            icon.Should().Be(id, "a skill without an icon override shows its own");
            if (id == Hash)
                cooldownKey.Should().Be(Slash, "the ranks of a chain wait on its first rank");
            if (id == Hinder)
                buffType.Should().Be(AcBuff);
        }

        durations[Hinder].Should().Be(HinderDuration);
        durations[Defense].Should().Be(RegenerationDuration, "a heal over time lasts as long as its own table says");
    }

    [Fact]
    public void TheLoginLayoutListsOnlyTheClassesOwnSkills()
    {
        using var provider = Provider();
        var mage = Holding(provider, 9411, KarusMage, right: Staff);

        var packets = Styles(provider).BuildLoginPackets(mage);

        packets.Should().HaveCount(2);
        var layout = packets[0];
        layout.ResetOffset();
        layout.ReadByte().Should().Be((byte)PlayStyleSubOpcode.Layout);
        var ids = new List<int>();
        var count = layout.ReadShort();
        for (var index = 0; index < count; index++)
        {
            ids.Add(layout.ReadInt());
            layout.ReadBytes(LayoutFixedBytes);
            layout.ReadString();
            layout.ReadString();
        }

        ids.Should().Contain([Stroke, Flame]).And.NotContain([Hash, Defense]);
    }

    [Fact]
    public async Task ASkillPointIsRefusedWithAReplyOnceStylesAreOn()
    {
        using var provider = Provider();
        var warrior = Holding(provider, 9412, KarusNoviceWarrior, right: 0, out var sent);
        warrior.SkillPoints[0] = 10;

        var packet = new Packet(GameOpcodes.GS_SKILLPT_CHANGE);
        packet.WriteByte(5);
        await provider.GetRequiredService<ICharacterDevelopmentPacketCoordinator>().HandleSkillPointChangeAsync(warrior.Client, packet);

        warrior.SkillPoints[5].Should().Be(0);
        Last(sent, GameOpcodes.GS_SKILLPT_CHANGE).Should().NotBeNull();
    }

    [Fact]
    public void TheShippedSkillCatalogGivesEveryClassTwoStylesAndAMastery()
    {
        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Items.json"), $"[{{ \"Id\": {Sword} }}]");
        File.Copy(ShippedSkills(), Path.Combine(_catalogRoot, ContentCatalog.SkillsFile));

        var catalog = ContentCatalog.Load(_catalogRoot);

        foreach (var classId in new short[] { KarusWarrior, KarusRogue, KarusMage, 104 })
        {
            var own = catalog.Skills.Values.Where(skill => skill.Class != CatalogClass.All && skill.IsOpenTo(classId)).ToList();
            own.Where(skill => skill.Page == CatalogSkillPage.Style).Select(skill => skill.Style).Distinct().Order()
                .Should().Equal(WeaponStyles.StyleAt(classId, 0), WeaponStyles.StyleAt(classId, 1));
            own.Should().Contain(skill => skill.Page == CatalogSkillPage.Mastery);
        }
    }

    [Fact]
    public void ASkillCatalogStyleOfAnotherClassIsRefused()
    {
        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Items.json"), $"[{{ \"Id\": {Sword} }}]");
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile),
            $"[{{ \"Id\": {Hash}, \"Class\": \"Mage\", \"Page\": \"Style\", \"Style\": \"WarriorAttack\", \"Requirement\": 5 }}]");

        var load = () => ContentCatalog.Load(_catalogRoot);

        load.Should().Throw<InvalidOperationException>().WithMessage($"*{Hash}*");
    }

    private const int TwoHander = 125310000;
    private const int LayoutFixedBytes = 37;
    private const int LayoutTailBytes = 9;
    private const short ChainCooldown = 20;
    private const int Arrow = 391010000;
    private const byte RegenerationDuration = 60;

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetItem(HealingPotion).Returns(new ItemData { Num = HealingPotion });
                gameData.GetMagic(Arg.Any<int>()).Returns(call => new MagicData { Id = call.Arg<int>() });
            },
            settings =>
            {
                settings.PlayStyles.Enabled = true;
                settings.Catalog.Enabled = true;
                settings.Catalog.Directory = _catalogRoot;
            });

        var items = Path.Combine(_catalogRoot, ContentCatalog.ItemsFolder);
        Directory.CreateDirectory(items);
        File.WriteAllText(Path.Combine(items, "Weapons.json"), $$"""
            [
              { "Id": {{Sword}}, "Style": "WarriorDefence", "Tier": 1 },
              { "Id": {{TwoHander}}, "Style": "WarriorAttack", "Tier": 1 },
              { "Id": {{Bow}}, "Style": "RogueAssassin", "Tier": 1 },
              { "Id": {{Staff}}, "Style": "MageFire", "Tier": 1 }
            ]
            """);
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Stroke}}, "Class": "All", "Page": "Basic", "Requirement": 1 },
              { "Id": {{Defense}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorDefence", "Requirement": 1 },
              { "Id": {{Slash}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": 1, "Chain": "Blade" },
              { "Id": {{Hash}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": {{HashRequirement}}, "Chain": "Blade" },
              { "Id": {{Hinder}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorDefence", "Requirement": 10,
                "Msp": {{HinderMsp}}, "Cooldown": {{HinderCooldown}},
                "Buff": { "BuffType": {{AcBuff}}, "Duration": {{HinderDuration}}, "AcPct": {{HinderAcPct}} } },
              { "Id": {{Scream}}, "Class": "Warrior", "Page": "Mastery", "Requirement": {{ScreamRequirement}} },
              { "Id": {{Flame}}, "Class": "Mage", "Page": "Style", "Style": "MageFire", "Requirement": 0 }
            ]
            """);
        provider.GetRequiredService<CatalogContentFilter>().FilterItems(new Dictionary<int, ItemData>());
        return provider;
    }

    private static IPlayStyleService Styles(ServiceProvider provider) =>
        provider.GetRequiredService<IPlayStyleService>();

    private static MagicData Magic(int skillId) => skillId == HealingPotionSkill
        ? new MagicData { Id = skillId, UseItem = HealingPotion }
        : new MagicData { Id = skillId };

    private static UserSession Holding(ServiceProvider provider, int characterId, short classId, int right = 0, int left = 0)
    {
        var player = Player(provider, characterId, out _);
        player.Class = classId;
        Hold(player, InventoryConstants.RightHand, right);
        Hold(player, InventoryConstants.LeftHand, left);
        return player;
    }

    private static UserSession Holding(ServiceProvider provider, int characterId, short classId, int right, out List<Packet> sent)
    {
        var player = Player(provider, characterId, out sent);
        player.Class = classId;
        Hold(player, InventoryConstants.RightHand, right);
        return player;
    }

    private static void Hold(UserSession player, int slot, int itemId)
    {
        if (itemId == 0)
            return;

        player.Inventory[slot].ItemId = itemId;
        player.Inventory[slot].Count = 1;
    }

    private static string ShippedSkills([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "LibreKO.Game", "Seed", "Catalog", ContentCatalog.SkillsFile));
}
