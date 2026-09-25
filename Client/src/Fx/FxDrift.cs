using Godot;

namespace LibreKO;

public static class FxDrift
{
    public const float TeleportDistance = 6f;
    public const float MaxSpeed = 30f;

    public static Vector3 Of(Vector3 moved, float delta) =>
        delta > 0f && moved.LengthSquared() < TeleportDistance * TeleportDistance
            ? (moved / delta).LimitLength(MaxSpeed)
            : Vector3.Zero;
}
