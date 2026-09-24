using Godot;
using Xunit;

namespace LibreKO.Tests;

public class WalkableCellsTests
{
    [Fact]
    public void AFloorMarksTheCellsUnderIt()
    {
        var cells = new WalkableCells(100f, 4f);
        cells.AddTriangle(new Vector3(10f, 2f, 10f), new Vector3(18f, 2f, 10f), new Vector3(10f, 2f, 18f));

        Assert.True(cells.MayHaveFloor(12f, 12f));
        Assert.True(cells.MayHaveFloor(17.9f, 10.1f));
        Assert.False(cells.MayHaveFloor(40f, 40f));
    }

    [Fact]
    public void WallsDoNotCountAsFloors()
    {
        var cells = new WalkableCells(100f, 4f);
        cells.AddTriangle(new Vector3(10f, 0f, 10f), new Vector3(20f, 0f, 10f), new Vector3(10f, 10f, 10f));

        Assert.False(cells.MayHaveFloor(12f, 10f));
    }

    [Fact]
    public void FloorsCountWhicheverWayTheyAreWound()
    {
        var cells = new WalkableCells(100f, 4f);
        cells.AddTriangle(new Vector3(50f, 1f, 50f), new Vector3(50f, 1f, 58f), new Vector3(58f, 1f, 50f));

        Assert.True(cells.MayHaveFloor(52f, 52f));
    }

    [Fact]
    public void OutsideTheMapIsAlwaysProbed()
    {
        var cells = new WalkableCells(100f, 4f);

        Assert.True(cells.MayHaveFloor(-5f, 10f));
        Assert.True(cells.MayHaveFloor(10f, 500f));
    }
}
