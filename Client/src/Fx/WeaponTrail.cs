using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class WeaponTrail : Node3D, IFxCapped
{
    public const int Steps = 30;
    private const float FrameStep = 0.111f;
    private const float TeleportJump = 6f;
    private const int Raw = 24;
    private const int ActiveLimit = 8;
    private const float ActiveRange = 40f;
    private const float InnerShade = 0.25f;
    private const float BoundsReach = 6f;
    private const double SampleEpsilon = 1e-6;
    private const string TrailName = "weapon_trail";
    private const string TexturePath = "res://assets/fx/tex/weapon_trail.png";

    private static readonly List<WeaponTrail> Live = new();
    private static readonly FxCapList Cap = new();
    private static StandardMaterial3D? _material;

    private Node3D _body = null!;
    private Skeleton3D _skel = null!;
    private int _bone;
    private Transform3D _plug;
    private float _tr0, _tr1;
    private AnimationPlayer? _anim;

    private MeshInstance3D _mi = null!;
    private ArrayMesh _mesh = null!;
    private readonly Vector3[] _verts = new Vector3[Steps * 2];
    private byte[]? _bytes;

    private readonly Vector3[] _a = new Vector3[Raw];
    private readonly Vector3[] _b = new Vector3[Raw];
    private readonly double[] _t = new double[Raw];
    private int _n;
    private double _clipLength = -1;
    private double _lastPosition;
    private bool _hasWindow;
    private float _t0, _t1, _fps;
    private bool _active;
    private bool _shown;
    private bool _forcedFar;
    private bool _bodyVisible = true;
    private bool _capForced;
    private int _capSlot = -1;

    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => IsInstanceValid(_body) ? FxFollow.Global(_body).Origin : Vector3.Zero;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => _forcedFar || !_bodyVisible || !IsInstanceValid(_body);

    public static WeaponTrail? Create(Node3D body, AnimationPlayer? anim, Skeleton3D skel, int bone,
                                      Transform3D plug, float tr0, float tr1, uint traceColor)
    {
        if (tr1 <= tr0) return null;
        if (SharedMaterial() is not { } material) return null;

        var argbAsRgba = new Color(traceColor);
        var tint = new Color(argbAsRgba.G, argbAsRgba.B, argbAsRgba.A, argbAsRgba.R);
        var t = new WeaponTrail
        {
            Name = TrailName,
            _body = body,
            _skel = skel,
            _bone = bone,
            _plug = plug,
            _tr0 = tr0,
            _tr1 = tr1,
            _anim = anim,
            Visible = false,
        };
        t._mesh = new ArrayMesh();
        t._mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.TriangleStrip, StripArrays(t._verts, tint));
        t._mesh.SurfaceSetMaterial(0, material);
        t._mi = new MeshInstance3D
        {
            Mesh = t._mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(-Vector3.One * BoundsReach, Vector3.One * BoundsReach * 2f),
        };
        t.AddChild(t._mi);
        FxSystem.Ensure();
        body.AddChild(t);
        return t;
    }

    private static Godot.Collections.Array StripArrays(Vector3[] verts, Color tint)
    {
        var colors = new Color[verts.Length];
        var uvs = new Vector2[verts.Length];
        float alpha = tint.A;
        for (int i = 0; i < Steps; i++)
        {
            float k = (Steps - i) / (float)Steps;
            var outer = new Color(tint.R * k, tint.G * k, tint.B * k, alpha);
            float u = i / (float)Steps;
            colors[i * 2] = new Color(outer.R * InnerShade, outer.G * InnerShade, outer.B * InnerShade, alpha);
            uvs[i * 2] = new Vector2(u, 0f);
            colors[i * 2 + 1] = outer;
            uvs[i * 2 + 1] = new Vector2(u, 1f);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        return arrays;
    }

    public void SetDetail(bool near) => _forcedFar = !near;

    void IFxCapped.SetCapAllowed(bool allowed)
    {
        if (_active == allowed) return;
        _active = allowed;
        if (_active) return;
        _n = 0;
        SetShown(false);
    }

    public override void _EnterTree()
    {
        Live.Add(this);
        _capForced = _body == FxSystem.LocalBody || !FxSystem.InMainView(_body);
        _bodyVisible = _body.IsVisibleInTree();
        Cap.Add(this);
    }

    public override void _ExitTree()
    {
        Live.Remove(this);
        Cap.Remove(this);
        _active = false;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && IsInstanceValid(_body)) _bodyVisible = _body.IsVisibleInTree();
    }

    internal static void Select(Vector3 eye) => Cap.Select(eye, ActiveLimit, ActiveRange);

    internal static void TickAll()
    {
        foreach (var trail in Live)
            if (trail._active) trail.Tick();
    }

    private void Tick()
    {
        if (_anim == null || !IsInstanceValid(_anim) || !IsInstanceValid(_skel) || !_skel.IsInsideTree()
            || !_anim.IsPlaying())
        {
            Clear();
            return;
        }
        double length = _anim.CurrentAnimationLength;
        double pos = _anim.CurrentAnimationPosition;
        if (length != _clipLength || pos < _lastPosition)
        {
            _clipLength = length;
            _hasWindow = World.TraceWindow(_anim, _anim.CurrentAnimation.ToString(), out _t0, out _t1, out _fps);
            _n = 0;
        }
        _lastPosition = pos;
        if (!_hasWindow)
        {
            SetShown(false);
            return;
        }

        double step = FrameStep / _fps;
        if (pos < _t0 - Steps * step || pos > _t1)
        {
            SetShown(false);
            return;
        }
        if (_n > 0 && pos == _t[_n - 1]) return;

        var edge = FxFollow.Bone(_skel, _bone) * _plug;
        Push(pos, edge * new Vector3(0f, _tr0, 0f), edge * new Vector3(0f, _tr1, 0f));
        if (pos < _t0 || _n < 2)
        {
            SetShown(false);
            return;
        }
        Rebuild(pos, step);
        SetShown(true);
    }

    private void Clear()
    {
        _clipLength = -1;
        _n = 0;
        SetShown(false);
    }

    private void SetShown(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        Visible = shown;
    }

    private void Push(double at, Vector3 a, Vector3 b)
    {
        float jump = (_tr1 - _tr0) * TeleportJump;
        if (_n > 0 && (_a[_n - 1].DistanceSquaredTo(a) > jump * jump || at < _t[_n - 1])) _n = 0;
        if (_n == Raw)
        {
            System.Array.Copy(_a, 1, _a, 0, Raw - 1);
            System.Array.Copy(_b, 1, _b, 0, Raw - 1);
            System.Array.Copy(_t, 1, _t, 0, Raw - 1);
            _n--;
        }
        _a[_n] = a; _b[_n] = b; _t[_n] = at; _n++;
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float s)
    {
        float s2 = s * s, s3 = s2 * s;
        return 0.5f * ((2f * p1) + (-p0 + p2) * s
             + (2f * p0 - 5f * p1 + 4f * p2 - p3) * s2
             + (-p0 + 3f * p1 - 3f * p2 + p3) * s3);
    }

    private void Sample(double at, out Vector3 a, out Vector3 b)
    {
        int i = _n - 1;
        while (i > 0 && _t[i - 1] > at) i--;
        if (i <= 0) { a = _a[0]; b = _b[0]; return; }

        double span = _t[i] - _t[i - 1];
        float s = span > SampleEpsilon ? Mathf.Clamp((float)((at - _t[i - 1]) / span), 0f, 1f) : 0f;
        int p0 = Mathf.Max(i - 2, 0), p3 = Mathf.Min(i + 1, _n - 1);
        a = CatmullRom(_a[p0], _a[i - 1], _a[i], _a[p3], s);
        b = CatmullRom(_b[p0], _b[i - 1], _b[i], _b[p3], s);
    }

    private void Rebuild(double pos, double stepSeconds)
    {
        var inv = FxFollow.Global(this).AffineInverse();
        for (int i = 0; i < Steps; i++)
        {
            Sample(Mathf.Max(pos - i * stepSeconds, 0.0), out var a, out var b);
            _verts[i * 2] = inv * a;
            _verts[i * 2 + 1] = inv * b;
        }
        FxMeshUpload.Positions(_mesh, _verts, ref _bytes);
    }

    private static StandardMaterial3D? SharedMaterial()
    {
        if (_material != null) return _material;
        if (!ResourceLoader.Exists(TexturePath)) return null;
        return _material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = ResourceLoader.Load<Texture2D>(TexturePath),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
            DisableReceiveShadows = true,
        };
    }
}
