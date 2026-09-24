using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using LibreKO.Common.Enums;
using LibreKO.Game.Catalog;
using LibreKO.Game.World;

namespace LibreKO.Game.Tests;

public sealed class CatalogDataTests
{
    private const string WeaponsFile = "Weapons.json";
    private const string RemapFile = "Remap.json";
    private const string IdKey = "Id";
    private const string TierKey = "Tier";
    private const string FromKey = "From";
    private const string ToKey = "To";
    private const string MoralKey = "Moral";
    private const string WarriorBladeChain = "WarriorBlade";
    private const short StrikeHitCap = 300;
    private const short TrueDamageCap = 300;
    private const short EarlyStrikeHitCap = 200;
    private const byte LateStrikeLevel = 70;
    private const byte TopLevel = 80;
    private const int AttackColumnSize = 8;
    private const int DefenceSkills = 6;
    private const int MasterySkills = 5;
    private const string WarriorSupportGroup = "WarriorSupport";
    private const string MagicFile = "Magic.json";
    private const int FirstTier = 1;
    private const int LastTier = 6;
    private const int RemovedItem = 0;

    private static readonly string[] EquipmentFiles = [WeaponsFile, "Shields.json", "Armor.json", "Accessories.json"];
    private static readonly string[] CatalogPath = ["..", "..", "LibreKO.Game", "Seed", "Catalog"];
    private static readonly string[] SeedDataPath = ["..", "..", "LibreKO.Game", "Seed", "Data"];

    [Fact]
    public void TheShippedCatalogLoads()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());

        catalog.ItemIds.Should().NotBeEmpty();
    }

    [Fact]
    public void EveryShippedWeaponCarriesAStyle()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());
        var weaponIds = ReadRows(ItemsFile(WeaponsFile)).Select(row => row.GetProperty(IdKey).GetInt32()).ToList();

        weaponIds.Should().NotBeEmpty();
        weaponIds.Should().OnlyContain(id => catalog.StyleOf(id) != WeaponStyle.None);
    }

    [Fact]
    public void EveryShippedEquipmentPieceHasATier()
    {
        foreach (var file in EquipmentFiles)
        {
            foreach (var row in ReadRows(ItemsFile(file)))
            {
                var id = row.GetProperty(IdKey).GetInt32();
                row.TryGetProperty(TierKey, out var tier).Should().BeTrue($"item {id} in {file} needs a tier");
                tier.ValueKind.Should().Be(JsonValueKind.Number);
                tier.GetInt32().Should().BeInRange(FirstTier, LastTier, $"item {id} in {file}");
            }
        }
    }

    [Fact]
    public void EveryShippedRemapPointsFromARemovedItemToACatalogItem()
    {
        var catalog = ContentCatalog.Load(CatalogDirectory());
        var remaps = ReadRows(Path.Combine(CatalogDirectory(), RemapFile));

        remaps.Should().NotBeEmpty();
        foreach (var remap in remaps)
        {
            var from = remap.GetProperty(FromKey).GetInt32();
            var to = remap.GetProperty(ToKey).GetInt32();
            catalog.ItemIds.Should().NotContain(from);
            if (to != RemovedItem)
                catalog.ItemIds.Should().Contain(to, $"item {from} is remapped to it");
        }
    }

    [Theory]
    [InlineData(CatalogClass.Warrior)]
    public void AClassSkillEitherHelpsItselfOrStrikesOneEnemy(CatalogClass owner)
    {
        var morals = SkillMorals();
        var skills = ContentCatalog.Load(CatalogDirectory()).Skills.Values.Where(skill => skill.Class == owner).ToList();

        skills.Should().NotBeEmpty();
        foreach (var skill in skills)
            MoralOf(skill, morals).Should().BeOneOf([SkillMoral.Self, SkillMoral.Enemy, SkillMoral.PartyAll], $"skill {skill.Id} must not reach a crowd");
    }

    [Fact]
    public void AWarriorStrikeStaysWithinItsPowerCapsAndHellBladeHitsHardest()
    {
        var strikes = ContentCatalog.Load(CatalogDirectory()).Skills.Values
            .Where(skill => skill.Class == CatalogClass.Warrior && skill.Strike != null)
            .ToList();
        var blade = strikes.Where(skill => skill.Chain == WarriorBladeChain).OrderBy(skill => skill.Requirement).ToList();

        strikes.Should().OnlyContain(skill => skill.Strike!.Hit <= StrikeHitCap && skill.Strike.TrueDamage <= TrueDamageCap);
        strikes.Where(skill => skill.Requirement < LateStrikeLevel)
            .Should().OnlyContain(skill => skill.Strike!.Hit <= EarlyStrikeHitCap, "early strikes stay modest");
        blade.Select(skill => skill.Strike!.Hit).Should().BeInAscendingOrder();
        blade.Select(skill => skill.Strike!.TrueDamage).Should().BeInAscendingOrder();
        var hellBlade = blade[^1];
        hellBlade.Requirement.Should().Be(TopLevel);
        strikes.Should().OnlyContain(skill =>
            skill.Strike!.Hit <= hellBlade.Strike!.Hit && skill.Strike.TrueDamage <= hellBlade.Strike!.TrueDamage);
    }

    [Fact]
    public void TheWarriorKitHasItsPlannedShape()
    {
        var warrior = ContentCatalog.Load(CatalogDirectory()).Skills.Values
            .Where(skill => skill.Class == CatalogClass.Warrior)
            .ToList();
        var attack = warrior.Where(skill => skill.Style == WeaponStyle.WarriorAttack).ToList();

        attack.Count(skill => skill.Side == CatalogSide.Left && skill.Strike != null).Should().Be(AttackColumnSize);
        attack.Count(skill => skill.Side == CatalogSide.Right).Should().Be(AttackColumnSize);
        attack.Count(skill => skill.CooldownGroup == WarriorSupportGroup).Should().Be(AttackColumnSize - 1, "Binding stays out of the lock");
        warrior.Count(skill => skill.Style == WeaponStyle.WarriorDefence).Should().Be(DefenceSkills);
        warrior.Count(skill => skill.Page == CatalogSkillPage.Mastery).Should().Be(MasterySkills);
    }

    [Theory]
    [InlineData(CatalogClass.Warrior)]
    public void AClassMasteryNeverAttacks(CatalogClass owner)
    {
        var morals = SkillMorals();

        ContentCatalog.Load(CatalogDirectory()).Skills.Values
            .Where(skill => skill.Class == owner && skill.Page == CatalogSkillPage.Mastery)
            .Select(skill => MoralOf(skill, morals)).Should().OnlyContain(moral => moral == SkillMoral.Self || moral == SkillMoral.PartyAll);
    }

    private static SkillMoral MoralOf(CatalogSkill skill, Dictionary<int, SkillMoral> retail) =>
        skill.Curse != null ? SkillMoral.Enemy
        : skill.Buff?.Party == true ? SkillMoral.PartyAll
        : retail[skill.Id];

    private static Dictionary<int, SkillMoral> SkillMorals() =>
        ReadRows(Path.Combine(SeedDirectory(), MagicFile)).ToDictionary(
            row => row.GetProperty(IdKey).GetInt32(),
            row => (SkillMoral)row.GetProperty(MoralKey).GetInt32());

    private static List<JsonElement> ReadRows(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        return document.RootElement.EnumerateArray().Select(row => row.Clone()).ToList();
    }

    private static string ItemsFile(string file) =>
        Path.Combine(CatalogDirectory(), ContentCatalog.ItemsFolder, file);

    private static string SeedDirectory([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine([Path.GetDirectoryName(source)!, .. SeedDataPath]));

    private static string CatalogDirectory([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine([Path.GetDirectoryName(source)!, .. CatalogPath]));
}
