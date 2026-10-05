global uniform float fx_time;
instance uniform float fx_phase;
uniform sampler2DArray frames : filter_linear, repeat_enable;
uniform float frame_count = 1.0;
uniform float fps = 1.0;
uniform float fx_blend;
uniform vec3 wobble_dir = vec3(0.0, 1.0, 0.0);
uniform float roll_step;
uniform float wobble_hz = 1.2;
uniform float wobble_span = 0.07;

varying flat float frame_layer;

void vertex() {
	float layer = UV2.x;
	float side = layer < 0.5 ? 0.0 : layer < 1.5 ? 1.0 : -1.0;
	float t = fx_time + fx_phase;
	float wobble = fract(t * wobble_hz) * wobble_span - wobble_span * 0.5;
	float roll = -side * roll_step;
	float c = cos(roll), s = sin(roll);
	VERTEX = mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c)) * VERTEX + wobble_dir * wobble * side;
	frame_layer = mod(floor(t * fps) + layer, frame_count);
	fx_clip = fx_scene_view_projection * (INV_VIEW_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)));
}

void fragment() {
	vec4 fx_out = fx_shade(texture(frames, vec3(UV, frame_layer)), COLOR, fx_blend, fx_clip, CAMERA_VISIBLE_LAYERS, FX_DEPTH_TESTED);
	if (fx_out.a < 0.0) discard;
	ALBEDO = fx_out.rgb * ALPHA;
	ALPHA = fx_out.a * ALPHA;
}
