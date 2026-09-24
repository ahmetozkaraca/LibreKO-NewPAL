using System.Runtime.CompilerServices;
using FluentAssertions;
using LibreKO.Common.Domain.Entities.GameData;
using LibreKO.Common.Domain.Services;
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

    private const byte HashRequirement = 5;
    private const byte ScreamRequirement = 2;
    private const long ExpPerLevel = 100;
    private const byte DefenceSlot = 0;
    private const byte AttackSlot = 1;

    private readonly string _catalogRoot = Path.Combine(Path.GetTempPath(), "libreko-styles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_catalogRoot))
            Directory.Delete(_catalogRoot, recursive: true);
    }

    [Fact]
    public void TheWeaponInHandDecidesTheStyle()
    {
        using var provider = Provider();
        var styles = Styles(provider);

        styles.ActiveStyle(Holding(provider, 9401, KarusWarrior, right: Sword)).Should().Be(WeaponStyle.WarriorDefence);
        styles.ActiveStyle(Holding(provider, 9402, KarusRogue, left: Bow)).Should().Be(WeaponStyle.RogueArcher);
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
    public void AStyleSkillNeedsItsWeaponAndItsStyleLevel()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9406, KarusNoviceWarrior);
        warrior.Styles.Set(AttackSlot, HashRequirement, 0);

        styles.IsLearned(warrior, Magic(Hash)).Should().BeFalse("no weapon of the Attack style is held");

        Hold(warrior, InventoryConstants.RightHand, TwoHander);
        styles.IsLearned(warrior, Magic(Hash)).Should().BeTrue();

        warrior.Styles.Set(AttackSlot, HashRequirement - 1, 0);
        styles.IsLearned(warrior, Magic(Hash)).Should().BeFalse("the style level is below the requirement");
    }

    [Fact]
    public void BasicSkillsFollowTheCharacterLevelAndMasteryTheMasterClass()
    {
        using var provider = Provider();
        var styles = Styles(provider);
        var warrior = Holding(provider, 9407, KarusNoviceWarrior);
        warrior.Level = 65;

        styles.IsLearned(warrior, Magic(Defense)).Should().BeTrue();
        styles.IsLearned(warrior, Magic(Scream)).Should().BeFalse("only a master can use the mastery page");

        warrior.Class = KarusMasterWarrior;
        styles.IsLearned(warrior, Magic(Scream)).Should().BeTrue();

        warrior.Level = (byte)(ProgressionTable.MasteryMasterLevel + ScreamRequirement - 1);
        styles.IsLearned(warrior, Magic(Scream)).Should().BeFalse();
    }

    [Fact]
    public async Task KillExperienceTrainsTheStyleInHandUpToTheCharacterLevel()
    {
        using var provider = Provider();
        var warrior = Holding(provider, 9408, KarusWarrior, right: Sword, out var sent);
        warrior.Level = 3;
        warrior.Styles.Set(DefenceSlot, 1, 0);
        warrior.Styles.Set(AttackSlot, 1, 0);

        await Styles(provider).CreditKillExperienceAsync(warrior, ExpPerLevel * 10);

        warrior.Styles.LevelAt(DefenceSlot).Should().Be(3);
        warrior.Styles.ExperienceAt(DefenceSlot).Should().Be(ExpPerLevel, "experience is held at the cap");
        warrior.Styles.LevelAt(AttackSlot).Should().Be(1, "the other style was not in hand");
        Last(sent, GameOpcodes.GS_PLAY_STYLE).Should().NotBeNull();
    }

    [Fact]
    public async Task KillExperienceWithoutAStyledWeaponTrainsNothing()
    {
        using var provider = Provider();
        var warrior = Holding(provider, 9409, KarusWarrior, right: 0, out var sent);
        warrior.Styles.Set(DefenceSlot, 1, 0);

        await Styles(provider).CreditKillExperienceAsync(warrior, ExpPerLevel * 10);

        warrior.Styles.LevelAt(DefenceSlot).Should().Be(1);
        Last(sent, GameOpcodes.GS_PLAY_STYLE).Should().BeNull();
    }

    [Fact]
    public void OldMasteryPointsSeedTheStyleLevelsOnce()
    {
        using var provider = Provider();
        var warrior = Holding(provider, 9410, KarusNoviceWarrior);
        warrior.Level = 40;
        warrior.SkillPoints[5] = 30;
        warrior.SkillPoints[6] = 55;

        Styles(provider).EnsureSeeded(warrior);

        warrior.Styles.LevelAt(DefenceSlot).Should().Be(40, "defence points are capped by the level");
        warrior.Styles.LevelAt(AttackSlot).Should().Be(30);

        warrior.SkillPoints[5] = 1;
        Styles(provider).EnsureSeeded(warrior);
        warrior.Styles.LevelAt(AttackSlot).Should().Be(30, "seeding happens only once");
    }

    [Fact]
    public void StyleProgressSurvivesAReload()
    {
        var progress = new StyleProgress();
        progress.Set(DefenceSlot, 12, 345);
        progress.Set(AttackSlot, 7, 0);

        var reloaded = new StyleProgress();
        reloaded.Load(progress.Serialize());

        reloaded.IsSeeded.Should().BeTrue();
        reloaded.LevelAt(DefenceSlot).Should().Be(12);
        reloaded.ExperienceAt(DefenceSlot).Should().Be(345);
        reloaded.LevelAt(AttackSlot).Should().Be(7);
        new StyleProgress().Serialize().Should().BeEmpty("an unseeded character keeps no style data");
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
            layout.ReadByte();
            layout.ReadByte();
            layout.ReadByte();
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

    private ServiceProvider Provider()
    {
        var provider = CreateProvider(
            _ => { },
            gameData =>
            {
                gameData.GetMaxExpForLevel(Arg.Any<byte>()).Returns(ExpPerLevel);
                gameData.GetItem(HealingPotion).Returns(new ItemData { Num = HealingPotion });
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
              { "Id": {{Bow}}, "Style": "RogueArcher", "Tier": 1 },
              { "Id": {{Staff}}, "Style": "MageFire", "Tier": 1 }
            ]
            """);
        File.WriteAllText(Path.Combine(_catalogRoot, ContentCatalog.SkillsFile), $$"""
            [
              { "Id": {{Stroke}}, "Class": "All", "Page": "Basic", "Requirement": 1 },
              { "Id": {{Defense}}, "Class": "Warrior", "Page": "Basic", "Requirement": 1 },
              { "Id": {{Hash}}, "Class": "Warrior", "Page": "Style", "Style": "WarriorAttack", "Requirement": {{HashRequirement}} },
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
