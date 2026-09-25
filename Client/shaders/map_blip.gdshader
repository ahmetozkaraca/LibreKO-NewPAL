shader_type canvas_item;
render_mode blend_mix;

const vec4 OUTLINE = vec4(0.0, 0.0, 0.0, 0.7);

varying vec4 shape;

void vertex() {
	shape = INSTANCE_CUSTOM;
}

void fragment() {
	float d = length((UV - vec2(0.5)) * 2.0 * shape.w);
	float radius = shape.x;
	if (shape.z > 0.0) {
		float ring = clamp(shape.z * 0.5 + 0.5 - abs(d - radius), 0.0, 1.0);
		COLOR = vec4(COLOR.rgb, COLOR.a * ring);
	} else {
		float inner = clamp(radius + 0.5 - d, 0.0, 1.0) * COLOR.a;
		float outer = shape.y > 0.0 ? clamp(radius + shape.y + 0.5 - d, 0.0, 1.0) * OUTLINE.a : 0.0;
		float a = inner + outer * (1.0 - inner);
		if (a <= 0.0) discard;
		COLOR = vec4((COLOR.rgb * inner + OUTLINE.rgb * outer * (1.0 - inner)) / a, a);
	}
}
