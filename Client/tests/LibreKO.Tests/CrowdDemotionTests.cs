using LibreKO.Crowd;
using Xunit;

namespace LibreKO.Tests;

public class CrowdDemotionTests
{
    private static VisualFacts Detailed(bool transformed = false) =>
        new(EntityVisual.Detailed, ModelReady: true, Parked: false, transformed, HasAnim: true, Alpha: 1f);

    [Fact]
    public void AQueuedDemotionRunsOnlyForAnUnwantedPlainRig()
    {
        Assert.True(EntityVisualRules.Demotable(Detailed(), wantDetailed: false, hasRig: true, holdsRigAnim: false));
        Assert.False(EntityVisualRules.Demotable(Detailed(), wantDetailed: true, hasRig: true, holdsRigAnim: false));
        Assert.False(EntityVisualRules.Demotable(Detailed(), wantDetailed: false, hasRig: false, holdsRigAnim: false));
    }

    [Fact]
    public void ACharacterThatTransformedAfterQueuingKeepsItsRig()
    {
        Assert.False(EntityVisualRules.Demotable(Detailed(transformed: true), wantDetailed: false, hasRig: true, holdsRigAnim: true));
        Assert.False(EntityVisualRules.Demotable(Detailed(transformed: true), wantDetailed: false, hasRig: true, holdsRigAnim: false));
        Assert.False(EntityVisualRules.Demotable(Detailed(), wantDetailed: false, hasRig: true, holdsRigAnim: true));
    }
}
