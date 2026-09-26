using Godot;
using LibreKO.Domain;

namespace LibreKO;

public static class CharStage
{
    public readonly record struct Spot(string Stem, float StandX, float StandZ, float YawDegrees);

    public readonly record struct Frame(Vector3 Stand, Vector3 Eye, Vector3 Aim);

    private static readonly Vector3 EyeOffset = new(2.367f, 0.757f, 2.347f);
    private static readonly Vector3 AimOffset = new(-42.017f, 1.12f, -27.08f);
    private const float EyePullback = 1.2f;

    private const float KarusStandX = 397f;
    private const float KarusStandZ = 397f;
    private const float KarusYaw = 12.2f;
    private const float ElMoradStandX = 1651f;
    private const float ElMoradStandZ = 1651f;
    private const float ElMoradYaw = 192.2f;

    public static readonly Spot Karus = new("zone_001", KarusStandX, KarusStandZ, KarusYaw);
    public static readonly Spot ElMorad = new("zone_002", ElMoradStandX, ElMoradStandZ, ElMoradYaw);

    public static Spot For(int nation) => nation == Nations.Karus ? Karus : ElMorad;

    public static Frame Place(Spot spot, float groundY)
    {
        var stand = new Vector3(spot.StandX, groundY, spot.StandZ);
        var eyeOffset = Rotate(EyeOffset, spot.YawDegrees);
        var eye = stand + eyeOffset + eyeOffset.Normalized() * EyePullback;
        return new Frame(stand, eye, eye + Rotate(AimOffset, spot.YawDegrees));
    }

    private static Vector3 Rotate(Vector3 v, float degrees)
    {
        float a = Mathf.DegToRad(degrees);
        float c = Mathf.Cos(a), s = Mathf.Sin(a);
        return new Vector3(v.X * c - v.Z * s, v.Y, v.X * s + v.Z * c);
    }
}
