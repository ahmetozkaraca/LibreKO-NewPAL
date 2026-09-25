shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 back_color : source_color;
uniform vec4 fill_color : source_color;

varying float fill;
varying float fade;

void vertex() {
	vec3 world = MODEL_MATRIX[3].xyz
		+ INV_VIEW_MATRIX[0].xyz * VERTEX.x * MODEL_MATRIX[0].x
		+ INV_VIEW_MATRIX[1].xyz * VERTEX.y * MODEL_MATRIX[0].y;
	POSITION = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(world, 1.0));
	fill = INSTANCE_CUSTOM.x;
	fade = COLOR.a;
}

void fragment() {
	vec4 colour = UV.x < fill ? fill_color : back_color;
	ALBEDO = colour.rgb;
	ALPHA = colour.a * fade;
}
