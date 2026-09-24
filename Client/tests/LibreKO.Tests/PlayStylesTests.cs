using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class PlayStylesTests
{
    private const int Defence = 1, Attack = 2;
    private const int Stroke = 101001, Slash = 101003, Hash = 105500, Defense = 101007, Scream = 106802;
    private const byte Blade = 1;
    private const int ScreamLevel = 62;
    private const byte AttackUsable = 1 << 1;

    private static PlayStyles Warrior()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Stroke, PlayStyles.Page.Basic, 0, 1, PlayStyles.NoChain),
            new PlayStyles.Entry(Defense, PlayStyles.Page.Style, Defence, 1, PlayStyles.NoChain),
            new PlayStyles.Entry(Slash, PlayStyles.Page.Style, Attack, 1, Blade),
            new PlayStyles.Entry(Hash, PlayStyles.Page.Style, Attack, 5, Blade),
            new PlayStyles.Entry(Scream, PlayStyles.Page.Mastery, 0, ScreamLevel, PlayStyles.NoChain),
        });
        return styles;
    }

    [Fact]
    public void PagesFollowBasicThenBothStylesThenMastery()
    {
        var pages = Warrior().Pages(70, mastered: true);

        Assert.Equal(new[] { "Basic", "Defence", "Attack", "Mastery" }, pages.ConvertAll(page => page.Label));
        Assert.Equal(new[] { Hash }, pages[2].SkillIds);
    }

    [Theory]
    [InlineData(1, Slash)]
    [InlineData(4, Slash)]
    [InlineData(5, Hash)]
    [InlineData(80, Hash)]
    public void AChainShowsItsHighestOpenRank(int level, int shown)
    {
        var styles = Warrior();

        Assert.Equal(shown, styles.CurrentRank(Slash, level, mastered: false));
        Assert.Equal(shown, styles.CurrentRank(Hash, level, mastered: false));
        Assert.Equal(Defense, styles.CurrentRank(Defense, level, mastered: false));
    }

    [Fact]
    public void AStyleSkillIsUsableOnlyWhileTheServerSaysSo()
    {
        var styles = Warrior();
        styles.TryGet(Hash, out var hash);
        styles.TryGet(Defense, out var defense);
        styles.TryGet(Stroke, out var stroke);

        styles.ApplyState(Attack, AttackUsable);

        Assert.True(styles.IsUsable(hash));
        Assert.False(styles.IsUsable(defense));
        Assert.True(styles.IsUsable(stroke));
    }

    [Theory]
    [InlineData(ScreamLevel - 1, true, false)]
    [InlineData(ScreamLevel, false, false)]
    [InlineData(ScreamLevel, true, true)]
    public void MasterySkillsNeedAMasterAndTheirLevel(int level, bool mastered, bool unlocked)
    {
        Warrior().TryGet(Scream, out var scream);

        Assert.Equal(unlocked, PlayStyles.IsUnlocked(scream, level, mastered));
    }

    [Fact]
    public void AStanceChangeIsReportedOnlyWhenTheActiveStyleChanges()
    {
        var styles = Warrior();

        Assert.True(styles.ApplyState(Attack, AttackUsable));
        Assert.False(styles.ApplyState(Attack, 0));
        Assert.Equal(0, styles.UsableStyles);
        Assert.True(styles.ApplyState(Defence, 0));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(6, 1)]
    [InlineData(7, 0)]
    [InlineData(0, -1)]
    public void EachClassHasTwoStyleSlots(int style, int slot)
    {
        Assert.Equal(slot, PlayStyles.SlotOf(style));
    }

    [Fact]
    public void ServerValuesReplaceTheRetailSkillText()
    {
        var skill = new SkillData.Skill { Id = Hash, Name = "Hinder", Desc = "[Passive]", Msp = 0, Recast = 0 };

        skill.ApplyServerValues(4, 30, 300, 20, 0, "", "Raises your defense.");

        Assert.Equal("Hinder", skill.Name);
        Assert.Equal("Raises your defense.", skill.Desc);
        Assert.Equal(30, skill.Msp);
        Assert.Equal(300, skill.Recast);
        Assert.Equal(20, skill.Duration);
        Assert.Equal(4, skill.Type1);
    }
}
