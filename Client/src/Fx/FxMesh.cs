using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class FxMesh : MeshInstance3D, IFxPart
{
    private sealed class SurfaceState
    {
        public StandardMaterial3D Mat = null!;
        public Texture2D?[] Frames = System.Array.Empty<Texture2D?>();
        public Color BaseColor = Colors.White;
        public float Alpha;
        public int Frame;
        public Vector2 Offset;
    }

    private static readonly Dictionary<string, ArrayMesh?> Meshes = new();
    private static readonly Dictionary<ulong, bool> OpaqueTextures = new();

    private FxPartDef _def = null!;
    private FxShapeDef _shape = null!;
    private SurfaceState[] _surfaces = System.Array.Empty<SurfaceState>();
    private Vector3 _unitScale;
    private bool _still;
    private bool _hidden;
    private Transform3D _placed;
    private bool _placedOnce;

    public FxPartDef Def => _def;
    public bool Animated => true;

    internal static FxMesh? Build(FxPartDef def, float scale, bool additive)
    {
        if (def.MeshRef == null || Fx.Shape(def.MeshRef) is not { } shape) return null;
        if (SharedMesh(def.MeshRef, shape) is not { } mesh) return null;
        var n = new FxMesh
        {
            _def = def,
            _shape = shape,
            CastShadow = ShadowCastingSetting.Off,
            Mesh = mesh,
            _unitScale = def.UnitScale * scale,
            _surfaces = new SurfaceState[shape.Surfaces.Length],
        };
        for (int i = 0; i < shape.Surfaces.Length; i++)
        {
            var state = MakeSurface(shape.Surfaces[i], def, additive);
            n._surfaces[i] = state;
            n.SetSurfaceOverrideMaterial(i, state.Mat);
        }
        n._still = def.InitVel == Vector3.Zero && def.Accel == Vector3.Zero && def.RotVel == Vector3.Zero
            && def.ScaleVel == Vector3.Zero && def.ScaleAccel == Vector3.Zero && !def.ViewFix && !shape.Keyframed;
        return n;
    }

    private static ArrayMesh? SharedMesh(string meshRef, FxShapeDef shape)
    {
        if (Meshes.TryGetValue(meshRef, out var cached)) return cached;
        ArrayMesh? mesh = null;
        if (shape.Surfaces.Length > 0)
        {
            mesh = new ArrayMesh();
            foreach (var surface in shape.Surfaces)
            {
                var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = surface.Vertices;
                arrays[(int)Mesh.ArrayType.TexUV] = surface.Uvs;
                arrays[(int)Mesh.ArrayType.Index] = surface.Indices;
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            }
        }
        Meshes[meshRef] = mesh;
        return mesh;
    }

    private static SurfaceState MakeSurface(FxShapeSurface surface, FxPartDef def, bool additive)
    {
        var blend = def.SrcColorOverInv
            ? BaseMaterial3D.BlendModeEnum.PremultAlpha
            : additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix;
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BlendMode = blend,
            DisableFog = blend != BaseMaterial3D.BlendModeEnum.Mix,
            VertexColorUseAsAlbedo = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            AlbedoColor = surface.Color,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
        };
        Fx.ApplyRenderFlags(mat, def);
        var frames = new Texture2D?[surface.Textures.Length];
        for (int i = 0; i < frames.Length; i++)
            if (Fx.Texture(surface.Textures[i]) is { } tex)
                frames[i] = Fx.TextureForBlend(tex, additive, def.SrcBlend, def.DestBlend);
        if (frames.Length > 0 && frames[0] != null) mat.AlbedoTexture = frames[0];
        bool opaque = blend == BaseMaterial3D.BlendModeEnum.Mix && surface.Color.A >= 1f;
        foreach (var frame in frames)
            opaque &= frame != null && IsOpaque(frame);
        if (opaque && def.WritesDepth)
        {
            mat.Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
            mat.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly;
        }
        return new SurfaceState { Mat = mat, Frames = frames, BaseColor = surface.Color, Alpha = surface.Color.A };
    }

    private static bool IsOpaque(Texture2D texture)
    {
        ulong id = texture.GetRid().Id;
        if (OpaqueTextures.TryGetValue(id, out bool opaque)) return opaque;
        using var image = texture.GetImage();
        if (image == null) return false;
        if (image.IsCompressed()) image.Decompress();
        opaque = image.DetectAlpha() == Image.AlphaMode.None;
        OpaqueTextures[id] = opaque;
        return opaque;
    }

    public void Launch(double spawnAt)
    {
        _placedOnce = false;
        SetHidden(true);
    }

    public void Retime(double spawnAt) { }

    public void Close() => SetHidden(true);

    public void Reveal(double now) => SetHidden(false);

    public void Advance(float age)
    {
        float t = age - _def.StartTime;
        if (t < 0f || _def.BlinkHidden(t))
        {
            SetHidden(true);
            return;
        }
        if (!_still || !_placedOnce) Place(t);
        SetHidden(false);
        float alpha = _def.FadeAlpha(t);
        int textureFrame = _def.TexFps > 0f ? Mathf.Max(0, (int)(t * _def.TexFps)) : 0;
        foreach (var s in _surfaces)
        {
            float a = s.BaseColor.A * alpha;
            if (a != s.Alpha)
            {
                s.Alpha = a;
                s.Mat.AlbedoColor = new Color(s.BaseColor.R, s.BaseColor.G, s.BaseColor.B, a);
            }
            if (_def.TextureMoveDirection != 0)
            {
                var offset = _def.TextureMove * t;
                if (offset != s.Offset)
                {
                    s.Offset = offset;
                    s.Mat.Uv1Offset = new Vector3(offset.X, offset.Y, 0f);
                }
            }
            if (s.Frames.Length <= 1) continue;
            int frame = _def.TextureLoop ? textureFrame % s.Frames.Length : Mathf.Min(textureFrame, s.Frames.Length - 1);
            if (frame == s.Frame || s.Frames[frame] == null) continue;
            s.Frame = frame;
            s.Mat.AlbedoTexture = s.Frames[frame];
        }
    }

    private void Place(float t)
    {
        _placedOnce = true;
        Vector3 pos = _def.InitPos + _def.InitVel * t + 0.5f * _def.Accel * (t * t);
        Vector3 sPos = _def.InitPos, sScale = _shape.BaseScale;
        Quaternion sRot = _shape.BaseRot;
        if (_shape.Keyframed)
        {
            float frame = ShapeFrame(t * _def.MeshFps);
            if (_shape.PosKeys != null) sPos = FxShapeDef.SampleVec(_shape.PosKeys, _shape.PosRate, frame);
            if (_shape.ScaleKeys != null) sScale = FxShapeDef.SampleVec(_shape.ScaleKeys, _shape.ScaleRate, frame);
            if (_shape.RotKeys != null) sRot = FxShapeDef.SampleQuat(_shape.RotKeys, _shape.RotRate, frame);
        }
        Vector3 runtimeScale = _unitScale + _def.ScaleVel * t + 0.5f * _def.ScaleAccel * (t * t);
        runtimeScale = new Vector3(Mathf.Max(0f, runtimeScale.X), Mathf.Max(0f, runtimeScale.Y),
                                   Mathf.Max(0f, runtimeScale.Z));
        Basis orient = Basis.FromEuler(_def.RotVel * t);
        if (_def.ViewFix && FxSystem.HasCamera)
        {
            Vector3 toCam = FxSystem.CameraPosition - GlobalPosition;
            toCam.Y = 0f;
            if (toCam.LengthSquared() > 1e-6f)
            {
                // -Z at the camera, not +Z: the KO card's front face is the one seen looking
                // ALONG its +Z, so pointing +Z at us showed the back and mirrored every glyph.
                var yaw = new Basis(Vector3.Up, Mathf.Atan2(-toCam.X, -toCam.Z));
                var parent = GetParentOrNull<Node3D>();
                Basis parentBasis = parent?.GlobalTransform.Basis.Orthonormalized() ?? Basis.Identity;
                orient = parentBasis.Inverse() * yaw * orient;
            }
        }
        var partBasis = orient * Basis.FromScale(runtimeScale);
        var shapeBasis = new Basis(sRot) * Basis.FromScale(sScale);
        var want = new Transform3D(partBasis * shapeBasis, pos + partBasis * sPos);
        if (want == _placed) return;
        _placed = want;
        Transform = want;
    }

    private float ShapeFrame(float frame)
    {
        if (_shape.WholeFrame <= 1.0f) return 0f;
        float span = _shape.WholeFrame - 1.0f;
        frame = _def.ShapeLoop ? Mathf.PosMod(frame, span) : Mathf.Min(frame, span);
        return Mathf.Max(0f, frame);
    }

    private void SetHidden(bool hidden)
    {
        if (_hidden == hidden) return;
        _hidden = hidden;
        Visible = !hidden;
    }
}
