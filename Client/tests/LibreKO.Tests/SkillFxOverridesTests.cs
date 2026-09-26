using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class SkillFxOverridesTests
{
    private const string Table = """
    {"109515":{"selfFx1":"o_cast_fire","selfPart1":-1,"selfFx2":null,"selfPart2":-1,"flyingFx":"o_orb_fire",
               "targetFx":"o_spearhit","targetPart":-1},
     "109545":{"selfFx1":null,"selfPart1":-1,"selfFx2":null,"selfPart2":-1,"flyingFx":"o_lob_fire",
               "targetFx":"o_firefield_15","targetPart":255}}
    """;

    [Fact]
    public void ParsesEveryEntry()
    {
        var entries = SkillFxOverrides.Parse(Table);

        Assert.Equal(2, entries.Count);
        Assert.Equal("o_cast_fire", entries[109515].SelfFx1);
        Assert.Null(entries[109515].SelfFx2);
        Assert.Equal(255, entries[109545].TargetPart);
    }

    [Fact]
    public void ReplacesSelfAndTargetEffectsAndParts()
    {
        var skill = new SkillData.Skill { Id = 109515, SelfFx1 = "retail_cast", SelfFx2 = "retail_swing", TargetFx = "retail_hit", TargetPart = 3 };

        SkillFxOverrides.ApplyAll(new[] { skill }, SkillFxOverrides.Parse(Table));

        Assert.Equal("o_cast_fire", skill.SelfFx1);
        Assert.Null(skill.SelfFx2);
        Assert.Equal("o_spearhit", skill.TargetFx);
        Assert.Equal(-1, skill.TargetPart);
    }

    [Fact]
    public void FlightIsReplacedOnlyWhereTheSkillAlreadyFlies()
    {
        var entries = SkillFxOverrides.Parse(Table);
        var flying = new SkillData.Skill { Id = 109515, Type1 = MagicType.Aoe, FlyingFx = "retail_ball" };
        var ranged = new SkillData.Skill { Id = 109515, Type1 = MagicType.Ranged };
        var grounded = new SkillData.Skill { Id = 109545, Type1 = MagicType.Aoe };

        SkillFxOverrides.ApplyAll(new[] { flying, ranged, grounded }, entries);

        Assert.Equal("o_orb_fire", flying.FlyingFx);
        Assert.Equal("o_orb_fire", ranged.FlyingFx);
        Assert.Null(grounded.FlyingFx);
        Assert.False(grounded.HasFlyingStage);
    }

    [Fact]
    public void SkillsWithoutAnEntryKeepTheirEffects()
    {
        var monster = new SkillData.Skill { Id = 300001, TargetFx = "retail_breath" };

        SkillFxOverrides.ApplyAll(new[] { monster }, SkillFxOverrides.Parse(Table));

        Assert.Equal("retail_breath", monster.TargetFx);
    }

    [Fact]
    public void MonsterAndItemSkillsOutsideTheCatalogAreCovered()
    {
        var entries = SkillFxOverrides.Parse("""
        {"800610":{"selfFx1":"o_cast_fire_fire_2","selfPart1":-1,"targetFx":"o_mob_fire_bolt_t6","targetPart":-1},
         "490011":{"targetFx":"o_potion_heal_0","targetPart":-1}}
        """);
        var bolt = new SkillData.Skill { Id = 800610, Type1 = MagicType.DotHeal };
        var potion = new SkillData.Skill { Id = 490011, Type1 = MagicType.DotHeal };

        SkillFxOverrides.ApplyAll(new[] { bolt, potion }, entries);

        Assert.Equal("o_cast_fire_fire_2", bolt.SelfFx1);
        Assert.Equal("o_mob_fire_bolt_t6", bolt.TargetFx);
        Assert.Null(bolt.FlyingFx);
        Assert.Equal("o_potion_heal_0", potion.TargetFx);
    }

    [Fact]
    public void BrokenTableYieldsNoEntries()
    {
        Assert.Empty(SkillFxOverrides.Parse("{not json"));
    }
}
