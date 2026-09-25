using Godot;

namespace LibreKO;

public sealed class FrustumPlanes
{
    public const int Count = 6;

    private readonly Plane[] _planes = new Plane[Count];

    public void Update(Projection projection, Transform3D camera)
    {
        var m = projection * new Projection(camera.AffineInverse());
        var r0 = Row(m, 0);
        var r1 = Row(m, 1);
        var r2 = Row(m, 2);
        var r3 = Row(m, 3);
        _planes[0] = Outward(r3 + r2);
        _planes[1] = Outward(r3 - r2);
        _planes[2] = Outward(r3 + r0);
        _planes[3] = Outward(r3 - r1);
        _planes[4] = Outward(r3 - r0);
        _planes[5] = Outward(r3 + r1);
    }

    public bool Contains(Vector3 point, float margin)
    {
        for (int i = 0; i < Count; i++)
            if (_planes[i].DistanceTo(point) > margin) return false;
        return true;
    }

    private static Vector4 Row(Projection m, int i) => new(m.X[i], m.Y[i], m.Z[i], m.W[i]);

    private static Plane Outward(Vector4 inside)
    {
        var normal = new Vector3(inside.X, inside.Y, inside.Z);
        float length = normal.Length();
        return new Plane(-normal / length, inside.W / length);
    }
}
