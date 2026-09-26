using Godot;
using Xunit;

namespace LibreKO.Tests;

public class MotorRulesTests
{
    [Fact]
    public void MaskCombinesHeldKeys()
    {
        Assert.Equal(MoveKeys.Forward | MoveKeys.TurnRight, MotorRules.Mask(true, false, false, true));
        Assert.Equal(MoveKeys.None, MotorRules.Mask(false, false, false, false));
    }

    [Fact]
    public void PressedEdgeOnlyForNewlyHeldKeys()
    {
        Assert.True(MotorRules.PressedEdge(MoveKeys.Forward, MoveKeys.None));
        Assert.False(MotorRules.PressedEdge(MoveKeys.Forward, MoveKeys.Forward));
        Assert.False(MotorRules.PressedEdge(MoveKeys.None, MoveKeys.Forward));
        Assert.True(MotorRules.PressedEdge(MoveKeys.Forward | MoveKeys.TurnLeft, MoveKeys.Forward));
    }

    [Fact]
    public void TurningAloneIsNotWalking()
    {
        Assert.False(MotorRules.WalkHeld(MoveKeys.TurnLeft | MoveKeys.TurnRight));
        Assert.True(MotorRules.WalkHeld(MoveKeys.Backward));
    }

    [Fact]
    public void SpeedFollowsModeBuffGmAndRoot()
    {
        Assert.Equal(MotorRules.RunSpeed, MotorRules.Speed(false, true, 1f, false, false));
        Assert.Equal(MotorRules.WalkSpeed, MotorRules.Speed(true, true, 1f, false, false));
        Assert.Equal(MotorRules.WalkSpeed, MotorRules.Speed(false, false, 1f, false, false));
        Assert.Equal(MotorRules.RunSpeed * 1.5f * MotorRules.GmSpeedMult, MotorRules.Speed(false, true, 1.5f, true, false));
        Assert.Equal(0f, MotorRules.Speed(false, true, 1f, true, true));
    }

    [Fact]
    public void KeyTurnCancelsWhenBothHeld()
    {
        Assert.Equal(0f, MotorRules.KeyTurn(true, true));
        Assert.Equal(1f, MotorRules.KeyTurn(true, false));
        Assert.Equal(-1f, MotorRules.KeyTurn(false, true));
    }

    [Fact]
    public void TinyWishesAreDropped()
    {
        Assert.Equal(Vector3.Zero, MotorRules.Normalize(new Vector3(0.05f, 0f, 0f)));
        Assert.Equal(Vector3.Right, MotorRules.Normalize(new Vector3(3f, 0f, 0f)));
    }

    [Fact]
    public void SteeringIsLimitedPerStep()
    {
        var face = MotorRules.SteerToward(Vector3.Forward, Vector3.Right, 0.1f, out bool turning);
        Assert.True(turning);
        Assert.Equal(0.1f, Vector3.Forward.AngleTo(face), 3);

        var aligned = MotorRules.SteerToward(Vector3.Forward, Vector3.Forward, 0.1f, out bool still);
        Assert.False(still);
        Assert.Equal(Vector3.Forward, aligned);
    }

    [Fact]
    public void CameraRelativeForwardFollowsYaw()
    {
        var wish = MotorRules.CameraRelative(0f, new Vector2(0f, -1f));
        Assert.True(wish.IsEqualApprox(Vector3.Forward));
    }

    [Fact]
    public void ArrivalIgnoresHeight()
    {
        Assert.True(MotorRules.Arrived(new Vector3(0.05f, 5f, 0.05f)));
        Assert.False(MotorRules.Arrived(new Vector3(0.5f, 0f, 0f)));
    }

    [Fact]
    public void HeadingResendsOnlyPastThreshold()
    {
        Assert.True(MotorRules.HeadingChanged(10f, float.NaN));
        Assert.False(MotorRules.HeadingChanged(10f, 11f));
        Assert.True(MotorRules.HeadingChanged(10f, 30f));
        Assert.False(MotorRules.HeadingChanged(359.5f, 0.5f));
    }

    [Fact]
    public void PickPressMovesOnlyOnceHeldOrDragged()
    {
        var press = new Vector2(100f, 100f);
        Assert.False(MotorRules.PickHoldMoves(0.1, press, press + new Vector2(MotorRules.PickDragSlop, 0f)));
        Assert.True(MotorRules.PickHoldMoves(MotorRules.PickHoldMoveDelay, press, press));
        Assert.True(MotorRules.PickHoldMoves(0.0, press, press + new Vector2(MotorRules.PickDragSlop + 1f, 0f)));
    }

    [Fact]
    public void BlockedProgressIdlesThenGivesUp()
    {
        var blocked = new BlockedProgress();
        Assert.False(blocked.Step(0f, MotorRules.RunSpeed, 0.1, moving: true));
        Assert.True(blocked.Step(0f, MotorRules.RunSpeed, 0.1, moving: true));
        Assert.False(blocked.GiveUp);
        for (int i = 0; i < 6; i++) blocked.Step(0f, MotorRules.RunSpeed, 0.1, moving: true);
        Assert.True(blocked.GiveUp);

        Assert.False(blocked.Step(1f, MotorRules.RunSpeed, 0.1, moving: true));
        Assert.False(blocked.GiveUp);
    }

    [Fact]
    public void StandingStillIsNeverBlocked()
    {
        var blocked = new BlockedProgress();
        Assert.False(blocked.Step(0f, MotorRules.RunSpeed, 1.0, moving: false));
        Assert.False(blocked.Step(0f, 0f, 1.0, moving: true));
        Assert.False(blocked.GiveUp);
    }
}
