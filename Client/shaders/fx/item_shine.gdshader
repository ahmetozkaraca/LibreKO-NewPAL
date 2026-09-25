shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

global uniform float fx_time;
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 albedo_color : source_color = vec4(1.0);
uniform vec3 uv_scale = vec3(1.0);
uniform vec3 uv_offset = vec3(0.0);
uniform bool use_texture = false;
uniform bool use_alpha = false;
uniform float alpha_cutoff = 0.01;
uniform float level_strength;
uniform bool pulses;
uniform float pulse_floor;
uniform float pulse_rise;
uniform float pulse_hold;
uniform float pulse_fall;
uniform float pulse_cycle = 1.0;
uniform float pulse_phase;

const float RIM_POWER = 2.8;
const float RIM_SOFT_SHARE = 0.5;
const float HALO_MIN_LOD = 3.0;
const float HALO_LOD_BIAS = 1.5;
const float DISCARD_BELOW = 0.005;
const float DETAIL_LOW = 0.08;
const float DETAIL_HIGH = 0.65;
const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);
const float FLOW_HEIGHT = 13.0;
const float FLOW_SPEED = 1.8;
const float SWIRL_X = 8.0;
const float SWIRL_Z = 6.0;
const float SWIRL_SPEED = 0.7;
const float SWIRL_DEPTH = 1.6;
const float FILAMENT_POWER = 18.0;
const float GLINT_BASE = 0.9;
const float GLINT_SWING = 0.1;
const float GLINT_SPEED = 1.4;
const float GLINT_HEIGHT = 3.0;
const float RIM_BASE = 0.6;
const float RIM_FILAMENT = 0.3;
const float DETAIL_BASE = 0.055;
const float DETAIL_FILAMENT = 0.2;
const float EDGE_BASE = 1.1;
const float EDGE_FILAMENT = 0.6;
const float HALO_GAIN = 0.7;
const vec3 GOLD_DEEP = vec3(1.0, 0.65, 0.28);
const vec3 GOLD_PALE = vec3(1.0, 0.94, 0.78);
const float GOLD_LOW = 0.2;
const float GOLD_HIGH = 1.2;

varying vec3 surface_position;
varying flat float strength;

float pulse() {
	if (!pulses) return 1.0;
	float t = mod(fx_time + pulse_phase, pulse_cycle);
	if (t < pulse_rise) return mix(pulse_floor, 1.0, t / pulse_rise);
	if (t < pulse_rise + pulse_hold) return 1.0;
	if (t < pulse_rise + pulse_hold + pulse_fall) return mix(1.0, pulse_floor, (t - pulse_rise - pulse_hold) / pulse_fall);
	return pulse_floor;
}

void vertex() {
	surface_position = VERTEX;
	strength = level_strength * pulse();
}

void fragment() {
	float fade = ALPHA;
	vec2 uv = UV * uv_scale.xy + uv_offset.xy;
	vec4 texel = albedo_color;
	if (use_texture) texel *= texture(albedo_texture, uv);
	float coverage = use_alpha ? texel.a * step(alpha_cutoff, texel.a) : 1.0;

	float rim = pow(1.0 - abs(dot(normalize(NORMAL), normalize(VIEW))), RIM_POWER);
	float edge = 0.0;
	float halo = 0.0;
	if (use_texture && use_alpha) {
		vec2 size = vec2(textureSize(albedo_texture, 0));
		float footprint = max(length(dFdx(uv) * size), length(dFdy(uv) * size));
		float soft_alpha = textureLod(albedo_texture, uv, max(HALO_MIN_LOD, log2(max(footprint, 1.0)) + HALO_LOD_BIAS)).a;
		edge = max(0.0, coverage - soft_alpha);
		halo = max(0.0, soft_alpha - coverage);
		rim *= RIM_SOFT_SHARE;
	}
	if (coverage + halo < DISCARD_BELOW) discard;
	float detail = smoothstep(DETAIL_LOW, DETAIL_HIGH, dot(texel.rgb, LUMA));
	float flow = sin(surface_position.y * FLOW_HEIGHT - TIME * FLOW_SPEED
		+ sin(surface_position.x * SWIRL_X + surface_position.z * SWIRL_Z + TIME * SWIRL_SPEED) * SWIRL_DEPTH);
	float filament = pow(max(flow, 0.0), FILAMENT_POWER);
	float glint = GLINT_BASE + GLINT_SWING * sin(TIME * GLINT_SPEED + surface_position.y * GLINT_HEIGHT);
	float energy = ((rim * (RIM_BASE + filament * RIM_FILAMENT) + detail * (DETAIL_BASE + filament * DETAIL_FILAMENT)) * coverage
		+ edge * (EDGE_BASE + filament * EDGE_FILAMENT) + halo * HALO_GAIN) * strength * fade;
	vec3 gold = mix(GOLD_DEEP, GOLD_PALE, smoothstep(GOLD_LOW, GOLD_HIGH, energy));
	ALBEDO = gold * energy * glint;
	ALPHA = 1.0;
}
