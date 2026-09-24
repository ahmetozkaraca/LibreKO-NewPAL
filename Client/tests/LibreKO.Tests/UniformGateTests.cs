using Godot;
using Xunit;

namespace LibreKO.Tests;

public class UniformGateTests
{
    private const float Epsilon = 0.01f;

    [Fact]
    public void TheFirstValueAlwaysGoesOut()
    {
        var gate = new UniformGate(1, 0.25, 0.5f);
        gate.BeginFrame(0);

        Assert.True(gate.Offer(0, Vector4.One, Epsilon));
    }

    [Fact]
    public void SmallChangesWaitForTheNextTick()
    {
        var gate = new UniformGate(1, 0.25, 0.5f);
        gate.BeginFrame(0);
        gate.Offer(0, Vector4.Zero, Epsilon);

        gate.BeginFrame(0.1);
        Assert.False(gate.Offer(0, new Vector4(0.1f, 0f, 0f, 0f), Epsilon));

        gate.BeginFrame(0.3);
        Assert.True(gate.Offer(0, new Vector4(0.1f, 0f, 0f, 0f), Epsilon));
    }

    [Fact]
    public void ChangesBelowEpsilonNeverGoOut()
    {
        var gate = new UniformGate(1, 0.25, 0.5f);
        gate.BeginFrame(0);
        gate.Offer(0, Vector4.Zero, Epsilon);

        gate.BeginFrame(10);
        Assert.False(gate.Offer(0, new Vector4(0.005f, 0f, 0f, 0f), Epsilon));
    }

    [Fact]
    public void BigJumpsGoOutImmediately()
    {
        var gate = new UniformGate(1, 0.25, 0.5f);
        gate.BeginFrame(0);
        gate.Offer(0, Vector4.Zero, Epsilon);

        gate.BeginFrame(0.01);
        Assert.True(gate.Offer(0, new Vector4(1f, 0f, 0f, 0f), Epsilon));
    }

    [Fact]
    public void SlotsAreTrackedSeparately()
    {
        var gate = new UniformGate(2, 0.25, 0.5f);
        gate.BeginFrame(0);
        gate.Offer(0, Vector4.Zero, Epsilon);

        Assert.True(gate.Offer(1, Vector4.Zero, Epsilon));
    }
}
