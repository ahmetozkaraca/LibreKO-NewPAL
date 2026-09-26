using System;
using Godot;

namespace LibreKO;

[Flags]
public enum MoveKeys
{
    None = 0,
    Forward = 1,
    Backward = 2,
    TurnLeft = 4,
    TurnRight = 8,
    Walk = Forward | Backward,
}

public static class MotorRules
{
    public const float WalkSpeed = 1.5f;
    public const float RunSpeed = 6.0f;
    public const float GmSpeedMult = 5.0f;
    public const float TurnSpeed = 2.2f;
    public const float PadTurnSpeed = 7.0f;
    public const float MinWishLengthSq = 0.01f;
    public const float ArriveRadius = 0.12f;
    public const float HeadingResendRadians = 0.2f;
    public const double PickHoldMoveDelay = 0.25;
    public const float PickDragSlop = 5f;

    public static MoveKeys Mask(bool forward, bool backward, bool turnLeft, bool turnRight) =>
        (forward ? MoveKeys.Forward : MoveKeys.None)
        | (backward ? MoveKeys.Backward : MoveKeys.None)
        | (turnLeft ? MoveKeys.TurnLeft : MoveKeys.None)
        | (turnRight ? MoveKeys.TurnRight : MoveKeys.None);

    public static bool PressedEdge(MoveKeys now, MoveKeys previous) => (now & ~previous) != MoveKeys.None;

    public static bool WalkHeld(MoveKeys mask) => (mask & MoveKeys.Walk) != MoveKeys.None;

    public static float KeyTurn(bool turnLeft, bool turnRight) => (turnLeft ? 1f : 0f) - (turnRight ? 1f : 0f);

    public static float Speed(bool backward, bool running, float buffMultiplier, bool gmFast, bool rooted)
    {
        if (rooted) return 0f;
        float speed = backward ? WalkSpeed : running ? RunSpeed : WalkSpeed;
        speed *= buffMultiplier;
        return gmFast ? speed * GmSpeedMult : speed;
    }

    public static Vector3 Normalize(Vector3 wish) =>
        wish.LengthSquared() > MinWishLengthSq ? wish.Normalized() : Vector3.Zero;

    public static Vector3 CameraRelative(float cameraYaw, Vector2 stick)
    {
        var forward = new Vector3(-Mathf.Sin(cameraYaw), 0f, -Mathf.Cos(cameraYaw));
        var right = forward.Cross(Vector3.Up);
        return (forward * -stick.Y + right * stick.X).Normalized();
    }

    public static Vector3 SteerToward(Vector3 face, Vector3 wish, float maxStep, out bool turning)
    {
        float toTurn = face.SignedAngleTo(wish, Vector3.Up);
        turning = !Mathf.IsZeroApprox(toTurn);
        return face.Rotated(Vector3.Up, Mathf.Clamp(toTurn, -maxStep, maxStep)).Normalized();
    }

    public static bool Arrived(Vector3 toward)
    {
        toward.Y = 0f;
        return toward.LengthSquared() <= ArriveRadius * ArriveRadius;
    }

    public static bool PickHoldMoves(double heldFor, Vector2 pressPosition, Vector2 mousePosition) =>
        heldFor >= PickHoldMoveDelay || mousePosition.DistanceTo(pressPosition) > PickDragSlop;

    public static bool HeadingChanged(float heading, float lastSent) =>
        float.IsNaN(lastSent)
        || Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(heading), Mathf.DegToRad(lastSent))) > HeadingResendRadians;
}
