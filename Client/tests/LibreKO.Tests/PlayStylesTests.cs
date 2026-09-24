using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class PlayStylesTests
{
    private const int Defence = 1, Attack = 2;
    private const int Stroke = 101001, Defense = 101007, Hash = 105500, Scream = 106802;

    private static PlayStyles Warrior()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Stroke, PlayStyles.Page.Basic, 0, 1),
            new PlayStyles.Entry(Defense, PlayStyles.Page.Style, Defence, 0),
            new PlayStyles.Entry(Hash, PlayStyles.Page.Style, Attack, 5),
            new PlayStyles.Entry(Scream, PlayStyles.Page.Mastery, 0, 2),
        });
        styles.ApplyState(Defence, new[]
        {
            new PlayStyles.Progress(Defence, 12, 50, 100),
            new PlayStyles.Progress(Attack, 4, 0, 100),
        });
        return styles;
    }

    [Fact]
    public void PagesFollowBasicThenBothStylesThenMastery()
    {
        var pages = Warrior().Pages();

        Assert.Equal(new[] { "Basic", "Defence", "Attack", "Mastery" }, pages.ConvertAll(page => page.Label));
        Assert.Equal(new[] { Hash }, pages[2].SkillIds);
    }

    [Fact]
    public void StyleTabsComeFromTheLayoutBeforeAnyStateArrives()
    {
        var styles = new PlayStyles();
        styles.ApplyLayout(new[]
        {
            new PlayStyles.Entry(Stroke, PlayStyles.Page.Basic, 0, 1),
            new PlayStyles.Entry(Hash, PlayStyles.Page.Style, Attack, 5),
            new PlayStyles.Entry(Defense, PlayStyles.Page.Style, Defence, 0),
            new PlayStyles.Entry(Scream, PlayStyles.Page.Mastery, 0, 2),
        });

        var pages = styles.Pages();

        Assert.Equal(new[] { "Basic", "Defence", "Attack", "Mastery" }, pages.ConvertAll(page => page.Label));
    }

    [Fact]
    public void StyleSkillsFollowTheirStyleLevel()
    {
        var styles = Warrior();
        styles.TryGet(Hash, out var hash);

        Assert.False(styles.IsLearned(hash, 70, mastered: true));

        styles.ApplyState(Attack, new[] { new PlayStyles.Progress(Defence, 12, 0, 100), new PlayStyles.Progress(Attack, 5, 0, 100) });
        Assert.True(styles.IsLearned(hash, 70, mastered: true));
    }

    [Theory]
    [InlineData(61, true, false)]
    [InlineData(62, false, false)]
    [InlineData(62, true, true)]
    public void MasterySkillsNeedAMasterAboveLevelSixty(int level, bool mastered, bool learned)
    {
        var styles = Warrior();
        styles.TryGet(Scream, out var scream);

        Assert.Equal(learned, styles.IsLearned(scream, level, mastered));
    }

    [Fact]
    public void ASwapIsReportedOnlyWhenTheStyleInHandChanges()
    {
        var styles = Warrior();
        var same = new[] { new PlayStyles.Progress(Defence, 13, 0, 100), new PlayStyles.Progress(Attack, 4, 0, 100) };

        Assert.False(styles.ApplyState(Defence, same));
        Assert.True(styles.ApplyState(Attack, same));
        Assert.Equal(13, styles.LevelOf(Defence));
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
    public void ProgressShowsTheShareOfTheNextLevel()
    {
        Assert.Equal(0.5f, new PlayStyles.Progress(Defence, 3, 50, 100).Fraction);
        Assert.Equal(0f, new PlayStyles.Progress(Defence, 3, 50, 0).Fraction);
    }
}
