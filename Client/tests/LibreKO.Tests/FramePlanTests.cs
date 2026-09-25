using System.Collections.Generic;
using Xunit;

namespace LibreKO.Tests;

public class FramePlanTests
{
    [Fact]
    public void StepsRunInPhaseOrderAndKeepTheirOrderInsideAPhase()
    {
        var ran = new List<string>();
        var plan = new FramePlan()
            .Add(FramePhase.Screen, () => ran.Add("hud"))
            .Add(FramePhase.Entities, () => ran.Add("entities"))
            .Add(FramePhase.Input, () => ran.Add("input"))
            .Add(FramePhase.Camera, () => ran.Add("camera"))
            .Add(FramePhase.Motor, () => ran.Add("motor"))
            .Add(FramePhase.Entities, () => ran.Add("combat"));
        plan.Seal();

        plan.Run();

        Assert.Equal(new[] { "input", "motor", "camera", "entities", "combat", "hud" }, ran);
    }

    [Fact]
    public void RunningTwiceRepeatsTheSamePlan()
    {
        int count = 0;
        var plan = new FramePlan().Add(FramePhase.Motor, () => count++);
        plan.Seal();
        plan.Run();
        plan.Run();
        Assert.Equal(2, count);
    }

    [Fact]
    public void PinnedFrameClockHoldsItsValue()
    {
        FrameClock.Pin(12.5);
        Assert.Equal(12.5, FrameClock.Now);
        FrameClock.Pin(13.0);
        Assert.Equal(13.0, FrameClock.Now);
        FrameClock.Release();
    }

    [Fact]
    public void BuffTimerShowsMinutesThenSeconds()
    {
        Assert.Equal("2M", BuffTimer.Text(BuffTimer.Key(90)));
        Assert.Equal("60S", BuffTimer.Text(BuffTimer.Key(59.6)));
        Assert.Equal("5S", BuffTimer.Text(BuffTimer.Key(4.5)));
        Assert.Equal(BuffTimer.Key(12.2), BuffTimer.Key(11.8));
        Assert.True(BuffTimer.Expiring(BuffTimer.ExpiringSeconds));
        Assert.False(BuffTimer.Expiring(BuffTimer.ExpiringSeconds + 0.1));
    }

    [Fact]
    public void ClampKeepsPanelsInsideTheViewport()
    {
        var viewport = new Godot.Vector2(800, 600);
        var size = new Godot.Vector2(100, 50);
        Assert.Equal(new Godot.Vector2(ScreenBounds.Margin, ScreenBounds.Margin),
            ScreenBounds.ClampToViewport(new Godot.Vector2(-20, -20), size, viewport));
        Assert.Equal(new Godot.Vector2(800 - 100 - ScreenBounds.Margin, 600 - 50 - ScreenBounds.Margin),
            ScreenBounds.ClampToViewport(new Godot.Vector2(900, 900), size, viewport));
        Assert.Equal(new Godot.Vector2(200, 100), ScreenBounds.ClampToViewport(new Godot.Vector2(200, 100), size, viewport));
    }
}
