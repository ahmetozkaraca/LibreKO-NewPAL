using Godot;

namespace LibreKO;

public struct FxPin
{
    private const float DirectionEpsilon = 1e-8f;
    private const float AxisSnap = 1e-4f;
    private const float AxisEpsilon = 1e-12f;

    public Vector3 Offset;
    public Vector3 Direction;
    public bool InheritScale;
    public bool Rigid;
    public Basis FacingRelative;
    public bool FacingKnown;

    public static FxPin Aimed(Vector3 offset, Vector3 direction, bool inheritScale) => new()
    {
        Offset = offset,
        Direction = direction,
        InheritScale = inheritScale,
        FacingRelative = Basis.Identity,
    };

    public static FxPin Fixed(Vector3 offset) => new()
    {
        Offset = offset,
        Direction = Vector3.Back,
        InheritScale = true,
        Rigid = true,
        FacingRelative = Basis.Identity,
    };

    public readonly Transform3D Place(Transform3D anchor, Basis facing)
    {
        if (Rigid) return anchor * new Transform3D(Basis.Identity, Offset);
        var aim = FacingKnown ? anchor.Basis * FacingRelative * Direction : facing * Direction;
        float scale = InheritScale ? anchor.Basis.Scale.Y : 1f;
        if (scale <= FxPartDef.Epsilon) scale = 1f;
        return new Transform3D(AimBasis(aim).Scaled(Vector3.One * scale), anchor * Offset);
    }

    public static Basis AimBasis(Vector3 dir)
    {
        if (dir.LengthSquared() < DirectionEpsilon) return Basis.Identity;
        dir = dir.Normalized();
        Vector3 fwd = Vector3.Back;
        Vector3 cross = fwd.Cross(dir);
        Vector3 axis = new(Mathf.Snapped(cross.X, AxisSnap), Mathf.Snapped(cross.Y, AxisSnap), Mathf.Snapped(cross.Z, AxisSnap));
        if (axis.LengthSquared() < AxisEpsilon) axis = Vector3.Up;
        return new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(fwd.Dot(dir), -1f, 1f)));
    }
}
