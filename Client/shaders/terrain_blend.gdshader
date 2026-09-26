shader_type spatial;
uniform sampler2DArray tiles : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D splat : filter_nearest, repeat_disable;
uniform float cell_size = 4.0;
uniform int map_cells = 1;
uniform int layer_count = 1;
uniform float layer_scale[16];
varying vec2 v_pos;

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

void vertex() {
    v_pos = vec2(-VERTEX.x, VERTEX.z);
}

vec4 layer_sample(int i, vec2 dx, vec2 dy) {
    float s = 1.0 / layer_scale[i];
    vec2 uv = v_pos * s;
    vec4 near = textureGrad(tiles, vec3(uv, float(i)), dx * s, dy * s);
    float s2 = s * DETAIL_SCALE;
    vec2 uv2 = DETAIL_ROT * (v_pos * s2) + DETAIL_OFFSET;
    vec4 far = textureGrad(tiles, vec3(uv2, float(i)), DETAIL_ROT * (dx * s2), DETAIL_ROT * (dy * s2));
    return mix(near, far, DETAIL_MIX);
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
    vec4 samples[MAX_ACTIVE];
    float weights[MAX_ACTIVE];
    int count = 0;
    float top = -1.0;
    for (int i = 0; i < MAX_LAYERS; i++) {
        if (i >= layer_count || count >= MAX_ACTIVE) {
            break;
        }
        if (w[i] > MIN_WEIGHT) {
            samples[count] = layer_sample(i, dx, dy);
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
