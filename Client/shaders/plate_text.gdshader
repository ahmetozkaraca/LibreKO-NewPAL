shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D atlas : source_color, filter_linear, repeat_disable;
uniform float pixel_size;

varying vec4 tint;

vec3 to_linear(vec3 c) {
	return mix(pow((c + vec3(0.055)) * (1.0 / 1.055), vec3(2.4)), c * (1.0 / 12.92), lessThan(c, vec3(0.04045)));
}

void vertex() {
	vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0));
	vec2 anchor = round((clip.xy / clip.w * 0.5 + 0.5) * VIEWPORT_SIZE) / VIEWPORT_SIZE * 2.0 - 1.0;
	vec2 texel = MODEL_MATRIX[1].xy + VERTEX.xy * MODEL_MATRIX[0].xy;
	vec2 ndc = anchor + texel * pixel_size * vec2(PROJECTION_MATRIX[0][0], PROJECTION_MATRIX[1][1]);
	POSITION = vec4(ndc * clip.w, clip.z, clip.w);
	UV = MODEL_MATRIX[2].xy + UV * INSTANCE_CUSTOM.xy;
	tint = vec4(to_linear(COLOR.rgb), COLOR.a);
}

void fragment() {
	vec4 tex = texture(atlas, UV);
	float a = tex.a * tint.a;
	ALBEDO = tex.rgb * tint.rgb * tint.a;
	ALPHA = a;
}
