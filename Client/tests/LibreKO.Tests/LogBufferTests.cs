using Xunit;

namespace LibreKO.Tests;

public class LogBufferTests
{
    private const int Capacity = 5;
    private const char Break = '\n';

    private sealed class LabelModel
    {
        private List<string> _paragraphs = [""];
        public int Rebuilds;

        public string Text => string.Join(Break, _paragraphs);

        public void Apply(LogUpdate update)
        {
            if (update.Rebuild != null)
            {
                _paragraphs = [.. update.Rebuild.Split(Break)];
                Rebuilds++;
                return;
            }
            for (int i = 0; i < update.RemoveParagraphs; i++)
                _paragraphs.RemoveAt(0);
            var parts = update.Append.Split(Break);
            _paragraphs[^1] += parts[0];
            _paragraphs.AddRange(parts.Skip(1));
        }
    }

    private static string Expected(List<string> lines) => string.Join(Break, lines.TakeLast(Capacity));

    [Fact]
    public void NothingIsPendingUntilALineArrives()
    {
        var log = new LogBuffer(Capacity);
        Assert.False(log.Dirty);

        log.Add("a");

        Assert.True(log.Dirty);
    }

    [Fact]
    public void LinesAddedBetweenFlushesArriveTogether()
    {
        var log = new LogBuffer(Capacity);
        var label = new LabelModel();
        label.Apply(log.TakeUpdate());
        log.Add("a");
        label.Apply(log.TakeUpdate());
        log.Add("b");
        log.Add("c");

        label.Apply(log.TakeUpdate());

        Assert.Equal("a\nb\nc", label.Text);
        Assert.False(log.Dirty);
    }

    [Fact]
    public void AFullLogTrimsTheOldestLinesWithoutRebuilding()
    {
        var log = new LogBuffer(Capacity);
        var label = new LabelModel();
        var lines = new List<string>();
        for (int i = 0; i < 20; i++)
        {
            lines.Add($"line {i}");
            log.Add(lines[^1]);
            label.Apply(log.TakeUpdate());
        }

        Assert.Equal(Expected(lines), label.Text);
        Assert.Equal(0, label.Rebuilds);
    }

    [Fact]
    public void AHiddenLogCatchesUpWithOneRebuildAndStaysBounded()
    {
        var log = new LogBuffer(Capacity);
        var label = new LabelModel();
        var lines = new List<string>();
        for (int i = 0; i < 1000; i++)
        {
            lines.Add($"line {i}");
            log.Add(lines[^1]);
        }

        var update = log.TakeUpdate();
        label.Apply(update);

        Assert.NotNull(update.Rebuild);
        Assert.Equal(Expected(lines), label.Text);
    }

    [Fact]
    public void MultiParagraphLinesAreRebuiltInsteadOfCutInHalf()
    {
        var log = new LogBuffer(Capacity);
        var label = new LabelModel();
        var lines = new List<string>();
        var random = new Random(99);
        for (int i = 0; i < 400; i++)
        {
            lines.Add(random.Next(4) == 0 ? $"[color=#fff]multi {i}\nsecond[/color]" : $"line {i}");
            log.Add(lines[^1]);
            if (random.Next(3) == 0) label.Apply(log.TakeUpdate());
        }
        label.Apply(log.TakeUpdate());

        Assert.Equal(Expected(lines), label.Text);
    }
}
