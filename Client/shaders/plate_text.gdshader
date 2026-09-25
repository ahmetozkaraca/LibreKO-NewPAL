shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_always, cull_disabled, shadows_disabled, fog_disabled;

// Plates sit just in front of the near plane, nearer plates in front of farther ones.
const float DEPTH_SPAN = 0.001;
const float DEPTH_RANGE = 1024.0;
const float COVERAGE_CUTOFF = 0.02;
const vec4 CULLED = vec4(2.0, 2.0, 2.0, 1.0);

uniform sampler2D atlas : source_color, filter_linear, repeat_disable;
uniform sampler2D anchors : filter_nearest, repeat_disable;
uniform float pixel_size;
uniform float camera_near;

varying vec4 tint;

vec3 to_linear(vec3 c) {
	return mix(pow((c + vec3(0.055)) * (1.0 / 1.055), vec3(2.4)), c * (1.0 / 12.92), lessThan(c, vec3(0.04045)));
}

void vertex() {
	int slot = int(INSTANCE_CUSTOM.z);
	int width = textureSize(anchors, 0).x;
	vec4 anchor = texelFetch(anchors, ivec2(slot % width, slot / width), 0);
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(anchor.xyz, 1.0));
	if (anchor.w <= 0.0 || clip.w < camera_near) {
		POSITION = CULLED;
	} else {
		vec2 center = round((clip.xy / clip.w * 0.5 + 0.5) * VIEWPORT_SIZE) / VIEWPORT_SIZE * 2.0 - 1.0;
		vec2 texel = MODEL_MATRIX[1].xy + VERTEX.xy * MODEL_MATRIX[0].xy;
		vec2 ndc = center + texel * pixel_size * vec2(PROJECTION_MATRIX[0][0], PROJECTION_MATRIX[1][1]);
		float depth = 1.0 - DEPTH_SPAN * min(clip.w / DEPTH_RANGE, 1.0);
		POSITION = vec4(ndc * clip.w, depth * clip.w, clip.w);
	}
	UV = MODEL_MATRIX[2].xy + UV * INSTANCE_CUSTOM.xy;
	tint = vec4(to_linear(COLOR.rgb), COLOR.a * anchor.w);
}

void fragment() {
	vec4 tex = texture(atlas, UV);
	float a = tex.a * tint.a;
	if (a < COVERAGE_CUTOFF) {
		discard;
	}
	ALBEDO = tex.rgb * tint.rgb * tint.a;
	ALPHA = a;
}
