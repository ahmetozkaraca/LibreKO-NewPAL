using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal enum FxProgram { Board, Ground, Mesh, Particles }

internal static class FxMaterials
{
    public const int PriorityGround = -2;
    public const int PriorityMesh = -1;
    public const int PriorityMeshDepth = 0;
    public const int PriorityBoard = 1;
    public const int PriorityParticles = 2;

    private const string ShaderRoot = "res://shaders/fx/";
    private const int OrientationCamera = 0;
    private const int OrientationUpright = 1;
    private const int OrientationFixed = 2;
    private const float DirectionEpsilon = 1e-6f;
    private const float ExtentEpsilon = 1e-8f;

    private readonly record struct ShaderKey(FxProgram Program, string Blend, bool DoubleSided, bool NoDepth,
        bool Layers, bool Ramp, bool DepthPrepass);

    private static readonly Dictionary<ShaderKey, Shader> Shaders = new();
    private static readonly Dictionary<(FxPartDef Def, bool Additive), ShaderMaterial?> Parts = new();
    private static readonly Dictionary<(FxPartDef Def, bool Additive, int Drawn), ShaderMaterial?> ParticleParts = new();
    private static readonly Dictionary<(FxPartDef Def, bool Additive, int Surface), ShaderMaterial?> Surfaces = new();
    private static readonly Dictionary<string, Texture2DArray> Sequences = new();
    private static readonly Dictionary<FxShapeDef, ImageTexture> ShapeKeys = new();
    private static readonly Dictionary<FxPartDef, ImageTexture?> Ramps = new();
    private static readonly Dictionary<ulong, bool> OpaqueTextures = new();

    public static ShaderMaterial? Part(FxPartDef def, bool additive)
    {
        if (Parts.TryGetValue((def, additive), out var cached)) return cached;
        var mat = FxTextures.Frame(def, 0) is { } first ? Board(def, first, additive) : null;
        Parts[(def, additive)] = mat;
        return mat;
    }

    public static ShaderMaterial? Particles(FxPartDef def, bool additive, int drawn)
    {
        if (ParticleParts.TryGetValue((def, additive, drawn), out var cached)) return cached;
        var mat = FxTextures.Frame(def, 0) is { } first ? Particles(def, first, additive, drawn) : null;
        ParticleParts[(def, additive, drawn)] = mat;
        return mat;
    }

    public static ShaderMaterial? Surface(FxPartDef def, FxShapeDef shape, int index, bool additive)
    {
        if (Surfaces.TryGetValue((def, additive, index), out var cached)) return cached;
        var mat = MeshSurface(def, shape, shape.Surfaces[index], additive);
        Surfaces[(def, additive, index)] = mat;
        return mat;
    }

    private static ShaderMaterial Board(FxPartDef def, Texture2D first, bool additive)
    {
        bool blendAdd = additive || def.SrcColorOverInv;
        bool atlasCells = def.HasAtlas && def.AtlasCols * def.AtlasRows > 1;
        bool layers = !atlasCells && def.FrameCount > 1 && def.TexFps > 0f;
        bool ground = def.Kind == FxPartKind.Ground;
        var mat = new ShaderMaterial
        {
            Shader = ShaderFor(new ShaderKey(ground ? FxProgram.Ground : FxProgram.Board, blendAdd ? "add" : "mix",
                def.DoubleSided, def.NoDepthTest, layers, false, false)),
            RenderPriority = ground ? PriorityGround : PriorityBoard,
        };
        mat.SetShaderParameter("texture_albedo", layers
            ? Sequence(def.Textures, def.FrameCount, first, additive, def.SrcBlend, def.DestBlend)
            : FxTextures.ForBlend(first, additive, def.SrcBlend, def.DestBlend));
        SetTiming(mat, def);
        mat.SetShaderParameter("add_boost", def.AddBoost(additive));
        mat.SetShaderParameter("fade_rgb", additive);
        mat.SetShaderParameter("animate_atlas", atlasCells && def.TexFps > 0f);
        mat.SetShaderParameter("frame_wrap", def.FrameWrap);
        float spin = def.BillboardSpin;
        mat.SetShaderParameter("init_pos", def.InitPos);
        mat.SetShaderParameter("init_vel", def.InitVel);
        mat.SetShaderParameter("accel", def.Accel);
        mat.SetShaderParameter("size", new Vector2(def.SizeW, def.SizeH));
        mat.SetShaderParameter("size_vel", def.SizeVel);
        mat.SetShaderParameter("size_accel", def.SizeAccel);
        mat.SetShaderParameter("spin_rate", Mathf.Abs(spin) > FxPartDef.SpinEpsilon ? spin : 0f);
        mat.SetShaderParameter("explicit_rot", def.RotEnable);
        mat.SetShaderParameter("fixed_basis", def.RotEnable ? def.ExplicitBasis : def.KoMatrixBasis);
        mat.SetShaderParameter("gap", def.Gap);
        return mat;
    }

    private static void SetTiming(ShaderMaterial mat, FxPartDef def)
    {
        mat.SetShaderParameter("start_time", def.StartTime);
        mat.SetShaderParameter("life", def.Life);
        mat.SetShaderParameter("fade_in", def.FadeIn);
        mat.SetShaderParameter("fade_out", def.FadeOut);
        mat.SetShaderParameter("hide_time", def.HideTime);
        mat.SetShaderParameter("show_time", def.ShowTime);
        mat.SetShaderParameter("atlas_grid", new Vector2(def.AtlasCols, def.AtlasRows));
        mat.SetShaderParameter("atlas_frames", (float)def.AtlasFrames);
        mat.SetShaderParameter("frame_count", (float)def.FrameCount);
        mat.SetShaderParameter("texture_fps", def.TexFps);
    }

    private static ShaderMaterial Particles(FxPartDef def, Texture2D first, bool additive, int drawn)
    {
        bool add = additive || def.SrcColorOverInv;
        bool layers = def.FrameCount > 1;
        var ramp = Ramp(def);
        var mat = new ShaderMaterial
        {
            Shader = ShaderFor(new ShaderKey(FxProgram.Particles, add ? "add" : "mix", def.DoubleSided,
                def.NoDepthTest, layers, ramp != null, false)),
            RenderPriority = PriorityParticles,
        };
        mat.SetShaderParameter("texture_albedo", layers
            ? Sequence(def.Textures, def.FrameCount, first, add, def.SrcBlend, def.DestBlend)
            : FxTextures.ForBlend(first, add, def.SrcBlend, def.DestBlend));
        if (ramp != null)
        {
            mat.SetShaderParameter("color_ramp", ramp);
            mat.SetShaderParameter("ramp_size", (float)ramp.GetWidth());
        }
        float emitEnd = def.Life > FxPartDef.Epsilon ? def.FadeIn + def.Life : def.Life;
        mat.SetShaderParameter("emit_start", Mathf.Max(0f, def.StartTime));
        mat.SetShaderParameter("emit_end", emitEnd > FxPartDef.Epsilon ? emitEnd : 0f);
        mat.SetShaderParameter("cycle", def.ParticleLife);
        mat.SetShaderParameter("amount", (float)def.ParticleAmount);
        mat.SetShaderParameter("drawn", (float)drawn);
        mat.SetShaderParameter("explosiveness", def.Explosiveness);
        mat.SetShaderParameter("one_shot", def.SingleBurst);
        float lifeMax = Mathf.Max(FxPartDef.MinParticleLife, def.LifeMax);
        mat.SetShaderParameter("life_randomness", Mathf.Clamp((lifeMax - def.LifeMin) / def.ParticleLife, 0f, 1f));
        mat.SetShaderParameter("hide_time", def.HideTime);
        mat.SetShaderParameter("show_time", def.ShowTime);
        mat.SetShaderParameter("emitter_origin", def.InitPos + (def.Gather ? def.GatherPoint : Vector3.Zero));
        mat.SetShaderParameter("emitter_vel", def.InitVel);
        mat.SetShaderParameter("emitter_accel", def.Accel);
        if (def.EmitterRef != null && def.EmitCentre is { } centre && FxLibrary.Shape(def.EmitterRef) is { } shape
            && shape.WholeFrame > 0f)
        {
            mat.SetShaderParameter("emitter_fps", def.EmitterFps);
            mat.SetShaderParameter("emitter_frames", shape.WholeFrame);
            mat.SetShaderParameter("emit_centre", centre);
            SetShapeKeys(mat, shape);
        }
        mat.SetShaderParameter("direction",
            def.EmitDir.LengthSquared() > DirectionEpsilon ? def.EmitDir.Normalized() : Vector3.Up);
        mat.SetShaderParameter("spread", def.Spread);
        mat.SetShaderParameter("speed", def.Speed);
        mat.SetShaderParameter("gather", def.Gather);
        bool box = def.EmitBoxExtent.LengthSquared() > ExtentEpsilon || def.Gather
            || def.EmitBoxCentre.LengthSquared() > ExtentEpsilon;
        mat.SetShaderParameter("box_centre", box ? def.EmitBoxCentre : Vector3.Zero);
        mat.SetShaderParameter("box_extent",
            def.EmitBoxExtent.LengthSquared() > ExtentEpsilon || def.Gather ? def.EmitBoxExtent : Vector3.Zero);
        mat.SetShaderParameter("gather_offset", box && def.Gather ? def.GatherPoint : Vector3.Zero);
        mat.SetShaderParameter("gravity", def.Gravity);
        mat.SetShaderParameter("scale_min", def.SizeMin + def.SizeOffset);
        mat.SetShaderParameter("scale_max", def.SizeMax + def.SizeOffset);
        mat.SetShaderParameter("fade_in", ramp != null ? 0f : def.FadeIn);
        mat.SetShaderParameter("fade_out", ramp != null ? 0f : def.FadeOut);
        mat.SetShaderParameter("roll_rate", def.RollRate);
        mat.SetShaderParameter("size_velocity", def.SizeVel);
        mat.SetShaderParameter("orientation",
            def.RotAbs ? OrientationFixed : def.VelAlign ? OrientationUpright : OrientationCamera);
        mat.SetShaderParameter("fixed_basis", def.RotBasis);
        mat.SetShaderParameter("atlas_grid", new Vector2(def.AtlasCols, def.AtlasRows));
        mat.SetShaderParameter("atlas_frames", (float)def.AtlasFrames);
        mat.SetShaderParameter("frame_count", (float)def.FrameCount);
        mat.SetShaderParameter("texture_fps", def.TexFps);
        return mat;
    }

    private static ShaderMaterial? MeshSurface(FxPartDef def, FxShapeDef shape, FxShapeSurface surface, bool additive)
    {
        var frames = new List<Texture2D>();
        foreach (var stem in surface.Textures)
            if (FxTextures.Load(stem) is { } tex) frames.Add(tex);
        if (frames.Count == 0) return null;
        string blend = def.SrcColorOverInv ? "premul_alpha" : additive ? "add" : "mix";
        bool opaque = blend == "mix" && surface.Color.A >= 1f;
        foreach (var frame in frames) opaque &= IsOpaque(frame);
        bool prepass = opaque && def.WritesDepth;
        bool layers = surface.Textures.Length > 1;
        var mat = new ShaderMaterial
        {
            Shader = ShaderFor(new ShaderKey(FxProgram.Mesh, blend, def.DoubleSided, def.NoDepthTest, layers, false,
                prepass)),
            RenderPriority = def.WritesDepth ? PriorityMeshDepth : PriorityMesh,
        };
        mat.SetShaderParameter("texture_albedo", layers
            ? Sequence(surface.Textures, surface.Textures.Length, frames[0], additive, def.SrcBlend, def.DestBlend)
            : FxTextures.ForBlend(frames[0], additive, def.SrcBlend, def.DestBlend));
        SetTiming(mat, def);
        mat.SetShaderParameter("frame_count", (float)surface.Textures.Length);
        mat.SetShaderParameter("albedo", surface.Color);
        mat.SetShaderParameter("texture_loop", def.TextureLoop);
        mat.SetShaderParameter("init_pos", def.InitPos);
        mat.SetShaderParameter("init_vel", def.InitVel);
        mat.SetShaderParameter("accel", def.Accel);
        mat.SetShaderParameter("rot_vel", def.RotVel);
        mat.SetShaderParameter("unit_scale", def.UnitScale);
        mat.SetShaderParameter("scale_vel", def.ScaleVel);
        mat.SetShaderParameter("scale_accel", def.ScaleAccel);
        mat.SetShaderParameter("view_fix", def.ViewFix);
        mat.SetShaderParameter("uv_move", def.TextureMoveDirection != 0);
        mat.SetShaderParameter("texture_move", def.TextureMove);
        mat.SetShaderParameter("mesh_fps", def.MeshFps);
        mat.SetShaderParameter("shape_loop", def.ShapeLoop);
        mat.SetShaderParameter("whole_frame", shape.Keyframed ? shape.WholeFrame : 0f);
        mat.SetShaderParameter("base_scale", shape.BaseScale);
        mat.SetShaderParameter("base_rot",
            new Vector4(shape.BaseRot.X, shape.BaseRot.Y, shape.BaseRot.Z, shape.BaseRot.W));
        if (shape.Keyframed) SetShapeKeys(mat, shape);
        return mat;
    }

    private static void SetShapeKeys(ShaderMaterial mat, FxShapeDef shape)
    {
        if (!ShapeKeys.TryGetValue(shape, out var keys))
        {
            var bytes = new byte[FxShapeBake.Width(shape) * FxShapeBake.Rows * FxShapeBake.Channels * sizeof(float)];
            System.Buffer.BlockCopy(FxShapeBake.Texels(shape), 0, bytes, 0, bytes.Length);
            keys = ImageTexture.CreateFromImage(Image.CreateFromData(FxShapeBake.Width(shape), FxShapeBake.Rows, false,
                Image.Format.Rgbaf, bytes));
            ShapeKeys[shape] = keys;
        }
        mat.SetShaderParameter("shape_keys", keys);
        mat.SetShaderParameter("key_counts", FxShapeBake.Counts(shape));
        mat.SetShaderParameter("key_rates", FxShapeBake.Rates(shape));
    }

    private static ImageTexture? Ramp(FxPartDef def)
    {
        if (Ramps.TryGetValue(def, out var cached)) return cached;
        ImageTexture? ramp = null;
        if (def.ColorLut is { Length: > 0 } lut)
        {
            var image = Image.CreateEmpty(lut.Length, 1, false, Image.Format.Rgbaf);
            for (int i = 0; i < lut.Length; i++) image.SetPixel(i, 0, lut[i]);
            ramp = ImageTexture.CreateFromImage(image);
        }
        Ramps[def] = ramp;
        return ramp;
    }

    private static Shader ShaderFor(ShaderKey key)
    {
        if (Shaders.TryGetValue(key, out var cached)) return cached;
        FxClock.Register();
        string modes = "unshaded, skip_vertex_transform, shadows_disabled, "
            + (key.DepthPrepass ? "depth_prepass_alpha, depth_draw_opaque" : "depth_draw_never")
            + ", blend_" + key.Blend + (key.Blend == "mix" ? "" : ", fog_disabled")
            + (key.DoubleSided ? ", cull_disabled" : ", cull_back")
            + (key.NoDepth ? ", depth_test_disabled" : "");
        string include = key.Program switch
        {
            FxProgram.Mesh => "fx_mesh",
            FxProgram.Particles => "fx_particles",
            _ => "fx_board",
        };
        var shader = new Shader
        {
            Code = "shader_type spatial;\nrender_mode " + modes + ";\n"
                + (key.Layers ? "#define FX_LAYERS\n" : "")
                + (key.Ramp ? "#define FX_RAMP\n" : "")
                + (key.Program == FxProgram.Ground ? "#define FX_GROUND\n" : "")
                + "#include \"" + ShaderRoot + include + ".gdshaderinc\"\n",
        };
        Shaders[key] = shader;
        return shader;
    }

    internal static Texture2DArray Sequence(string[] stems, int count, Texture2D first, bool add, int srcBlend,
        int destBlend)
    {
        string key = string.Join("|", stems) + $"/{count}/{add}/{srcBlend}/{destBlend}";
        if (Sequences.TryGetValue(key, out var cached)) return cached;
        var images = new Godot.Collections.Array<Image>();
        for (int i = 0; i < count; i++)
        {
            var source = stems.Length > 0 ? FxTextures.Load(stems[Mathf.Clamp(i, 0, stems.Length - 1)]) : null;
            var tex = FxTextures.ForBlend(source ?? first, add, srcBlend, destBlend);
            var image = tex.GetImage();
            if (image.IsCompressed()) image.Decompress();
            image.ClearMipmaps();
            image.Convert(Image.Format.Rgba8);
            if (image.GetWidth() != first.GetWidth() || image.GetHeight() != first.GetHeight())
                image.Resize(first.GetWidth(), first.GetHeight());
            images.Add(image);
        }
        var sequence = new Texture2DArray();
        sequence.CreateFromImages(images);
        foreach (var image in images) image.Dispose();
        Sequences[key] = sequence;
        return sequence;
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
}
