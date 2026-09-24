using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class FxWeaponGlow : Node3D, IFxTickSlot
{
    private const int Layers = 3;
    private const int Tails = 2;
    private const float RollDegrees = 5f;
    private const float WobbleHz = 1.2f;
    private const float WobbleSpan = 0.07f;
    private const float WobbleBias = 0.035f;
    private const float ScatterBias = 0.25f;
    private const float ScatterDiv = 100f;
    private const int ScatterMod = 50;
    private const float TexPhaseMax = 10f;
    private const float ScaleFactor = 0.7f;
    private const float ShineDim = 0.3f;

    private static readonly Dictionary<string, Mesh?> ShellCache = new();
    private static readonly Dictionary<Mesh, Vector3> NormalCache = new();

    private readonly List<Node3D> _tails = new();
    private StandardMaterial3D[] _materials = System.Array.Empty<StandardMaterial3D>();
    private Node3D[] _meshes = System.Array.Empty<Node3D>();
    private int[] _shown = System.Array.Empty<int>();
    private Texture2D?[] _frames = System.Array.Empty<Texture2D?>();
    private string _tailFx = "";
    private float _fps = 1f;
    private double _age;
    private double _texAge;
    private double _lastTick = double.NaN;
    private Vector3 _wobbleDir = Vector3.Up;
    private Aabb _bounds;
    private bool _near = true;
    private bool _forcedFar;
    private double _nextDetail;
    private int _tickSlot = -1;

    int IFxTickSlot.TickSlot { get => _tickSlot; set => _tickSlot = value; }

    public static Node3D? Create(string fxName, string tailFxName, string guideStem)
    {
        if (BuildShine(fxName, guideStem) is not { } root) return null;
        root._tailFx = tailFxName;
        root.AddTails();
        return FxRegistry.Track(root, fxName, "weapon glow");
    }

    public static Node3D? CreateTailOnly(string tailFxName, Aabb bounds)
    {
        if (tailFxName.Length == 0 || bounds.Size == Vector3.Zero) return null;
        var root = new FxWeaponGlow { Name = $"fx_{tailFxName}_scatter", _bounds = bounds, _tailFx = tailFxName };
        root.AddTails();
        return root._tails.Count > 0 ? FxRegistry.Track(root, tailFxName, "weapon glow tail") : null;
    }

    public void SetDetail(bool near)
    {
        _forcedFar = !near;
        _nextDetail = 0;
    }

    private static Mesh? GuideShell(string guideStem)
    {
        if (ShellCache.TryGetValue(guideStem, out var cached)) return cached;

        string guidePath = $"res://assets/items/weapon/fxguide/{guideStem}.glb";
        if (!ResourceLoader.Exists(guidePath) || ResourceLoader.Load(guidePath) is not PackedScene guideScene)
        {
            ShellCache[guideStem] = null;
            return null;
        }

        Node3D? guide = null;
        try { guide = guideScene.Instantiate<Node3D>(); }
        catch (System.InvalidOperationException e) { GD.PushWarning($"[fx] guide '{guideStem}' instantiate failed: {e.Message}"); }
        if (guide == null) return null;

        var shell = FindMesh(guide)?.Mesh;
        guide.QueueFree();
        if (shell != null) ShellCache[guideStem] = shell;
        return shell;
    }

    private static FxWeaponGlow? BuildShine(string fxName, string guideStem)
    {
        if (GuideShell(guideStem) is not { } shell || Fx.Definition(fxName) is not { } descriptor)
            return null;

        FxPartDef? part = null;
        foreach (var candidate in descriptor.Parts)
        {
            if (candidate.Kind != FxPartKind.Billboard) continue;
            part = candidate;
            break;
        }
        if (part == null) return null;

        var root = new FxWeaponGlow
        {
            Name = $"fx_{fxName}_guide",
            _bounds = shell.GetAabb(),
            _materials = new StandardMaterial3D[Layers],
            _meshes = new Node3D[Layers],
            _shown = new[] { -1, -1, -1 },
            _frames = new Texture2D?[part.Textures.Length],
            _fps = Mathf.Max(0.01f, part.TexFps),
            _wobbleDir = FirstNormal(shell),
            _texAge = GD.Randf() * TexPhaseMax,
        };
        var first = part.Textures.Length > 0 ? Fx.FrameTexture(part, 0) : null;
        for (int i = 0; i < Layers; i++)
        {
            var layer = new Node3D { Name = $"layer{i}" };
            root._meshes[i] = layer;
            root.AddChild(layer);
            var mat = Fx.MakeMaterial(part, part.Additive, first);
            mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            mat.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
            mat.RenderPriority = i;
            mat.AlbedoColor = new Color(ShineDim, ShineDim, ShineDim, 1f);
            root._materials[i] = mat;
            layer.AddChild(new MeshInstance3D
            {
                Name = $"shine{i}",
                Mesh = shell,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        bool add = root._materials[0].BlendMode == BaseMaterial3D.BlendModeEnum.Add;
        for (int i = 0; i < root._frames.Length; i++)
            if (Fx.FrameTexture(part, i) is { } frame)
                root._frames[i] = Fx.TextureForBlend(frame, add, part.SrcBlend, part.DestBlend);
        return root;
    }

    private void AddTails()
    {
        if (_tailFx.Length == 0 || _bounds.Size == Vector3.Zero) return;
        float scale = Fx.Definition(_tailFx) is { ScaleMode: not 0 }
            ? (_bounds.Size.Y + _bounds.Size.Z) * ScaleFactor
            : 1f;
        for (int i = 0; i < Tails; i++)
            if (Fx.Spawn(_tailFx, this, ScatterPoint(), sizeScale: scale, forceAdditive: true) is { } tail)
                _tails.Add(tail);
    }

    private void DropTails()
    {
        foreach (var tail in _tails)
            if (IsInstanceValid(tail)) Fx.Recycle(tail);
        _tails.Clear();
    }

    private Vector3 ScatterPoint()
    {
        var p = Vector3.Zero;
        for (int axis = 0; axis < 3; axis++)
        {
            float u = ScatterBias + GD.Randi() % ScatterMod / ScatterDiv;
            p[axis] = _bounds.Position[axis] + _bounds.Size[axis] * u;
        }
        return p;
    }

    public override void _EnterTree() => FxSystem.Glows.Add(this);

    public override void _ExitTree() => FxSystem.Glows.Remove(this);

    internal void Tick(double now)
    {
        if (Fx.ShuttingDown) return;
        double delta = double.IsNaN(_lastTick) ? 0.0 : now - _lastTick;
        _lastTick = now;
        if (now >= _nextDetail)
        {
            _nextDetail = now + FxSystem.DetailInterval + FxSystem.DetailJitter();
            bool near = !_forcedFar && FxSystem.Near(this, _near);
            if (near != _near) ApplyDetail(near);
        }
        if (!_near) return;
        _age += delta;
        _texAge += delta;

        for (int i = _tails.Count - 1; i >= 0; i--)
        {
            if (!IsInstanceValid(_tails[i])) { _tails.RemoveAt(i); continue; }
            _tails[i].Position = ScatterPoint();
        }

        if (_frames.Length == 0 || _meshes.Length < Layers) return;

        float phase = (float)(_age * WobbleHz);
        float wobble = (phase - Mathf.Floor(phase)) * WobbleSpan - WobbleBias;
        _meshes[1].Transform = new Transform3D(
            new Basis(Vector3.Up, Mathf.DegToRad(-RollDegrees)), _wobbleDir * wobble);
        _meshes[2].Transform = new Transform3D(
            new Basis(Vector3.Up, Mathf.DegToRad(RollDegrees)), _wobbleDir * -wobble);

        int frame = Mathf.PosMod((int)(_texAge * _fps), _frames.Length);
        for (int i = 0; i < Layers; i++)
        {
            int f = (frame + i) % _frames.Length;
            if (f == _shown[i]) continue;
            _shown[i] = f;
            if (_frames[f] is { } texture) _materials[i].AlbedoTexture = texture;
        }
    }

    private void ApplyDetail(bool near)
    {
        _near = near;
        if (near) AddTails();
        else DropTails();
        for (int i = 1; i < _meshes.Length; i++) _meshes[i].Visible = near;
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
                && normals[0].LengthSquared() > 1e-6f)
                normal = normals[0].Normalized();
        }
        NormalCache[shell] = normal;
        return normal;
    }

    private static MeshInstance3D? FindMesh(Node node)
    {
        if (node is MeshInstance3D mesh) return mesh;
        foreach (var child in node.GetChildren())
            if (FindMesh(child) is { } found)
                return found;
        return null;
    }
}
