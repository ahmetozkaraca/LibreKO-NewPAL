using Godot;
using System.Collections.Generic;

namespace LibreKO;

internal static class FxBillboardMaterial
{
    internal static readonly StringName SpawnParameter = new("fx_spawn");
    internal static readonly StringName ScaleParameter = new("fx_scale");

    private static readonly Dictionary<(bool Add, bool NoDepth, bool DoubleSided, bool Layers, bool Ground), Shader> Shaders = new();
    private static readonly Dictionary<(FxPartDef Def, bool Additive), ShaderMaterial?> Materials = new();

    internal static ShaderMaterial? Get(FxPartDef def, bool additive)
    {
        if (Materials.TryGetValue((def, additive), out var cached)) return cached;
        var first = Fx.FrameTexture(def, 0);
        var mat = first != null ? Build(def, first, additive) : null;
        Materials[(def, additive)] = mat;
        return mat;
    }

    private static ShaderMaterial Build(FxPartDef def, Texture2D first, bool additive)
    {
        bool blendAdd = additive || def.SrcColorOverInv;
        bool atlasCells = def.HasAtlas && def.AtlasCols * def.AtlasRows > 1;
        bool layers = !atlasCells && def.FrameCount > 1 && def.TexFps > 0f;
        bool ground = def.Kind == FxPartKind.Ground;
        var mat = new ShaderMaterial
        {
            Shader = ShaderFor((blendAdd, def.NoDepthTest, def.DoubleSided, layers, ground)),
            RenderPriority = def.Index,
        };
        mat.SetShaderParameter("texture_albedo", layers
            ? FxParticleMaterial.Sequence(def, first, additive)
            : Fx.TextureForBlend(first, additive, def.SrcBlend, def.DestBlend));
        mat.SetShaderParameter("start_time", def.StartTime);
        mat.SetShaderParameter("life", def.Life);
        mat.SetShaderParameter("fade_in", def.FadeIn);
        mat.SetShaderParameter("fade_out", def.FadeOut);
        mat.SetShaderParameter("hide_time", def.HideTime);
        mat.SetShaderParameter("show_time", def.ShowTime);
        mat.SetShaderParameter("add_boost", def.AddBoost(additive));
        mat.SetShaderParameter("fade_rgb", additive);
        mat.SetShaderParameter("atlas_grid", new Vector2(def.AtlasCols, def.AtlasRows));
        mat.SetShaderParameter("atlas_frames", (float)def.AtlasFrames);
        mat.SetShaderParameter("animate_atlas", atlasCells && def.TexFps > 0f);
        mat.SetShaderParameter("frame_count", (float)def.FrameCount);
        mat.SetShaderParameter("texture_fps", def.TexFps);
        mat.SetShaderParameter("frame_wrap", def.FrameWrap);
        if (ground) return mat;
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
        return mat;
    }

    private static Shader ShaderFor((bool Add, bool NoDepth, bool DoubleSided, bool Layers, bool Ground) key)
    {
        if (Shaders.TryGetValue(key, out var cached)) return cached;
        FxClock.Register();
        string modes = "unshaded, depth_draw_never, "
            + (key.Add ? "blend_add, fog_disabled" : "blend_mix")
            + (key.DoubleSided ? ", cull_disabled" : ", cull_back")
            + (key.NoDepth ? ", depth_test_disabled" : "")
            + (key.Ground ? "" : ", skip_vertex_transform");
        string sampler = key.Layers
            ? "uniform sampler2DArray texture_albedo : source_color, filter_linear, repeat_enable;\n"
            : "uniform sampler2D texture_albedo : source_color, filter_linear, repeat_enable;\n";
        string sample = key.Layers
            ? "texture(texture_albedo, vec3(UV, texture_layer))"
            : "texture(texture_albedo, UV)";
        var shader = new Shader
        {
            Code = "shader_type spatial;\nrender_mode " + modes + ";\n" + sampler + CommonCode
                + (key.Layers ? LayerCode : "")
                + (key.Ground ? "" : BillboardUniforms)
                + "void vertex() {\n    float t = fx_time - fx_spawn - start_time;\n"
                + "    tint = part_tint(t);\n    UV = part_uv(UV, t);\n"
                + (key.Layers ? "    texture_layer = part_layer(t);\n" : "")
                + (key.Ground ? GroundPlacement : BillboardPlacement)
                + "}\n\nvoid fragment() {\n    vec4 tex = " + sample + ";\n"
                + "    ALBEDO = tex.rgb * tint.rgb;\n    ALPHA *= tex.a * tint.a;\n}\n",
        };
        Shaders[key] = shader;
        return shader;
    }

    private const string CommonCode = """
global uniform float fx_time;
instance uniform float fx_spawn;
uniform float start_time;
uniform float life;
uniform float fade_in;
uniform float fade_out;
uniform float hide_time;
uniform float show_time;
uniform float add_boost = 1.0;
uniform bool fade_rgb;
uniform vec2 atlas_grid = vec2(1.0);
uniform float atlas_frames = 1.0;
uniform bool animate_atlas;
uniform float frame_count = 1.0;
uniform float texture_fps;
uniform bool frame_wrap;
varying vec4 tint;

float srgb_to_linear(float c) {
    return c < 0.04045 ? c * (1.0 / 12.92) : pow((c + 0.055) * (1.0 / 1.055), 2.4);
}

float part_total() {
    return life > 0.001 ? fade_in + life + fade_out : 0.0;
}

bool part_shown(float t) {
    float total = part_total();
    if (t < 0.0 || (total > 0.001 && t >= total)) return false;
    return !(hide_time > 0.001 && show_time > 0.001 && mod(t, show_time + hide_time) >= show_time);
}

float part_alpha(float t) {
    float total = part_total();
    if (total > 0.001) {
        if (fade_in > 0.001 && t < fade_in) return clamp(t / fade_in, 0.0, 1.0);
        if (fade_out > 0.001 && t > fade_in + life) return clamp((total - t) / fade_out, 0.0, 1.0);
        return 1.0;
    }
    return fade_in > 0.001 ? clamp(t / fade_in, 0.0, 1.0) : 1.0;
}

float part_frame(float t) {
    return max(0.0, floor(texture_fps * t));
}

vec2 part_uv(vec2 uv, float t) {
    float cell = 0.0;
    if (animate_atlas) {
        float frame = part_frame(t);
        cell = frame_wrap ? mod(frame, atlas_frames) : min(frame, atlas_frames - 1.0);
    }
    return (uv + vec2(mod(cell, atlas_grid.x), floor(cell / atlas_grid.x))) / atlas_grid;
}

vec4 part_tint(float t) {
    float a = part_alpha(t);
    float rgb = srgb_to_linear(fade_rgb ? add_boost * a : add_boost);
    return vec4(rgb, rgb, rgb, a);
}

""";

    private const string LayerCode = """
varying flat float texture_layer;

float part_layer(float t) {
    if (texture_fps <= 0.0) return 0.0;
    float frame = part_frame(t);
    return frame_wrap ? mod(frame, frame_count) : min(frame, frame_count - 1.0);
}

""";

    private const string BillboardUniforms = """
instance uniform float fx_scale = 1.0;
uniform vec3 init_pos;
uniform vec3 init_vel;
uniform vec3 accel;
uniform vec2 size = vec2(1.0);
uniform vec2 size_vel;
uniform vec2 size_accel;
uniform float spin_rate;
uniform bool explicit_rot;
uniform mat3 fixed_basis;

""";

    private const string BillboardPlacement = """
    vec2 base = max(vec2(0.01), size * fx_scale);
    vec2 extent = max(vec2(0.001), base + size_vel * t + 0.5 * size_accel * (t * t));
    vec3 pos = init_pos + init_vel * t + 0.5 * accel * (t * t);
    mat3 parent = mat3(MODEL_MATRIX);
    mat3 basis;
    if (explicit_rot) {
        basis = parent * fixed_basis;
    } else {
        vec3 x = normalize(parent[0]);
        vec3 y = normalize(parent[1] - dot(x, parent[1]) * x);
        vec3 z = normalize(parent[2] - dot(x, parent[2]) * x - dot(y, parent[2]) * y);
        mat3 view = mat3(normalize(INV_VIEW_MATRIX[0].xyz), normalize(INV_VIEW_MATRIX[1].xyz), normalize(INV_VIEW_MATRIX[2].xyz));
        float angle = spin_rate * t;
        mat3 spin = mat3(vec3(cos(angle), sin(angle), 0.0), vec3(-sin(angle), cos(angle), 0.0), vec3(0.0, 0.0, 1.0));
        basis = parent * transpose(mat3(x, y, z)) * view * spin * fixed_basis;
    }
    vec3 world = basis * vec3(VERTEX.xy * extent, VERTEX.z) + (MODEL_MATRIX * vec4(pos, 1.0)).xyz;
    VERTEX = part_shown(t) ? (VIEW_MATRIX * vec4(world, 1.0)).xyz : vec3(0.0, 0.0, 1.0);

""";

    private const string GroundPlacement = """
    if (!part_shown(t)) VERTEX = vec3(0.0);

""";
}
