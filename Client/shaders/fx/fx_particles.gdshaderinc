#include "res://shaders/fx/fx_common.gdshaderinc"
#include "res://shaders/fx/fx_shape.gdshaderinc"

const float FX_GOLDEN = 0.6180340;
const float FX_RAND_SCALE = 1.0 / 16777216.0;
const uint FX_RAND_SHIFT = 8u;
const uint FX_SEED_MUL = 1664525u;
const uint FX_INDEX_MUL = 22695477u;
const uint FX_ROUND_MUL = 747796405u;
const uint FX_RAND_STEP = 0x9e3779b9u;
const int FX_ORIENT_UPRIGHT = 1;
const int FX_ORIENT_FIXED = 2;
const float FX_TINY = 0.0001;
const float FX_NO_TRAVEL = 1e-10;
const float FX_NO_DIRECTION = 1e-12;
const float FX_PARALLEL = 0.9999;

#ifdef FX_LAYERS
uniform sampler2DArray texture_albedo : filter_linear, repeat_enable;
varying flat float texture_layer;
#else
uniform sampler2D texture_albedo : filter_linear, repeat_enable;
#endif
#ifdef FX_RAMP
uniform sampler2D color_ramp : filter_linear, repeat_disable;
uniform float ramp_size = 1.0;
#endif

uniform float emit_start;
uniform float emit_end;
uniform float cycle = 1.0;
uniform float amount = 1.0;
uniform float drawn = 1.0;
uniform float explosiveness;
uniform bool one_shot;
uniform float life_randomness;
uniform vec3 emitter_origin;
uniform vec3 emitter_vel;
uniform vec3 emitter_accel;
uniform float emitter_fps = 30.0;
uniform float emitter_frames;
uniform vec3 emit_centre;
uniform sampler2D shape_keys : filter_nearest;
uniform vec3 key_counts;
uniform vec3 key_rates = vec3(30.0);
uniform vec3 emit_axis;
uniform float spread;
uniform float speed;
uniform bool gather;
uniform vec3 gather_point;
uniform vec3 box_centre;
uniform vec3 box_extent;
uniform float orbit_rate;
uniform vec3 gravity;
uniform float scale_min = 1.0;
uniform float scale_max = 1.0;
uniform float roll_rate;
uniform vec2 size_velocity;
uniform int orientation;
uniform mat3 fixed_basis;

varying vec4 particle_color;

uint fx_hash(uint x) {
	x ^= x >> 16u;
	x *= 0x7feb352du;
	x ^= x >> 15u;
	x *= 0x846ca68bu;
	x ^= x >> 16u;
	return x;
}

float fx_rand(inout uint state) {
	state = fx_hash(state + FX_RAND_STEP);
	return float(state >> FX_RAND_SHIFT) * FX_RAND_SCALE;
}

mat3 fx_spawn_basis(vec3 dir) {
	float len2 = dot(dir, dir);
	if (len2 < FX_NO_DIRECTION) return mat3(1.0);
	vec3 n = dir * inversesqrt(len2);
	if (n.z > FX_PARALLEL) return mat3(1.0);
	if (n.z < -FX_PARALLEL) return mat3(-1.0);
	vec3 k = normalize(vec3(-n.y, n.x, 0.0));
	float c = n.z;
	float s = sqrt(max(0.0, 1.0 - c * c));
	mat3 cross_k = mat3(vec3(0.0, k.z, -k.y), vec3(-k.z, 0.0, k.x), vec3(k.y, -k.x, 0.0));
	mat3 outer_k = mat3(k * k.x, k * k.y, k * k.z);
	return mat3(c) + cross_k * s + outer_k * (1.0 - c);
}

vec3 fx_turn(vec3 v, vec3 k, float a) {
	float c = cos(a);
	float s = sin(a);
	return v * c + cross(k, v) * s + k * dot(k, v) * (1.0 - c);
}

vec3 fx_emitter_offset(float t) {
	if (emitter_frames <= 0.0) return vec3(0.0);
	float frame = mod(t * emitter_fps, emitter_frames);
	vec3 pos = key_counts.x > 0.5 ? fx_shape_key(shape_keys, FX_POS_ROW, key_counts.x, key_rates.x, frame).xyz : vec3(0.0);
	vec4 rot = key_counts.y > 0.5 ? fx_shape_key(shape_keys, FX_ROT_ROW, key_counts.y, key_rates.y, frame) : vec4(0.0, 0.0, 0.0, 1.0);
	vec3 scale = key_counts.z > 0.5 ? fx_shape_key(shape_keys, FX_SCALE_ROW, key_counts.z, key_rates.z, frame).xyz : vec3(1.0);
	return pos + fx_quat_basis(rot) * (scale * emit_centre);
}

vec3 fx_emitter_at(float t) {
	return emitter_origin + emitter_vel * t + 0.5 * emitter_accel * (t * t) + fx_emitter_offset(t);
}

vec3 fx_emitter_travel(float t) {
	if (emitter_frames <= 0.0) return emitter_vel + emitter_accel * t;
	return fx_emitter_at(t) - fx_emitter_at(t - 1.0 / max(emitter_fps, FX_TINY));
}

void vertex() {
	float spawn = INSTANCE_CUSTOM.x;
	float fx_scale = INSTANCE_CUSTOM.y;
	float inst_alpha = INSTANCE_CUSTOM.z;
	uint seed = uint(INSTANCE_CUSTOM.w);
	vec3 drift = COLOR.xyz;
	float density = COLOR.w;
	float index = floor(UV2.x * amount / max(drawn, 1.0));
	float t = fx_time - spawn - emit_start;
	float phase = index / amount * (1.0 - explosiveness) * cycle;
	float local_t = t - phase;
	float round_index = floor(local_t / cycle);
	float birth = round_index * cycle + phase;
	float age = local_t - round_index * cycle;
	bool alive = fract(index * FX_GOLDEN) < density && t >= 0.0 && local_t >= 0.0 && inst_alpha > 0.0
		&& !(one_shot && round_index > 0.0) && !(emit_end > 0.0 && birth >= emit_end) && !part_blinked(t);
	uint state = fx_hash(seed * FX_SEED_MUL + uint(index) * FX_INDEX_MUL + uint(max(round_index, 0.0)) * FX_ROUND_MUL);
	float particle_life = cycle * (1.0 - life_randomness * fx_rand(state));
	alive = alive && age < particle_life;
	VERTEX = fx_hidden_vertex();
	particle_color = vec4(0.0);
	fx_cover = 0.0;
	if (alive) {
		vec3 box = vec3(fx_rand(state), fx_rand(state), fx_rand(state)) * 2.0 - 1.0;
		float tilt = (fx_rand(state) * 2.0 - 1.0) * radians(spread);
		float roll = fx_rand(state) * TAU;
		float scale_rand = fx_rand(state);
		float orbit_phase = one_shot ? 0.0 : fx_rand(state) * TAU;
		vec3 emitter = fx_emitter_at(birth);
		vec3 axis = emit_axis;
		if (dot(axis, axis) > FX_NO_TRAVEL) axis = fx_spawn_basis(fx_emitter_travel(birth)) * axis;
		bool aimed = dot(axis, axis) > FX_NO_TRAVEL;
		mat3 arc = aimed ? fx_spawn_basis(axis) : mat3(1.0);
		vec3 start = arc * (box_centre + box * box_extent) * fx_scale;
		vec3 velocity = vec3(0.0);
		if (gather) {
			vec3 toward = arc * gather_point - start;
			if (dot(toward, toward) > FX_NO_TRAVEL) velocity = normalize(toward) * speed * fx_scale;
		} else if (aimed) {
			velocity = arc * vec3(sin(tilt) * cos(roll), sin(tilt) * sin(roll), cos(tilt)) * speed * fx_scale;
		}
		vec3 travel = start + velocity * age;
		if (abs(orbit_rate) > 0.0) travel = fx_turn(travel, aimed ? normalize(axis) : vec3(0.0, 0.0, 1.0), orbit_phase + orbit_rate * age);
		vec3 centre = (MODEL_MATRIX * vec4(emitter + travel, 1.0)).xyz + 0.5 * gravity * (age * age) - drift * age;
		vec3 node_scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
		float scale = mix(scale_min, scale_max, scale_rand) * fx_scale;
		vec2 size = max(vec2(0.0), scale * node_scale.xy + size_velocity * age);
		float angle = age * roll_rate;
		vec2 corner = mat2(vec2(cos(angle), sin(angle)), vec2(-sin(angle), cos(angle))) * (VERTEX.xy * size);
		mat3 facing = mat3(INV_VIEW_MATRIX);
		if (orientation == FX_ORIENT_UPRIGHT) {
			vec3 right = cross(vec3(0.0, 1.0, 0.0), INV_VIEW_MATRIX[2].xyz);
			right = length(right) > FX_TINY ? normalize(right) : vec3(1.0, 0.0, 0.0);
			facing = mat3(right, vec3(0.0, 1.0, 0.0), cross(right, vec3(0.0, 1.0, 0.0)));
		} else if (orientation == FX_ORIENT_FIXED) {
			facing = mat3(MODEL_MATRIX[0].xyz / max(node_scale.x, FX_TINY),
				MODEL_MATRIX[1].xyz / max(node_scale.y, FX_TINY),
				MODEL_MATRIX[2].xyz / max(node_scale.z, FX_TINY)) * fixed_basis;
		}
		vec3 world = centre + facing * vec3(corner, 0.0);
		float frame = floor(age * texture_fps);
		float cell = mod(frame, atlas_frames);
		UV = (UV + vec2(mod(cell, atlas_grid.x), floor(cell / atlas_grid.x))) / atlas_grid;
#ifdef FX_LAYERS
		texture_layer = mod(frame, frame_count);
#endif
		particle_color = vec4(1.0);
#ifdef FX_RAMP
		float ramp_t = clamp(age / max(particle_life, FX_TINY), 0.0, 1.0);
		particle_color = texture(color_ramp, vec2((ramp_t * (ramp_size - 1.0) + 0.5) / ramp_size, 0.5));
#endif
		if (fade_in > 0.0) particle_color.a *= clamp(age / fade_in, 0.0, 1.0);
		if (fade_out > 0.0) particle_color.a *= clamp((particle_life - age) / fade_out, 0.0, 1.0);
		fx_cover = inst_alpha * fx_coverage_fade(centre, max(size.x, size.y) * 0.5, INV_VIEW_MATRIX[3].xyz);
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	}
	fx_clip = fx_view_clip(VERTEX, INV_VIEW_MATRIX);
}

void fragment() {
#ifdef FX_LAYERS
	vec4 tex = texture(texture_albedo, vec3(UV, texture_layer));
#else
	vec4 tex = texture(texture_albedo, UV);
#endif
	vec4 fx_out = fx_shade(tex, particle_color, fx_blend, fx_clip, CAMERA_VISIBLE_LAYERS, FX_DEPTH_TESTED);
	if (fx_out.a < 0.0) discard;
	ALBEDO = fx_out.rgb * fx_cover;
	ALPHA = fx_out.a * fx_cover;
}
