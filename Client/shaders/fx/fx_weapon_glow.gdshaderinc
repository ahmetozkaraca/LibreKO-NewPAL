global uniform float fx_time;
instance uniform float fx_phase;
uniform sampler2DArray frames : source_color, filter_linear, repeat_enable;
uniform float frame_count = 1.0;
uniform float fps = 1.0;
uniform float layer;
uniform vec4 tint : source_color = vec4(1.0);
uniform vec3 wobble_dir = vec3(0.0, 1.0, 0.0);
uniform float roll;
uniform float wobble_sign;
uniform float wobble_hz = 1.2;
uniform float wobble_span = 0.07;

varying flat float frame_layer;

void vertex() {
	float t = fx_time + fx_phase;
	float wobble = fract(t * wobble_hz) * wobble_span - wobble_span * 0.5;
	float c = cos(roll), s = sin(roll);
	VERTEX = mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c)) * VERTEX + wobble_dir * wobble * wobble_sign;
	frame_layer = mod(floor(t * fps) + layer, frame_count);
}

void fragment() {
	vec4 tex = texture(frames, vec3(UV, frame_layer));
	ALBEDO = tex.rgb * tint.rgb;
	ALPHA *= tex.a * tint.a;
}
