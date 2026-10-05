#include "res://shaders/fx/fx_common.gdshaderinc"
#ifdef FX_GROUND
#include "res://shaders/fx/fx_ground.gdshaderinc"
#endif

#ifdef FX_LAYERS
uniform sampler2DArray texture_albedo : filter_linear, repeat_enable;
varying flat float texture_layer;
#else
uniform sampler2D texture_albedo : filter_linear, repeat_enable;
#endif

uniform vec3 init_pos;
uniform vec3 init_vel;
uniform vec3 accel;
uniform vec2 size = vec2(1.0);
uniform vec2 size_vel;
uniform vec2 size_accel;
uniform float spin_rate;
uniform bool explicit_rot;
uniform mat3 fixed_basis;
uniform float gap;

varying float part_a;

void vertex() {
	float spawn = INSTANCE_CUSTOM.x;
	float fx_scale = INSTANCE_CUSTOM.y;
	float inst_alpha = INSTANCE_CUSTOM.z;
	float t = fx_time - spawn - start_time;
	part_a = part_alpha(t);
	UV = part_uv(UV, t);
#ifdef FX_LAYERS
	texture_layer = part_layer(t);
#endif
	vec2 base = max(vec2(0.01), size * fx_scale);
	vec2 extent = max(vec2(0.001), base + (size_vel * t + 0.5 * size_accel * (t * t)) * fx_scale);
	vec3 pos = init_pos + init_vel * t + 0.5 * accel * (t * t);
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
#ifdef FX_GROUND
	float angle = spin_rate * t;
	float c = cos(angle);
	float s = sin(angle);
	vec2 half_extent = extent * 0.5;
	vec3 corner = vec3(c * VERTEX.x * half_extent.x + s * VERTEX.z * half_extent.y, 0.0,
		-s * VERTEX.x * half_extent.x + c * VERTEX.z * half_extent.y);
	vec3 centre = (MODEL_MATRIX * vec4(pos, 1.0)).xyz;
	vec3 world = (MODEL_MATRIX * vec4(pos + corner, 1.0)).xyz;
	float ground;
	if (fx_ground_height(world.xz, ground) || fx_ground_height(centre.xz, ground)) {
		world.y = ground + gap;
	} else {
		world.y += gap;
	}
	float radius = max(extent.x, extent.y) * 0.5 * length(MODEL_MATRIX[0].xyz);
#else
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
	vec3 centre = (MODEL_MATRIX * vec4(pos, 1.0)).xyz;
	vec3 world = basis * vec3(VERTEX.xy * extent, VERTEX.z) + centre;
	float radius = max(extent.x, extent.y) * 0.5 * length(parent[0]);
#endif
	fx_cover = inst_alpha * fx_coverage_fade(centre, radius, eye);
	VERTEX = part_shown(t) && inst_alpha > 0.0 ? (VIEW_MATRIX * vec4(world, 1.0)).xyz : fx_hidden_vertex();
	fx_clip = fx_view_clip(VERTEX, INV_VIEW_MATRIX);
}

void fragment() {
#ifdef FX_LAYERS
	vec4 tex = texture(texture_albedo, vec3(UV, texture_layer));
#else
	vec4 tex = texture(texture_albedo, UV);
#endif
	vec4 fx_out = fx_shade(tex, vec4(1.0, 1.0, 1.0, part_a), fx_blend, fx_clip, CAMERA_VISIBLE_LAYERS, FX_DEPTH_TESTED);
	if (fx_out.a < 0.0) discard;
	ALBEDO = fx_out.rgb * fx_cover;
	ALPHA = fx_out.a * fx_cover;
}
