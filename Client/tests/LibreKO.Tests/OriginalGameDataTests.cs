using System.Runtime.CompilerServices;
using System.Text.Json;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class OriginalGameDataTests
{
    private const string ResourcePrefix = "res://";
    private const int FirstMonsterSkill = 800000;
    private const int LastMonsterSkill = 800999;

    private static readonly string[] ItemKeys =
    [
        "name", "desc", "cat", "kind", "race", "slot", "class", "damage", "delay", "range", "weight", "buyPrice",
        "saleType", "ac", "countable", "effect1", "effect2", "reqLevel", "reqLevelMax", "reqCls", "itemType",
        "grade", "duration", "maxHp", "str", "fireR",
    ];

    private static readonly string[] SkillKeys =
    [
        "name", "desc", "type1", "type2", "moral", "msp", "itemGroup", "useItem", "cast", "recast", "range", "effect",
    ];

    private static readonly Lazy<Dictionary<string, JsonElement>> Items = new(() => Rows(GameDataFiles.Items));
    private static readonly Lazy<Dictionary<string, JsonElement>> Skills = new(() => Rows(GameDataFiles.Skills));

    private static string ClientRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static Dictionary<string, JsonElement> Rows(string resource)
    {
        var path = Path.Combine(ClientRoot(), resource[ResourcePrefix.Length..]);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateObject()
            .Where(property => int.TryParse(property.Name, out _))
            .ToDictionary(property => property.Name, property => property.Value.Clone());
    }

    [Fact]
    public void EveryItemCarriesTheFieldsTheLoaderReadsAndLeavesIconsToTheArt()
    {
        Assert.NotEmpty(Items.Value);
        foreach (var (id, item) in Items.Value)
        {
            foreach (var key in ItemKeys)
                Assert.True(item.TryGetProperty(key, out _), $"item {id} lacks {key}");
            foreach (var key in GameDataFiles.LegacyItemKeys)
                Assert.False(item.TryGetProperty(key, out _), $"item {id} carries {key}, which the art provides");
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("name").GetString()), $"item {id} has no name");
        }
    }

    [Fact]
    public void EverySkillCarriesItsRulesAndLeavesEffectsToTheArt()
    {
        Assert.NotEmpty(Skills.Value);
        foreach (var (id, skill) in Skills.Value)
        {
            foreach (var key in SkillKeys)
                Assert.True(skill.TryGetProperty(key, out _), $"skill {id} lacks {key}");
            foreach (var key in GameDataFiles.LegacySkillKeys)
                Assert.False(skill.TryGetProperty(key, out _), $"skill {id} carries {key}, which the effects provide");
        }
    }

    [Fact]
    public void AnUpgradedItemNamesItsGradeTheWayTheInventoryReadsIt()
    {
        foreach (var (id, item) in Items.Value)
        {
            ItemData.SplitUpgrade(item.GetProperty("name").GetString()!, out var plus);
            Assert.True(plus == item.GetProperty("grade").GetInt32(), $"item {id} shows +{plus}");
        }
    }

    [Fact]
    public void EveryUsableItemPointsAtAnItemSkillThatSpendsIt()
    {
        var usable = Items.Value.Where(pair => pair.Value.GetProperty("effect1").GetInt32() != 0).ToList();

        Assert.NotEmpty(usable);
        foreach (var (id, item) in usable)
        {
            var skillId = item.GetProperty("effect1").GetInt32();
            Assert.True(skillId >= SkillPage.UsableItemFirstId, $"item {id} uses skill {skillId}");
            Assert.True(Skills.Value.TryGetValue(skillId.ToString(), out var skill), $"item {id} uses missing skill {skillId}");
            Assert.Equal(int.Parse(id), skill.GetProperty("useItem").GetInt32());
        }
    }

    [Fact]
    public void PotionsHealThroughTheirSkill()
    {
        var potions = Skills.Value.Values.Where(skill =>
            skill.GetProperty("useItem").GetInt32() != 0 && skill.GetProperty("type1").GetInt32() == MagicType.DotHeal).ToList();

        Assert.NotEmpty(potions);
        Assert.All(potions, skill =>
        {
            Assert.Contains(skill.GetProperty("directType").GetInt32(), new[] { HealTarget.Hp, HealTarget.Mp });
            Assert.True(skill.GetProperty("firstDamage").GetInt32() > 0);
        });
    }

    [Fact]
    public void MonsterSkillsStayOutOfEveryClassPage()
    {
        var monster = Skills.Value.Keys.Select(int.Parse).Where(id => id is >= FirstMonsterSkill and <= LastMonsterSkill).ToList();

        Assert.NotEmpty(monster);
        Assert.All(monster, id => Assert.True(id >= SkillPage.UsableItemFirstId));
    }
}
