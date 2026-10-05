using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class FxWeaponGlow : Node3D, IFxCapped
{
    private const int Layers = 3;
    private const int Tails = 2;
    private const float RollDegrees = 5f;
    private const float WobbleHz = 1.2f;
    private const float WobbleSpan = 0.07f;
    private const float ScatterBias = 0.25f;
    private const float ScatterSpan = 0.49f;
    private const float PhaseMax = 10f;
    private const float ScaleFactor = 0.7f;
    private const float MinFps = 0.01f;
    private const float NormalEpsilon = 1e-6f;
    private const int SingleLayer = 1;
    private const string ShaderInclude = "res://shaders/fx/fx_weapon_glow.gdshaderinc";
    private const string WeaponGuideDir = "res://assets/items/weapon/fxguide";
    private const string GuideExtension = ".glb";
    private const string ShellName = "shine";
    private const string GlowKind = "weapon glow";
    private const string TailKind = "weapon glow tail";

    private static readonly StringName PhaseParameter = new("fx_phase");
    private static readonly Dictionary<string, Mesh?> ShellCache = new();
    private static readonly Dictionary<Mesh, ArrayMesh> LayeredCache = new();
    private static readonly Dictionary<Mesh, Vector3> NormalCache = new();
    private static readonly Dictionary<bool, Shader> Shaders = new();
    private static readonly Dictionary<(FxPartDef Part, Vector3 Wobble), ShaderMaterial> Materials = new();

    private readonly List<FxInstance> _tails = new();
    private MeshInstance3D? _shell;
    private string _tailFx = "";
    private Aabb _bounds;
    private bool _forcedFar;
    private bool _visible = true;
    private bool _allowed = true;
    private bool _capForced;
    private bool _layerUser;
    private int _capSlot = -1;

    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => FxFollow.Global(this).Origin;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => _forcedFar || !_visible;

    public static Node3D? Create(string fxName, string tailFxName, string guideStem, string guideDir = WeaponGuideDir)
    {
        if (BuildShine(fxName, guideStem, guideDir) is not { } root) return null;
        root._tailFx = tailFxName;
        root.AddTails();
        return FxRegistry.Track(root, fxName, GlowKind);
    }

    public static Node3D? CreateTailOnly(string tailFxName, Aabb bounds)
    {
        if (tailFxName.Length == 0 || bounds.Size == Vector3.Zero) return null;
        var root = new FxWeaponGlow { _bounds = bounds, _tailFx = tailFxName };
        root.AddTails();
        return root._tails.Count > 0 ? FxRegistry.Track(root, tailFxName, TailKind) : null;
    }

    public void SetDetail(bool near) => _forcedFar = !near;

    void IFxCapped.SetCapAllowed(bool allowed)
    {
        if (_allowed == allowed) return;
        _allowed = allowed;
        if (_shell != null) _shell.Visible = allowed;
        foreach (var tail in _tails)
            if (IsInstanceValid(tail)) tail.SetCapAllowed(allowed);
    }

    public override void _EnterTree()
    {
        var body = FxSystem.LocalBody;
        _capForced = body != null && IsInstanceValid(body) && body.IsAncestorOf(this);
        _visible = IsVisibleInTree();
        FxSystem.Capped.Add(this);
        if (_shell == null || _layerUser) return;
        _layerUser = true;
        FxLayer.Users++;
    }

    public override void _ExitTree()
    {
        FxSystem.Capped.Remove(this);
        if (!_layerUser) return;
        _layerUser = false;
        FxLayer.Users--;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged) _visible = IsVisibleInTree();
        else if (what == NotificationPredelete) FxRegistry.Untrack(this);
    }

    private static Mesh? GuideShell(string guideStem, string guideDir)
    {
        string guidePath = $"{guideDir}/{guideStem}{GuideExtension}";
        if (ShellCache.TryGetValue(guidePath, out var cached)) return cached;
        if (!ResourceLoader.Exists(guidePath) || ResourceLoader.Load(guidePath) is not PackedScene guideScene)
        {
            ShellCache[guidePath] = null;
            return null;
        }

        Node3D? guide = null;
        try { guide = guideScene.Instantiate<Node3D>(); }
        catch (System.InvalidOperationException e) { GD.PushWarning($"[fx] guide '{guideStem}' instantiate failed: {e.Message}"); }
        if (guide == null) return null;

        var shell = FindMesh(guide)?.Mesh;
        guide.QueueFree();
        if (shell != null) ShellCache[guidePath] = shell;
        return shell;
    }

    private static FxWeaponGlow? BuildShine(string fxName, string guideStem, string guideDir)
    {
        if (GuideShell(guideStem, guideDir) is not { } shell || FxLibrary.Definition(fxName) is not { } descriptor)
            return null;

        FxPartDef? part = null;
        foreach (var candidate in descriptor.Parts)
        {
            if (candidate.Kind != FxPartKind.Billboard || candidate.Textures.Length == 0) continue;
            part = candidate;
            break;
        }
        if (part == null || Material(part, FirstNormal(shell)) is not { } material) return null;

        var root = new FxWeaponGlow { _bounds = shell.GetAabb() };
        root._shell = new MeshInstance3D
        {
            Name = ShellName,
            Mesh = Layered(shell),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = FxShading.LayerBit,
        };
        root._shell.SetInstanceShaderParameter(PhaseParameter, GD.Randf() * PhaseMax);
        root.AddChild(root._shell);
        return root;
    }

    private static ArrayMesh Layered(Mesh shell)
    {
        if (LayeredCache.TryGetValue(shell, out var cached)) return cached;
        var mesh = new ArrayMesh();
        for (int s = 0; s < shell.GetSurfaceCount(); s++)
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, FxLayeredMesh.Stack(shell.SurfaceGetArrays(s), Layers));
        LayeredCache[shell] = mesh;
        return mesh;
    }

    private static ShaderMaterial? Material(FxPartDef part, Vector3 wobble)
    {
        if (Materials.TryGetValue((part, wobble), out var cached)) return cached;
        var first = FxTextures.Frame(part, 0);
        if (first == null) return null;
        var frames = FxMaterials.Sequence(part.Textures, part.Textures.Length, first);
        var mat = new ShaderMaterial { Shader = ShaderFor(part.NoDepthTest) };
        mat.SetShaderParameter("frames", frames);
        mat.SetShaderParameter("frame_count", (float)part.Textures.Length);
        mat.SetShaderParameter("fps", Mathf.Max(MinFps, part.TexFps));
        mat.SetShaderParameter(FxShading.BlendParam, (float)part.BlendWord(forceAdditive: false, SingleLayer));
        mat.SetShaderParameter("wobble_dir", wobble);
        mat.SetShaderParameter("wobble_hz", WobbleHz);
        mat.SetShaderParameter("wobble_span", WobbleSpan);
        mat.SetShaderParameter("roll_step", Mathf.DegToRad(RollDegrees));
        Materials[(part, wobble)] = mat;
        return mat;
    }

    private static Shader ShaderFor(bool noDepthTest)
    {
        if (Shaders.TryGetValue(noDepthTest, out var cached)) return cached;
        FxClock.Register();
        var shader = new Shader
        {
            Code = "shader_type spatial;\nrender_mode " + FxShading.RenderModes(doubleSided: true, noDepthTest) + ";\n"
                + FxShading.Header() + FxShading.DepthTestedConstant(noDepthTest)
                + "#include \"" + ShaderInclude + "\"\n",
        };
        Shaders[noDepthTest] = shader;
        return shader;
    }

    private void AddTails()
    {
        if (_tailFx.Length == 0 || _bounds.Size == Vector3.Zero) return;
        float scale = FxLibrary.Definition(_tailFx) is { ScaleMode: not 0 }
            ? (_bounds.Size.Y + _bounds.Size.Z) * ScaleFactor
            : 1f;
        var scatter = new Aabb(_bounds.Position + _bounds.Size * ScatterBias, _bounds.Size * ScatterSpan);
        for (int i = 0; i < Tails; i++)
        {
            if (Fx.Spawn(_tailFx, this, scatter.GetCenter(), sizeScale: scale, forceAdditive: true) is not FxInstance tail)
                continue;
            tail.Owned = true;
            tail.Scatter(scatter);
            _tails.Add(tail);
        }
    }

    private static Vector3 FirstNormal(Mesh shell)
    {
        if (NormalCache.TryGetValue(shell, out var cached)) return cached;
        var normal = Vector3.Up;
        if (shell.GetSurfaceCount() > 0)
        {
            var arrays = shell.SurfaceGetArrays(0);
            int slot = (int)Mesh.ArrayType.Normal;
            if (arrays.Count > slot && arrays[slot].VariantType == Variant.Type.PackedVector3Array
                && arrays[slot].AsVector3Array() is { Length: > 0 } normals
                && normals[0].LengthSquared() > NormalEpsilon)
                normal = normals[0].Normalized();
        }
        NormalCache[shell] = normal;
        return normal;
    }

    private static MeshInstance3D? FindMesh(Node node)
    {
        if (node is MeshInstance3D mesh) return mesh;
        foreach (var child in node.Kids())
            if (FindMesh(child) is { } found)
                return found;
        return null;
    }
}
