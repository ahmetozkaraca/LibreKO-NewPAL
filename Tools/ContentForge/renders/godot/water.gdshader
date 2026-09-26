shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform vec3 shallow : source_color = vec3(0.26, 0.54, 0.60);
uniform vec3 deep : source_color = vec3(0.11, 0.38, 0.54);
uniform vec3 foam : source_color = vec3(0.85, 0.9, 0.92);
uniform float lift = 0.0;
varying vec3 w_pos;
varying float steep;

void vertex() {
    w_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    steep = 1.0 - abs(normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz).y);
}

void fragment() {
    float d = texture(depth_tex, SCREEN_UV).r;
    vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, d, 1.0);
    v.xyz /= v.w;
    float thick = max(VERTEX.z - v.z, 0.0);
    float t = clamp(thick / 6.0, 0.0, 1.0);
    vec2 p = w_pos.xz;
    float wx = sin(p.x * 0.7 + p.y * 0.3) * 0.5 + sin(p.x * 1.9 - p.y * 1.3) * 0.3 + sin(p.y * 2.7 + p.x * 0.4) * 0.2;
    float wz = cos(p.y * 0.8 - p.x * 0.4) * 0.5 + cos(p.y * 2.1 + p.x * 1.1) * 0.3 + cos(p.x * 2.9 - p.y * 0.6) * 0.2;
    NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(wx * 0.06, 0.0, wz * 0.06, 0.0)).xyz);
    float edge = 1.0 - smoothstep(0.0, 0.35, thick);
    float shore = 1.0 - smoothstep(0.2, 1.4, thick);
    vec3 col = mix(mix(shallow, deep, t), shallow * 1.25, shore * 0.6);
    float streak = 0.55 + 0.25 * sin(p.x * 5.3 + sin(p.y * 1.3) * 1.5) + 0.2 * sin(p.x * 13.7 - p.y * 0.9);
    float white = clamp(edge * 0.6 + steep * 2.2 * streak, 0.0, 1.0);
    ALBEDO = mix(col, foam, white);
    ALPHA = clamp(mix(0.72, 0.95, t) + white * 0.3, 0.0, 1.0);
    EMISSION = ALBEDO * lift;
    ROUGHNESS = 0.06;
    METALLIC = 0.0;
    SPECULAR = 0.7;
}
