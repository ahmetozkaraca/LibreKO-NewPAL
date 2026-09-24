shader_type spatial;
uniform sampler2DArray tiles : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2DArray tiles_srgb : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D splat : filter_nearest, repeat_disable;
uniform float cell_size = 4.0;
uniform int map_cells = 1;
varying vec2 v_cell;

const int NO_TILE_LOW = 255;
const int DIR_MASK = 7;
const int HIGH_SHIFT = 3;
const int LOW_BITS = 8;
// .gtd dir d flips the cell fraction f into tile UV: u = dot(DIR_U[d].xy, f) + DIR_U[d].z (handoff §8).
const vec3 DIR_U[8] = vec3[8](vec3(1.0, 0.0, 0.0), vec3(0.0, -1.0, 1.0), vec3(-1.0, 0.0, 1.0), vec3(0.0, 1.0, 0.0),
                              vec3(-1.0, 0.0, 1.0), vec3(0.0, -1.0, 1.0), vec3(1.0, 0.0, 0.0), vec3(0.0, 1.0, 0.0));
const vec3 DIR_V[8] = vec3[8](vec3(0.0, -1.0, 1.0), vec3(-1.0, 0.0, 1.0), vec3(0.0, 1.0, 0.0), vec3(1.0, 0.0, 0.0),
                              vec3(0.0, -1.0, 1.0), vec3(1.0, 0.0, 0.0), vec3(0.0, 1.0, 0.0), vec3(-1.0, 0.0, 1.0));

vec3 srgb_to_linear(vec3 c) {
    vec3 lo = c / 12.92;
    vec3 hi = pow(max((c + 0.055) / 1.055, vec3(0.0)), vec3(2.4));
    return mix(lo, hi, step(vec3(0.04045), c));
}

vec2 tile_uv(int d, vec2 f) {
    return vec2(dot(DIR_U[d].xy, f) + DIR_U[d].z, dot(DIR_V[d].xy, f) + DIR_V[d].z);
}

vec2 tile_grad(int d, vec2 g) {
    return vec2(dot(DIR_U[d].xy, g), dot(DIR_V[d].xy, g));
}

void vertex() {
    v_cell = vec2(-VERTEX.x, VERTEX.z) / cell_size;
}

void fragment() {
    ivec2 cell = clamp(ivec2(floor(v_cell)), ivec2(0), ivec2(map_cells - 1));
    vec2 f = v_cell - vec2(cell);
    ivec4 s = ivec4(round(texelFetch(splat, cell, 0) * 255.0));
    int d1 = s.b & DIR_MASK;
    int hi1 = s.b >> HIGH_SHIFT;
    int hi2 = s.a >> HIGH_SHIFT;
    float l1 = (s.r == NO_TILE_LOW && hi1 == 0) ? 0.0 : float(s.r | (hi1 << LOW_BITS));
    vec2 gx = dFdx(v_cell);
    vec2 gy = dFdy(v_cell);
    vec2 uv1 = tile_uv(d1, f);
    if (s.g == NO_TILE_LOW && hi2 == 0) {
        ALBEDO = textureGrad(tiles, vec3(uv1, l1), tile_grad(d1, gx), tile_grad(d1, gy)).rgb;
    } else {
        int d2 = s.a & DIR_MASK;
        float l2 = float(s.g | (hi2 << LOW_BITS));
        vec3 e1 = textureGrad(tiles_srgb, vec3(uv1, l1), tile_grad(d1, gx), tile_grad(d1, gy)).rgb;
        vec3 e2 = textureGrad(tiles_srgb, vec3(tile_uv(d2, f), l2), tile_grad(d2, gx), tile_grad(d2, gy)).rgb;
        ALBEDO = srgb_to_linear(min(e1 + e2, vec3(1.0)));
    }
    ROUGHNESS = 1.0;
}
