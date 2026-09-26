using System.Collections.Generic;
using Xunit;

namespace LibreKO.Tests;

public class FxSourcesTests
{
    [Fact]
    public void OriginalLibraryWinsWhenBothHaveTheEffect()
    {
        var present = new HashSet<string> { "res://assets/original/fx/heal.json", "res://assets/fx/heal.json" };

        Assert.Equal("res://assets/original/fx/heal.json", FxSources.Resolve("heal.json", present.Contains));
    }

    [Fact]
    public void RetailLibraryServesEffectsWeDidNotReplace()
    {
        var present = new HashSet<string> { "res://assets/fx/monster_breath.json" };

        Assert.Equal("res://assets/fx/monster_breath.json", FxSources.Resolve("monster_breath.json", present.Contains));
    }

    [Fact]
    public void MissingEffectResolvesToNothing()
    {
        Assert.Null(FxSources.Resolve("nothing.json", _ => false));
    }

    [Fact]
    public void OnlyOriginalPathsAreLoadedRaw()
    {
        Assert.True(FxSources.IsOriginal("res://assets/original/fx/tex/o_glow_fire.png"));
        Assert.False(FxSources.IsOriginal("res://assets/fx/tex/o_glow_fire.png"));
    }

    [Fact]
    public void OriginalIdsOverrideRetailIdsAndKeepTheRest()
    {
        var merged = FxSources.MergeIds(
            new Dictionary<int, string> { [13042] = "o_sleep" },
            new Dictionary<int, string> { [13042] = "retail_sleep", [10001] = "arrow" });

        Assert.Equal("o_sleep", merged[13042]);
        Assert.Equal("arrow", merged[10001]);
    }
}
