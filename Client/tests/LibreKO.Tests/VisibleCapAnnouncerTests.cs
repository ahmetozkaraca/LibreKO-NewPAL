using LibreKO.Network;
using Xunit;

namespace LibreKO.Tests;

public class VisibleCapAnnouncerTests
{
    private const long MinInterval = 100;

    private sealed class Clock
    {
        public long Now = 1_000;
        public long Read() => Now;
    }

    [Fact]
    public void ACapIsAnnouncedOnceAtJoin()
    {
        var clock = new Clock();
        var announcer = new VisibleCapAnnouncer(clock.Read, MinInterval);
        announcer.Want(500);
        announcer.Restart();

        Assert.True(announcer.TryTake(out int cap));
        Assert.Equal(500, cap);
        Assert.False(announcer.TryTake(out _));
    }

    [Fact]
    public void RapidChangesAreSentAtMostOncePerIntervalAndTheLatestWins()
    {
        var clock = new Clock();
        var announcer = new VisibleCapAnnouncer(clock.Read, MinInterval);
        announcer.Want(500);
        announcer.Restart();
        announcer.TryTake(out _);

        announcer.Want(300);
        announcer.Want(200);
        Assert.False(announcer.TryTake(out _));

        clock.Now += MinInterval;
        Assert.True(announcer.TryTake(out int cap));
        Assert.Equal(200, cap);
    }

    [Fact]
    public void ANewSessionAnnouncesTheSameCapAgain()
    {
        var clock = new Clock();
        var announcer = new VisibleCapAnnouncer(clock.Read, MinInterval);
        announcer.Want(800);
        announcer.Restart();
        announcer.TryTake(out _);

        announcer.Restart();

        Assert.True(announcer.TryTake(out int cap));
        Assert.Equal(800, cap);
    }

    [Fact]
    public void NothingIsAnnouncedBeforeACapIsKnown()
    {
        var announcer = new VisibleCapAnnouncer(new Clock().Read, MinInterval);
        announcer.Restart();

        Assert.False(announcer.TryTake(out _));
    }
}
