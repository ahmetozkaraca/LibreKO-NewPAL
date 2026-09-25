shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

const int SKINNED = -1;
const float LOOK_SCALE = 2.0;
const float SHINE_LEVELS = 5.0;
const float SHINE_STRENGTH = 1.6;
const float SHINE_BASE = 0.12;
const float SHINE_RIM_POWER = 2.8;
const float GLOW_STRENGTH = 0.8;
const float GLOW_PULSE_RATE = 2.4;
const float GLOW_PULSE_FLOOR = 0.55;
const float OPAQUE_ALPHA = 0.999;

global uniform vec4 crowd_shine;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 albedo_color : source_color = vec4(1.0);
uniform bool use_texture = true;
uniform float alpha_scissor = 0.0;
uniform float roughness = 0.8;
uniform float metallic = 0.0;
uniform vec3 uv_scale = vec3(1.0);
uniform vec3 uv_offset = vec3(0.0);

uniform highp sampler2D pose_texture : filter_nearest;
uniform highp sampler2D bind_texture : filter_nearest;
uniform int bones = 1;
uniform int rows_per_block = 1;
uniform int rigid_bone = -1;
uniform mat4 rigid_offset = mat4(1.0);

varying flat vec3 v_tint;
varying flat float v_alpha;
varying flat float v_shine;
varying flat vec3 v_glow;

vec4 pose_row(int frame, int bone, int row) {
    int block = frame / rows_per_block;
    return texelFetch(pose_texture, ivec2((block * bones + bone) * 3 + row, frame - block * rows_per_block), 0);
}

void pose_rows(int bone, vec4 frames, out vec4 r0, out vec4 r1, out vec4 r2) {
    int a = int(frames.x);
    int n = int(frames.y);
    float t = fract(frames.x);
    r0 = mix(pose_row(a, bone, 0), pose_row(n, bone, 0), t);
    r1 = mix(pose_row(a, bone, 1), pose_row(n, bone, 1), t);
    r2 = mix(pose_row(a, bone, 2), pose_row(n, bone, 2), t);
    if (frames.w > 0.0) {
        int b = int(frames.z);
        r0 = mix(r0, pose_row(b, bone, 0), frames.w);
        r1 = mix(r1, pose_row(b, bone, 1), frames.w);
        r2 = mix(r2, pose_row(b, bone, 2), frames.w);
    }
}

vec4 times(vec4 row, vec4 m0, vec4 m1, vec4 m2) {
    return row.x * m0 + row.y * m1 + row.z * m2 + vec4(0.0, 0.0, 0.0, row.w);
}

void skin_rows(uint bind, float weight, vec4 frames, inout vec4 s0, inout vec4 s1, inout vec4 s2) {
    int b = int(bind);
    vec4 i0 = texelFetch(bind_texture, ivec2(b, 0), 0);
    vec4 i1 = texelFetch(bind_texture, ivec2(b, 1), 0);
    vec4 i2 = texelFetch(bind_texture, ivec2(b, 2), 0);
    int bone = int(texelFetch(bind_texture, ivec2(b, 3), 0).x);
    vec4 g0, g1, g2;
    pose_rows(bone, frames, g0, g1, g2);
    s0 += weight * times(g0, i0, i1, i2);
    s1 += weight * times(g1, i0, i1, i2);
    s2 += weight * times(g2, i0, i1, i2);
}

vec3 glow_color(int kind) {
    if (kind == 1) return vec3(1.0, 0.42, 0.12);
    if (kind == 2) return vec3(0.45, 0.75, 1.0);
    if (kind == 3) return vec3(0.75, 0.75, 1.0);
    if (kind == 4) return vec3(0.45, 1.0, 0.35);
    if (kind == 5) return vec3(1.0, 0.88, 0.6);
    return vec3(0.0);
}

void vertex() {
    vec4 frames = INSTANCE_CUSTOM;
    vec4 s0 = vec4(1.0, 0.0, 0.0, 0.0);
    vec4 s1 = vec4(0.0, 1.0, 0.0, 0.0);
    vec4 s2 = vec4(0.0, 0.0, 1.0, 0.0);
    if (rigid_bone == SKINNED) {
        s0 = vec4(0.0); s1 = vec4(0.0); s2 = vec4(0.0);
        if (BONE_WEIGHTS.x > 0.0) skin_rows(BONE_INDICES.x, BONE_WEIGHTS.x, frames, s0, s1, s2);
        if (BONE_WEIGHTS.y > 0.0) skin_rows(BONE_INDICES.y, BONE_WEIGHTS.y, frames, s0, s1, s2);
        if (BONE_WEIGHTS.z > 0.0) skin_rows(BONE_INDICES.z, BONE_WEIGHTS.z, frames, s0, s1, s2);
        if (BONE_WEIGHTS.w > 0.0) skin_rows(BONE_INDICES.w, BONE_WEIGHTS.w, frames, s0, s1, s2);
    } else if (rigid_bone >= 0) {
        vec4 g0, g1, g2;
        pose_rows(rigid_bone, frames, g0, g1, g2);
        mat4 o = transpose(rigid_offset);
        s0 = times(g0, o[0], o[1], o[2]);
        s1 = times(g1, o[0], o[1], o[2]);
        s2 = times(g2, o[0], o[1], o[2]);
    }
    vec4 p = vec4(VERTEX, 1.0);
    VERTEX = vec3(dot(s0, p), dot(s1, p), dot(s2, p));
    vec3 n = NORMAL;
    NORMAL = normalize(vec3(dot(s0.xyz, n), dot(s1.xyz, n), dot(s2.xyz, n)));

    float look = floor(COLOR.a / LOOK_SCALE);
    v_alpha = COLOR.a - LOOK_SCALE * look;
    v_tint = COLOR.rgb;
    int shine = int(mod(look, SHINE_LEVELS));
    int glow = int(look / SHINE_LEVELS);
    v_shine = shine > 0 ? crowd_shine[shine - 1] * SHINE_STRENGTH : 0.0;
    float pulse = mix(GLOW_PULSE_FLOOR, 1.0, 0.5 + 0.5 * sin(TIME * GLOW_PULSE_RATE));
    v_glow = glow_color(glow) * GLOW_STRENGTH * pulse;
}

float dither(vec2 at) {
    ivec2 p = ivec2(at) % 4;
    int i = p.x + p.y * 4;
    const float bayer[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
    return (bayer[i] + 0.5) / 16.0;
}

void fragment() {
    vec4 texel = albedo_color;
    if (use_texture) texel *= texture(albedo_texture, UV * uv_scale.xy + uv_offset.xy);
    if (texel.a < alpha_scissor) discard;
    if (v_alpha < OPAQUE_ALPHA && v_alpha < dither(FRAGCOORD.xy)) discard;
    ALBEDO = texel.rgb * v_tint;
    ROUGHNESS = roughness;
    METALLIC = metallic;
    float rim = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), SHINE_RIM_POWER);
    EMISSION = ALBEDO * (v_shine * (SHINE_BASE + rim) + v_glow);
}
