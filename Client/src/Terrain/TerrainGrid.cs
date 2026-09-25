using Godot;

namespace LibreKO;

public sealed class TerrainGrid
{
    private KoHeightmap? _heights;
    private Transform3D _toWorld = Transform3D.Identity;
    private Transform3D _toLocal = Transform3D.Identity;

    public KoHeightmap? Heights => _heights;

    public Transform3D ToWorld => _toWorld;

    public void SetHeights(KoHeightmap heights) => _heights = heights;

    public void Orient(Transform3D toWorld)
    {
        _toWorld = toWorld;
        _toLocal = toWorld.AffineInverse();
    }

    public Vector3 KoToWorld(float koX, float koY, float koZ) => _toWorld * Coord.ToGodot(koX, koY, koZ);

    public (float x, float z) WorldToKo(Vector3 world)
    {
        var local = _toLocal * world;
        return Coord.ToKo(local.X, local.Z);
    }

    public bool SampleHeight(float koX, float koZ, out float y)
    {
        y = 0f;
        if (_heights == null) return false;

        float cell = _heights.CellSize;
        float gx = koX / cell;
        float gz = koZ / cell;
        int x0 = Mathf.FloorToInt(gx);
        int z0 = Mathf.FloorToInt(gz);
        int n = _heights.MapSize;
        if (x0 < 0 || z0 < 0 || x0 >= n - 1 || z0 >= n - 1)
            return false;

        float fx = gx - x0;
        float fz = gz - z0;
        float a = Mathf.Lerp(_heights.HeightAt(x0, z0), _heights.HeightAt(x0 + 1, z0), fx);
        float b = Mathf.Lerp(_heights.HeightAt(x0, z0 + 1), _heights.HeightAt(x0 + 1, z0 + 1), fx);
        y = Mathf.Lerp(a, b, fz);
        return true;
    }

    public bool GroundY(Vector3 world, out float y)
    {
        var (koX, koZ) = WorldToKo(world);
        if (!SampleHeight(koX, koZ, out float koY))
        {
            y = 0f;
            return false;
        }
        y = KoToWorld(koX, koY, koZ).Y;
        return true;
    }

    public float HeightAbove(Vector3 world) => GroundY(world, out float y) ? world.Y - y : float.NaN;
}
