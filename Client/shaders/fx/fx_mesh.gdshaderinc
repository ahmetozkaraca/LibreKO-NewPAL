#include "res://shaders/fx/fx_common.gdshaderinc"
#include "res://shaders/fx/fx_shape.gdshaderinc"

const float FX_SCALE_STEP = 1.0 / 90.0;

#ifdef FX_LAYERS
uniform sampler2DArray texture_albedo : filter_linear, repeat_enable;
varying flat float texture_layer;
#else
uniform sampler2D texture_albedo : filter_linear, repeat_enable;
#endif
uniform vec4 albedo = vec4(1.0);
uniform bool texture_loop;
uniform vec3 init_pos;
uniform vec3 init_vel;
uniform vec3 accel;
uniform vec3 rot_vel;
uniform vec3 unit_scale = vec3(1.0);
uniform vec3 scale_vel;
uniform vec3 scale_accel;
uniform bool view_fix;
uniform bool uv_move;
uniform vec2 texture_move;
uniform float mesh_fps = 30.0;
uniform bool shape_loop;
uniform float whole_frame;
uniform vec3 base_scale = vec3(1.0);
uniform vec4 base_rot = vec4(0.0, 0.0, 0.0, 1.0);
uniform sampler2D shape_keys : filter_nearest;
uniform vec3 key_counts;
uniform vec3 key_rates = vec3(30.0);

varying float part_a;

mat3 fx_rot_x(float a) {
	float c = cos(a), s = sin(a);
	return mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, c, s), vec3(0.0, -s, c));
}

mat3 fx_rot_y(float a) {
	float c = cos(a), s = sin(a);
	return mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c));
}

mat3 fx_rot_z(float a) {
	float c = cos(a), s = sin(a);
	return mat3(vec3(c, s, 0.0), vec3(-s, c, 0.0), vec3(0.0, 0.0, 1.0));
}

float fx_shape_frame(float frame) {
	if (whole_frame <= 1.0) return 0.0;
	float span = whole_frame - 1.0;
	frame = shape_loop ? mod(frame, span) : min(frame, span);
	return max(0.0, frame);
}

void vertex() {
	float spawn = INSTANCE_CUSTOM.x;
	float fx_scale = INSTANCE_CUSTOM.y;
	float inst_alpha = INSTANCE_CUSTOM.z;
	float t = fx_time - spawn - start_time;
	vec3 pos = init_pos + init_vel * t + 0.5 * accel * (t * t);
	vec3 s_pos = init_pos;
	vec3 s_scale = base_scale;
	vec4 s_rot = base_rot;
	float frame = fx_shape_frame(t * mesh_fps);
	if (key_counts.x > 0.5) s_pos = fx_shape_key(shape_keys, FX_POS_ROW, key_counts.x, key_rates.x, frame).xyz;
	if (key_counts.y > 0.5) s_rot = fx_shape_key(shape_keys, FX_ROT_ROW, key_counts.y, key_rates.y, frame);
	if (key_counts.z > 0.5) s_scale = fx_shape_key(shape_keys, FX_SCALE_ROW, key_counts.z, key_rates.z, frame).xyz;
	float swell = t * t * (t + FX_SCALE_STEP) / (2.0 * FX_SCALE_STEP);
	vec3 runtime_scale = max(vec3(0.0), (unit_scale + scale_vel * t + scale_accel * swell) * fx_scale);
	vec3 spin = rot_vel * t;
	mat3 orient = fx_rot_y(spin.y) * fx_rot_x(spin.x) * fx_rot_z(spin.z);
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 centre = (MODEL_MATRIX * vec4(pos, 1.0)).xyz;
	if (view_fix) {
		vec3 to_cam = eye - centre;
		to_cam.y = 0.0;
		if (dot(to_cam, to_cam) > 1e-6) {
			mat3 parent = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), normalize(MODEL_MATRIX[2].xyz));
			orient = transpose(parent) * fx_rot_y(atan(-to_cam.x, -to_cam.z)) * orient;
		}
	}
	mat3 part_basis = orient * mat3(vec3(runtime_scale.x, 0.0, 0.0), vec3(0.0, runtime_scale.y, 0.0), vec3(0.0, 0.0, runtime_scale.z));
	mat3 shape_basis = fx_quat_basis(s_rot) * mat3(vec3(s_scale.x, 0.0, 0.0), vec3(0.0, s_scale.y, 0.0), vec3(0.0, 0.0, s_scale.z));
	vec3 local = part_basis * (shape_basis * VERTEX) + pos + part_basis * s_pos;
	vec3 world = (MODEL_MATRIX * vec4(local, 1.0)).xyz;
	part_a = part_alpha(t);
	fx_cover = inst_alpha;
	if (uv_move) UV += texture_move * t;
#ifdef FX_LAYERS
	float tex_frame = texture_fps > 0.0 ? max(0.0, floor(t * texture_fps)) : 0.0;
	texture_layer = texture_loop ? mod(tex_frame, frame_count) : min(tex_frame, frame_count - 1.0);
#endif
	VERTEX = part_shown(t) && inst_alpha > 0.0 ? (VIEW_MATRIX * vec4(world, 1.0)).xyz : fx_hidden_vertex();
	fx_clip = fx_view_clip(VERTEX, INV_VIEW_MATRIX);
}

void fragment() {
#ifdef FX_LAYERS
	vec4 tex = texture(texture_albedo, vec3(UV, texture_layer));
#else
	vec4 tex = texture(texture_albedo, UV);
#endif
	vec4 fx_out = fx_shade(tex, albedo * vec4(1.0, 1.0, 1.0, part_a), fx_blend, fx_clip, CAMERA_VISIBLE_LAYERS, FX_DEPTH_TESTED);
	if (fx_out.a < 0.0) discard;
	ALBEDO = fx_out.rgb * fx_cover;
	ALPHA = fx_out.a * fx_cover;
}
