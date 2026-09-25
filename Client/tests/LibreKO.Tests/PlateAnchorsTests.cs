using Godot;
using Xunit;

namespace LibreKO.Tests;

public class PlateAnchorsTests
{
    private static float[] SlotValues(PlateAnchors anchors, int slot) =>
        anchors.Values.Slice(slot * PlateAnchors.Floats, PlateAnchors.Floats).ToArray();

    [Fact]
    public void ADrivenPlateCarriesItsAnchorAndAlphaUntilTheFrameEnds()
    {
        var anchors = new PlateAnchors();
        int slot = anchors.Allocate();

        anchors.Drive(slot, new Vector3(1f, 2f, 3f), 0.5f);
        Assert.Equal(new[] { 1f, 2f, 3f, 0.5f }, SlotValues(anchors, slot));

        anchors.EndFrame();
        Assert.Equal(new float[PlateAnchors.Floats], SlotValues(anchors, slot));
    }

    [Fact]
    public void InvisibleOrUnregisteredPlatesWriteNothing()
    {
        var anchors = new PlateAnchors();
        int slot = anchors.Allocate();

        anchors.Drive(slot, Vector3.One, 0f);
        anchors.Drive(-1, Vector3.One, 1f);

        Assert.All(anchors.Values.ToArray(), v => Assert.Equal(0f, v));
    }

    [Fact]
    public void FreedSlotsAreClearedAndReused()
    {
        var anchors = new PlateAnchors();
        int first = anchors.Allocate();
        int second = anchors.Allocate();
        anchors.Drive(first, Vector3.One, 1f);

        anchors.Free(first);

        Assert.Equal(new float[PlateAnchors.Floats], SlotValues(anchors, first));
        Assert.Equal(first, anchors.Allocate());
        Assert.Equal(second + 1, anchors.Allocate());
        Assert.Equal(second + 2, anchors.Used);
    }

    [Fact]
    public void TheTextureGrowsByWholeRowsAndKeepsEarlierAnchors()
    {
        var anchors = new PlateAnchors();
        for (int i = 0; i < PlateAnchors.RowSlots; i++) anchors.Allocate();
        anchors.Drive(0, new Vector3(4f, 5f, 6f), 1f);
        Assert.Equal(1, anchors.Rows);

        int next = anchors.Allocate();

        Assert.Equal(PlateAnchors.RowSlots, next);
        Assert.Equal(2, anchors.Rows);
        Assert.Equal(anchors.Rows * PlateAnchors.RowSlots * PlateAnchors.Floats, anchors.Values.Length);
        Assert.Equal(anchors.Values.Length * sizeof(float), anchors.Bytes.Length);
        Assert.Equal(new[] { 4f, 5f, 6f, 1f }, SlotValues(anchors, 0));
    }
}
