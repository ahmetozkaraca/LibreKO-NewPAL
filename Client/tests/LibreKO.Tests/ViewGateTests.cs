using Godot;
using Xunit;

namespace LibreKO.Tests;

public class ViewGateTests
{
    private const double Idle = 0.25;
    private static readonly Vector2 Mouse = new(100f, 200f);
    private static readonly Transform3D Camera = new(Basis.Identity, new Vector3(1f, 2f, 3f));

    [Fact]
    public void TheFirstLookAlwaysRefreshes() =>
        Assert.True(new ViewGate(Idle).ShouldRefresh(Mouse, Camera, 0));

    [Fact]
    public void AStillViewDoesNotRefreshUntilTheIdleIntervalPasses()
    {
        var gate = new ViewGate(Idle);
        gate.ShouldRefresh(Mouse, Camera, 0);

        Assert.False(gate.ShouldRefresh(Mouse, Camera, 0.1));
        Assert.True(gate.ShouldRefresh(Mouse, Camera, 0.3));
    }

    [Fact]
    public void MovingTheMouseRefreshes()
    {
        var gate = new ViewGate(Idle);
        gate.ShouldRefresh(Mouse, Camera, 0);

        Assert.True(gate.ShouldRefresh(Mouse + Vector2.Right, Camera, 0.01));
    }

    [Fact]
    public void MovingTheCameraRefreshes()
    {
        var gate = new ViewGate(Idle);
        gate.ShouldRefresh(Mouse, Camera, 0);

        Assert.True(gate.ShouldRefresh(Mouse, Camera.Translated(Vector3.Forward), 0.01));
    }

    [Fact]
    public void InvalidatingForcesARefresh()
    {
        var gate = new ViewGate(Idle);
        gate.ShouldRefresh(Mouse, Camera, 0);
        gate.Invalidate();

        Assert.True(gate.ShouldRefresh(Mouse, Camera, 0.01));
    }
}
