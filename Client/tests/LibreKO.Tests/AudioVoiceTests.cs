using Xunit;

namespace LibreKO.Tests;

public class AudioVoiceTests
{
    private const int Sound = 7;

    [Fact]
    public void ASoundIsNotRestartedWithinTheRepeatWindow()
    {
        var admission = new SoundAdmission();

        Assert.True(admission.Admit(Sound, 4, 1.0));
        Assert.False(admission.Admit(Sound, 4, 1.0 + SoundAdmission.MinRepeatSeconds / 2));
        Assert.True(admission.Admit(Sound, 4, 1.0 + SoundAdmission.MinRepeatSeconds));
        Assert.True(admission.Admit(Sound + 1, 4, 1.0));
    }

    [Fact]
    public void TheInstanceCapHoldsUntilAVoiceIsReleased()
    {
        var admission = new SoundAdmission();
        Assert.True(admission.Admit(Sound, 1, 0.0));

        Assert.False(admission.Admit(Sound, 1, 1.0));
        admission.Release(Sound);
        Assert.True(admission.Admit(Sound, 1, 2.0));
    }

    [Fact]
    public void ABusySlotIsSkippedUntilItFinishes()
    {
        var admission = new SoundAdmission();
        var slots = new VoiceSlots();
        int first = slots.Add();
        int second = slots.Add();
        slots.Occupy(first, Sound, 10.0);

        Assert.Equal(second, slots.Take(1.0, admission));
        slots.Occupy(second, Sound + 1, 10.0);
        Assert.Equal(-1, slots.Take(1.0, admission));

        Assert.Equal(Sound, slots.Free(first));
        Assert.Equal(first, slots.Take(1.0, admission));
    }

    [Fact]
    public void AVoiceWhoseFinishWasMissedIsReclaimedAfterItsLength()
    {
        var admission = new SoundAdmission();
        var slots = new VoiceSlots();
        int slot = slots.Add();
        Assert.True(admission.Admit(Sound, 1, 0.0));
        slots.Occupy(slot, Sound, 2.0);

        Assert.Equal(-1, slots.Take(1.0, admission));
        Assert.Equal(slot, slots.Take(2.0, admission));
        Assert.True(admission.Admit(Sound, 1, 2.0));
    }

    [Fact]
    public void OnlyAFewVoicesStartPerFrame()
    {
        var admission = new SoundAdmission();
        for (int i = 0; i < SoundAdmission.StartsPerFrame; i++) Assert.True(admission.Admit(Sound + i, 4, 0.0));

        Assert.False(admission.Admit(Sound + 100, 4, 0.0));
        admission.BeginFrame();
        Assert.True(admission.Admit(Sound + 100, 4, 0.0));
    }
}

public class PendingPlaysTests
{
    private const double Start = 10.0;

    [Fact]
    public void APlayRequestedWhileLoadingFiresWhenTheLoadFinishesInTime()
    {
        var plays = new PendingPlays<int>();
        plays.Add("hit.ogg", 1, Start);
        plays.Add("other.ogg", 2, Start);

        var fresh = new List<int>();
        plays.Take("hit.ogg", Start + PendingPlays<int>.FreshSeconds / 2, fresh);

        Assert.Equal(new[] { 1 }, fresh);
        Assert.Equal(1, plays.Count);
    }

    [Fact]
    public void APlayWhoseLoadTookTooLongIsDropped()
    {
        var plays = new PendingPlays<int>();
        plays.Add("hit.ogg", 1, Start);

        var fresh = new List<int>();
        plays.Take("hit.ogg", Start + PendingPlays<int>.FreshSeconds * 2, fresh);

        Assert.Empty(fresh);
        Assert.Equal(0, plays.Count);
    }

    [Fact]
    public void EveryQueuedPlayOfAFileFiresInRequestOrder()
    {
        var plays = new PendingPlays<int>();
        plays.Add("hit.ogg", 1, Start);
        plays.Add("hit.ogg", 2, Start);

        var fresh = new List<int>();
        plays.Take("hit.ogg", Start, fresh);

        Assert.Equal(new[] { 1, 2 }, fresh);
    }

    [Fact]
    public void TheQueueIsBoundedAndStalePlaysMakeRoom()
    {
        var plays = new PendingPlays<int>();
        for (int i = 0; i < PendingPlays<int>.Capacity; i++) Assert.True(plays.Add("hit.ogg", i, Start));

        Assert.False(plays.Add("hit.ogg", -1, Start));
        Assert.True(plays.Add("hit.ogg", -1, Start + PendingPlays<int>.FreshSeconds * 2));
        Assert.Equal(1, plays.Count);
    }
}
