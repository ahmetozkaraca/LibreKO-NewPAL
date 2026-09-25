using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CrowdPoseSampleTests
{
    private const float Near = EntityLod.AnimFullRange / 2f;
    private const double Soon = EntityLod.ThrottledStep / 4;

    [Fact]
    public void NearCharactersInViewAreSampledEveryFrame()
    {
        Assert.True(EntityVisualRules.PoseSampleDue(Near * Near, inView: true, Soon));
    }

    [Fact]
    public void CharactersOutOfViewAreSampledAtTheThrottledStep()
    {
        Assert.False(EntityVisualRules.PoseSampleDue(Near * Near, inView: false, Soon));
        Assert.True(EntityVisualRules.PoseSampleDue(Near * Near, inView: false, EntityLod.ThrottledStep));
    }

    [Fact]
    public void FarCharactersInViewKeepTheThrottledStep()
    {
        float far = EntityLod.AnimFullRange * 2f;
        Assert.False(EntityVisualRules.PoseSampleDue(far * far, inView: true, Soon));
        Assert.True(EntityVisualRules.PoseSampleDue(far * far, inView: true, EntityLod.ThrottledStep));
    }
}
