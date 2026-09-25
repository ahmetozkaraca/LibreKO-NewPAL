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
