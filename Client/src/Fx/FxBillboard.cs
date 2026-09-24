using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class FxBillboard : MeshInstance3D, IFxPart
{
    private const int GroundFanSegments = 24;
    private const int GroundFanRings = 4;
    private const float GroundResampleDistance = 0.5f;
    private const float GroundHeightRange = 10f;

    public static System.Func<float, float, float?>? GroundHeight;

    private static Vector2[]? _fanUnits;
    private static readonly Dictionary<bool, Vector2[]> FanUvs = new();
    private static int[]? _fanIndices;

    private FxPartDef _def = null!;
    private float _scale = 1f;
    private bool _ground;
    private bool _hidden;
    private Node3D? _root;
    private ArrayMesh? _fan;
    private Vector3[] _fanVerts = System.Array.Empty<Vector3>();
    private byte[]? _fanBytes;
    private Transform3D _placed;
    private bool _sampled;
    private Vector3 _sampledAt;
    private float _sampledW, _sampledH, _sampledRot;
    private Vector3 _centreKey;
    private float _centreY;
    private bool _centreKnown;

    public FxPartDef Def => _def;
    public bool Animated => _ground;

    internal static FxBillboard? Build(FxPartDef def, float scale, bool additive)
    {
        var material = FxBillboardMaterial.Get(def, additive);
        if (material == null) return null;
        var bb = new FxBillboard
        {
            _def = def,
            _scale = scale,
            _ground = def.Kind == FxPartKind.Ground,
            CastShadow = ShadowCastingSetting.Off,
            MaterialOverride = material,
        };
        if (bb._ground)
        {
            bb.BuildFan();
            bb.CustomAabb = new Aabb(new Vector3(-1f, -GroundHeightRange, -1f),
                new Vector3(2f, GroundHeightRange * 2f, 2f));
        }
        else
        {
            bb.Mesh = FxClock.Quad;
            bb.CustomAabb = def.BillboardBounds(scale);
            bb.SetInstanceShaderParameter(FxBillboardMaterial.ScaleParameter, scale);
        }
        return bb;
    }

    public void Launch(double spawnAt)
    {
        Retime(spawnAt);
        _sampled = false;
        _centreKnown = false;
        _placed = default;
        SetHidden(_ground);
    }

    public void Retime(double spawnAt) =>
        SetInstanceShaderParameter(FxBillboardMaterial.SpawnParameter, (float)spawnAt);

    public void Close() => SetHidden(true);

    public void Reveal(double now)
    {
        Retime(now - _def.StartTime);
        SetHidden(false);
    }

    public void Advance(float age)
    {
        float t = age - _def.StartTime;
        if (t < 0f) return;
        _root ??= GetParentOrNull<Node3D>();
        if (_root == null) return;
        var parent = _root.GlobalTransform;
        Vector3 local = _def.InitPos + _def.InitVel * t + 0.5f * _def.Accel * (t * t);
        if (GroundHeight != null)
        {
            Vector3 world = parent * local;
            if (!_centreKnown || world != _centreKey)
            {
                _centreKey = world;
                _centreY = GroundY(world.X, world.Z, world.Y);
                _centreKnown = true;
            }
            world.Y = _centreY + _def.Gap;
            local = parent.AffineInverse() * world;
        }
        else local += new Vector3(0f, _def.Gap, 0f);

        float w = Mathf.Max(FxPartDef.MinAnimatedSize,
            Mathf.Max(FxPartDef.MinBillboardSize, _def.SizeW * _scale) + _def.SizeVel.X * t + 0.5f * _def.SizeAccel.X * t * t);
        float h = Mathf.Max(FxPartDef.MinAnimatedSize,
            Mathf.Max(FxPartDef.MinBillboardSize, _def.SizeH * _scale) + _def.SizeVel.Y * t + 0.5f * _def.SizeAccel.Y * t * t);
        float rotation = _def.BillboardSpin * t;
        var want = new Transform3D(
            new Basis(Vector3.Up, rotation) * Basis.FromScale(new Vector3(w * 0.5f, 1f, h * 0.5f)), local);
        if (want != _placed)
        {
            _placed = want;
            Transform = want;
        }
        Vector3 at = parent * local;
        if (!_sampled || Drift(at, w, h, rotation) > GroundResampleDistance) Resample(at, w, h, rotation);
        SetHidden(false);
    }

    private float Drift(Vector3 at, float w, float h, float rotation)
    {
        float move = new Vector2(at.X - _sampledAt.X, at.Z - _sampledAt.Z).Length();
        float grow = (Mathf.Abs(w - _sampledW) + Mathf.Abs(h - _sampledH)) * 0.5f;
        float turn = Mathf.Abs(rotation - _sampledRot) * Mathf.Max(w, h) * 0.5f * Mathf.Sqrt2;
        return move + grow + turn;
    }

    private void Resample(Vector3 at, float w, float h, float rotation)
    {
        _sampled = true;
        _sampledAt = at;
        _sampledW = w;
        _sampledH = h;
        _sampledRot = rotation;
        if (_fan == null) return;
        var units = FanUnits();
        float c = Mathf.Cos(rotation), s = Mathf.Sin(rotation);
        Vector3 right = new(c, 0f, -s);
        Vector3 forward = new(s, 0f, c);
        float gap = _def.Gap;
        _fanVerts[0] = new Vector3(0f, GroundY(at.X, at.Z, at.Y - gap) + gap - at.Y, 0f);
        for (int v = 1; v < _fanVerts.Length; v++)
        {
            var unit = units[v];
            Vector3 off = right * (unit.X * w * 0.5f) + forward * (unit.Y * h * 0.5f);
            float y = GroundY(at.X + off.X, at.Z + off.Z, at.Y - gap) + gap - at.Y;
            _fanVerts[v] = new Vector3(unit.X, y, unit.Y);
        }
        FxMeshUpload.Positions(_fan, _fanVerts, ref _fanBytes);
    }

    private void BuildFan()
    {
        var units = FanUnits();
        _fanVerts = new Vector3[units.Length];
        for (int v = 0; v < units.Length; v++) _fanVerts[v] = new Vector3(units[v].X, 0f, units[v].Y);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _fanVerts;
        arrays[(int)Mesh.ArrayType.TexUV] = FanUv(_def.MirroredQuarterUv);
        arrays[(int)Mesh.ArrayType.Index] = FanIndices();
        _fan = new ArrayMesh();
        _fan.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        Mesh = _fan;
    }

    private void SetHidden(bool hidden)
    {
        if (_hidden == hidden) return;
        _hidden = hidden;
        Visible = !hidden;
    }

    private static Vector2[] FanUnits()
    {
        if (_fanUnits != null) return _fanUnits;
        int rim = GroundFanSegments;
        var units = new Vector2[1 + GroundFanRings * rim];
        for (int ring = 1; ring <= GroundFanRings; ring++)
        {
            float r = ring / (float)GroundFanRings;
            for (int i = 0; i < rim; i++)
            {
                float ang = i / (float)rim * Mathf.Tau;
                float cx = Mathf.Cos(ang), cz = Mathf.Sin(ang);
                float extent = Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                units[1 + (ring - 1) * rim + i] = new Vector2(cx * r / extent, cz * r / extent);
            }
        }
        return _fanUnits = units;
    }

    private static Vector2[] FanUv(bool mirroredQuarter)
    {
        if (FanUvs.TryGetValue(mirroredQuarter, out var cached)) return cached;
        var units = FanUnits();
        var uvs = new Vector2[units.Length];
        for (int v = 0; v < units.Length; v++) uvs[v] = GroundUv(units[v].X, units[v].Y, mirroredQuarter);
        FanUvs[mirroredQuarter] = uvs;
        return uvs;
    }

    private static int[] FanIndices()
    {
        if (_fanIndices != null) return _fanIndices;
        int rim = GroundFanSegments;
        var idx = new List<int>(GroundFanRings * rim * 6);
        for (int i = 0; i < rim; i++)
        {
            idx.Add(0); idx.Add(1 + i); idx.Add(1 + (i + 1) % rim);
        }
        for (int ring = 1; ring < GroundFanRings; ring++)
        {
            int inner = 1 + (ring - 1) * rim, outer = 1 + ring * rim;
            for (int i = 0; i < rim; i++)
            {
                int j = (i + 1) % rim;
                idx.Add(inner + i); idx.Add(outer + i); idx.Add(outer + j);
                idx.Add(inner + i); idx.Add(outer + j); idx.Add(inner + j);
            }
        }
        return _fanIndices = idx.ToArray();
    }

    internal static Vector2 GroundUv(float x, float z, bool mirroredQuarter)
        => mirroredQuarter
            ? new Vector2(0.98f - 0.96f * Mathf.Abs(x), 0.98f - 0.96f * Mathf.Abs(z))
            : new Vector2(0.5f - 0.5f * x, 0.5f - 0.5f * z);

    private static float GroundY(float wx, float wz, float fallback)
    {
        var hgt = GroundHeight?.Invoke(wx, wz);
        return hgt ?? fallback;
    }
}
