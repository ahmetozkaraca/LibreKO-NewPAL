shader_type spatial;
uniform sampler2DArray tiles : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D splat : filter_nearest, repeat_disable;
uniform float cell_size = 4.0;
uniform int map_cells = 1;
uniform int layer_count = 1;
uniform float layer_scale[16];
varying vec2 v_pos;
varying float v_height;
varying vec3 v_normal;

const int MAX_LAYERS = 16;
const int MAX_ACTIVE = 4;
const float MIN_WEIGHT = 0.004;
const float HEIGHT_BLEND = 0.6;
const float BLEND_DEPTH = 0.2;
const float DETAIL_SCALE = 0.37;
const float DETAIL_MIX = 0.35;
const float VARIATION_LOW = 0.82;
const float VARIATION_HIGH = 1.14;
const mat2 DETAIL_ROT = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
const vec2 DETAIL_OFFSET = vec2(0.31, 0.17);
const float SIDE_START = 0.9;
const float SIDE_FULL = 0.7;
const float SIDE_SHARPNESS = 4.0;

void vertex() {
    v_pos = vec2(-VERTEX.x, VERTEX.z);
    v_height = VERTEX.y;
    v_normal = NORMAL;
}

vec4 planar(int i, vec2 p, vec2 dx, vec2 dy) {
    float s = 1.0 / layer_scale[i];
    vec4 near = textureGrad(tiles, vec3(p * s, float(i)), dx * s, dy * s);
    float s2 = s * DETAIL_SCALE;
    vec2 uv2 = DETAIL_ROT * (p * s2) + DETAIL_OFFSET;
    vec4 far = textureGrad(tiles, vec3(uv2, float(i)), DETAIL_ROT * (dx * s2), DETAIL_ROT * (dy * s2));
    return mix(near, far, DETAIL_MIX);
}

vec4 layer_sample(int i, vec3 proj, vec2 dx, vec2 dy, vec2 dxa, vec2 dya, vec2 dxb, vec2 dyb) {
    vec4 top = planar(i, v_pos, dx, dy);
    if (proj.y > 0.999) {
        return top;
    }
    vec4 side_x = planar(i, vec2(v_pos.y, -v_height), dxa, dya);
    vec4 side_z = planar(i, vec2(v_pos.x, -v_height), dxb, dyb);
    return top * proj.y + side_x * proj.x + side_z * proj.z;
}

void fragment() {
    vec2 g = v_pos / cell_size;
    ivec2 c0 = clamp(ivec2(floor(g)), ivec2(0), ivec2(map_cells - 1));
    vec2 f = clamp(g - vec2(c0), 0.0, 1.0);
    float w[MAX_LAYERS];
    for (int i = 0; i < MAX_LAYERS; i++) {
        w[i] = 0.0;
    }
    float variation = 0.0;
    for (int k = 0; k < 4; k++) {
        ivec2 o = ivec2(k & 1, k >> 1);
        vec4 t = texelFetch(splat, c0 + o, 0);
        float cw = (o.x == 1 ? f.x : 1.0 - f.x) * (o.y == 1 ? f.y : 1.0 - f.y);
        int a = clamp(int(round(t.r * 255.0)), 0, MAX_LAYERS - 1);
        int b = clamp(int(round(t.g * 255.0)), 0, MAX_LAYERS - 1);
        w[a] += cw * (1.0 - t.b);
        w[b] += cw * t.b;
        variation += cw * t.a;
    }
    vec2 dx = dFdx(v_pos);
    vec2 dy = dFdy(v_pos);
    vec2 dxa = dFdx(vec2(v_pos.y, -v_height));
    vec2 dya = dFdy(vec2(v_pos.y, -v_height));
    vec2 dxb = dFdx(vec2(v_pos.x, -v_height));
    vec2 dyb = dFdy(vec2(v_pos.x, -v_height));
    vec3 n = normalize(v_normal);
    float side = 1.0 - smoothstep(SIDE_FULL, SIDE_START, abs(n.y));
    vec3 tri = pow(abs(n), vec3(SIDE_SHARPNESS));
    tri.xz /= max(tri.x + tri.z, 0.0001);
    vec3 proj = vec3(tri.x * side, 1.0 - side, tri.z * side);
    vec4 samples[MAX_ACTIVE];
    float weights[MAX_ACTIVE];
    int count = 0;
    float top = -1.0;
    for (int i = 0; i < MAX_LAYERS; i++) {
        if (i >= layer_count || count >= MAX_ACTIVE) {
            break;
        }
        if (w[i] > MIN_WEIGHT) {
            samples[count] = layer_sample(i, proj, dx, dy, dxa, dya, dxb, dyb);
            weights[count] = w[i];
            top = max(top, samples[count].a * HEIGHT_BLEND + w[i]);
            count++;
        }
    }
    vec3 albedo = vec3(0.0);
    float total = 0.0;
    for (int k = 0; k < count; k++) {
        float bw = max(samples[k].a * HEIGHT_BLEND + weights[k] - (top - BLEND_DEPTH), 0.0);
        albedo += samples[k].rgb * bw;
        total += bw;
    }
    albedo /= max(total, 0.0001);
    ALBEDO = albedo * mix(VARIATION_LOW, VARIATION_HIGH, variation);
    ROUGHNESS = 0.95;
}
