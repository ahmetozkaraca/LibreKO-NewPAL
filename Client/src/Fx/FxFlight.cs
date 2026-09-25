using Godot;

namespace LibreKO;

public struct FxFlight
{
    public const float DefaultArriveRadius = 0.6f;
    public const float DefaultMaxTime = 4f;

    public float Speed;
    public float ArriveRadius;
    public float MaxTime;
    public float Age;
    public Transform3D At;

    public readonly bool Flying => Speed > 0f;

    public static FxFlight Launch(Transform3D from, Vector3 direction, float speed) => new()
    {
        Speed = speed,
        ArriveRadius = DefaultArriveRadius,
        MaxTime = DefaultMaxTime,
        At = new Transform3D(FxPin.AimBasis(direction).Scaled(from.Basis.Scale), from.Origin),
    };

    public bool Step(Vector3 aim, float delta)
    {
        Age += delta;
        Vector3 to = aim - At.Origin;
        if (to.Length() <= ArriveRadius || Age > MaxTime) return false;
        Vector3 dir = to.Normalized();
        At = new Transform3D(FxPin.AimBasis(dir).Scaled(At.Basis.Scale), At.Origin + dir * Speed * delta);
        return true;
    }
}
