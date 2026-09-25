using Godot;
using Xunit;

namespace LibreKO.Tests;

public class PlateAtlasLayoutTests
{
    private const int Width = 256;
    private const int Height = 64;
    private const int Row = 20;

    [Fact]
    public void AllocationsFillARowBeforeTheNext()
    {
        var layout = new PlateAtlasLayout(Width, Height, Row);

        Assert.True(layout.TryAllocate(100, out var first));
        Assert.True(layout.TryAllocate(100, out var second));
        Assert.True(layout.TryAllocate(100, out var third));

        Assert.Equal(new Rect2I(0, 0, 112, Row), first);
        Assert.Equal(new Rect2I(112, 0, 112, Row), second);
        Assert.Equal(new Rect2I(0, Row, 112, Row), third);
    }

    [Fact]
    public void AFreedCellIsReused()
    {
        var layout = new PlateAtlasLayout(Width, Height, Row);
        layout.TryAllocate(100, out var first);
        layout.TryAllocate(100, out _);

        layout.Free(first);

        Assert.True(layout.TryAllocate(90, out var again));
        Assert.Equal(first.Position, again.Position);
    }

    [Fact]
    public void AFullAtlasAndAnOversizedTextAreRefused()
    {
        var layout = new PlateAtlasLayout(Width, Height, Row);
        Assert.Equal(Height / Row, layout.Rows);
        for (int i = 0; i < layout.Rows; i++) Assert.True(layout.TryAllocate(Width, out _));

        Assert.False(layout.TryAllocate(PlateAtlasLayout.CellPx, out _));
        Assert.False(new PlateAtlasLayout(Width, Height, Row).TryAllocate(Width + 1, out _));
    }

    [Fact]
    public void ResetFreesEverything()
    {
        var layout = new PlateAtlasLayout(Width, Height, Row);
        for (int i = 0; i < layout.Rows; i++) layout.TryAllocate(Width, out _);

        layout.Reset();

        Assert.True(layout.TryAllocate(Width, out var rect));
        Assert.Equal(Vector2I.Zero, rect.Position);
    }
}
