using Godot;
using System.Collections.Generic;

namespace LibreKO;

internal static class FxParticleMaterial
{
    private const int OrientationCamera = 0;
    private const int OrientationUpright = 1;
    private const int OrientationFixed = 2;

    private static readonly Dictionary<(bool Add, bool NoDepth, bool DoubleSided, bool Layers), Shader> Shaders = new();
    private static readonly Dictionary<(FxPartDef Def, bool Additive), ShaderMaterial> Materials = new();
    private static readonly Dictionary<string, Texture2DArray> Sequences = new();

    internal static ShaderMaterial Get(FxPartDef def, Texture2D first, bool additive, bool hasColorRamp)
    {
        if (Materials.TryGetValue((def, additive), out var cached)) return cached;
        bool add = additive || def.SrcColorOverInv;
        bool layers = def.FrameCount > 1;
        var key = (add, def.NoDepthTest, def.DoubleSided, layers);
        if (!Shaders.TryGetValue(key, out var shader))
        {
            FxClock.Register();
            string modes = $"unshaded, depth_draw_never, {(add ? "blend_add, fog_disabled" : "blend_mix")}, "
                + (key.DoubleSided ? "cull_disabled" : "cull_back") + (key.NoDepthTest ? ", depth_test_disabled" : "");
            shader = new Shader { Code = "shader_type spatial;\nrender_mode " + modes + ";\n"
                + (layers ? "uniform sampler2DArray texture_albedo" : "uniform sampler2D texture_albedo")
                + " : source_color, filter_linear, repeat_enable;\n" + VertexCode
                + "\nvoid fragment() {\n    vec4 tex = "
                + (layers ? "texture(texture_albedo, vec3(UV, texture_layer))" : "texture(texture_albedo, UV)")
                + ";\n    ALBEDO = tex.rgb * COLOR.rgb;\n    ALPHA = tex.a * COLOR.a;\n}\n" };
            Shaders[key] = shader;
        }
        var mat = new ShaderMaterial { Shader = shader, RenderPriority = def.Index };
        if (layers)
            mat.SetShaderParameter("texture_albedo", Sequence(def, first, add));
        else
            mat.SetShaderParameter("texture_albedo", Fx.TextureForBlend(first, add, def.SrcBlend, def.DestBlend));
        mat.SetShaderParameter("particle_lifetime", def.ParticleLife);
        mat.SetShaderParameter("fade_in", hasColorRamp ? 0f : def.FadeIn);
        mat.SetShaderParameter("fade_out", hasColorRamp ? 0f : def.FadeOut);
        mat.SetShaderParameter("roll_rate", def.RollRate);
        mat.SetShaderParameter("size_velocity", def.SizeVel);
        mat.SetShaderParameter("orientation",
            def.RotAbs ? OrientationFixed : def.VelAlign ? OrientationUpright : OrientationCamera);
        mat.SetShaderParameter("fixed_basis", def.RotBasis);
        var grid = new Vector2(def.AtlasCols, def.AtlasRows);
        mat.SetShaderParameter("atlas_grid", grid);
        mat.SetShaderParameter("atlas_frames", (float)def.AtlasFrames);
        mat.SetShaderParameter("frame_count", (float)def.FrameCount);
        mat.SetShaderParameter("texture_fps", def.TexFps);
        Materials[(def, additive)] = mat;
        return mat;
    }

    internal static Texture2DArray Sequence(FxPartDef def, Texture2D first, bool add)
    {
        string key = string.Join("|", def.Textures) + $"/{def.FrameCount}/{add}/{def.SrcBlend}/{def.DestBlend}";
        if (Sequences.TryGetValue(key, out var cached)) return cached;
        var images = new Godot.Collections.Array<Image>();
        for (int i = 0; i < def.FrameCount; i++)
        {
            var tex = Fx.TextureForBlend(Fx.FrameTexture(def, i) ?? first, add, def.SrcBlend, def.DestBlend);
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

    private const string VertexCode = """
uniform float particle_lifetime;
uniform float fade_in;
uniform float fade_out;
uniform float roll_rate;
uniform vec2 size_velocity;
uniform int orientation;
uniform mat3 fixed_basis;
uniform vec2 atlas_grid = vec2(1.0);
uniform float atlas_frames = 1.0;
uniform float frame_count = 1.0;
uniform float texture_fps;
varying flat float texture_layer;

void vertex() {
    float age = INSTANCE_CUSTOM.y * particle_lifetime;
    float life = INSTANCE_CUSTOM.w * particle_lifetime;
    vec3 birth_scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
    vec2 size = max(vec2(0.0), birth_scale.xy + size_velocity * age);
    vec3 point = vec3(VERTEX.xy * size, VERTEX.z * birth_scale.z);
    float angle = age * roll_rate;
    point.xy = mat2(vec2(cos(angle), sin(angle)), vec2(-sin(angle), cos(angle))) * point.xy;
    mat3 facing = mat3(INV_VIEW_MATRIX);
    if (orientation == 1) {
        vec3 right = cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz);
        right = length(right) > 0.0001 ? normalize(right) : vec3(1.0, 0.0, 0.0);
        facing = mat3(right, vec3(0.0, 1.0, 0.0), cross(right, vec3(0.0, 1.0, 0.0)));
    } else if (orientation == 2) {
        facing = mat3(MODEL_MATRIX[0].xyz / max(birth_scale.x, 0.0001),
                      MODEL_MATRIX[1].xyz / max(birth_scale.y, 0.0001),
                      MODEL_MATRIX[2].xyz / max(birth_scale.z, 0.0001)) * fixed_basis;
    }
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(facing[0], 0.0), vec4(facing[1], 0.0), vec4(facing[2], 0.0), MODEL_MATRIX[3]);
    VERTEX = point;
    float frame = floor(age * texture_fps);
    float cell = mod(frame, atlas_frames);
    UV = (UV + vec2(mod(cell, atlas_grid.x), floor(cell / atlas_grid.x))) / atlas_grid;
    texture_layer = mod(frame, frame_count);
    if (fade_in > 0.0) COLOR.a *= clamp(age / fade_in, 0.0, 1.0);
    if (fade_out > 0.0) COLOR.a *= clamp((life - age) / fade_out, 0.0, 1.0);
}
""";
}
