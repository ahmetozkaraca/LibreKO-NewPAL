shader_type canvas_item;
render_mode blend_mix;

const float EDGE_INSET = 1.0;
const float INNER_INSET = 5.0;
const float SIDES = 4.0;

uniform vec2 orb_size;
uniform float fill = 0.0;

varying vec2 local;

void vertex() {
	local = VERTEX;
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
	vec2 ab = b - a;
	float t = clamp(dot(p - a, ab) / max(dot(ab, ab), 1e-6), 0.0, 1.0);
	return length(p - a - ab * t);
}

float line_cover(float dist, float width) {
	return clamp(width * 0.5 + 0.5 - dist, 0.0, 1.0);
}

float diamond_edge(vec2 d, float r) {
	return abs(abs(d.x) + abs(d.y) - r) * 0.70710678;
}

vec4 over(vec4 acc, vec3 rgb, float a) {
	return vec4(rgb * a, a) + acc * (1.0 - a);
}

vec2 corner(int i, vec2 c, float r) {
	int k = i % 4;
	if (k == 0) return c + vec2(0.0, r);
	if (k == 1) return c + vec2(-r, 0.0);
	if (k == 2) return c + vec2(0.0, -r);
	return c + vec2(r, 0.0);
}

void fragment() {
	float s = min(orb_size.x, orb_size.y);
	if (s <= 0.0) discard;
	float r = s * 0.5 - EDGE_INSET;
	vec2 c = orb_size * 0.5;
	vec2 d = local - c;
	vec4 acc = vec4(0.0);

	float inside = clamp(0.5 - (abs(d.x) + abs(d.y) - r) * 0.70710678, 0.0, 1.0);
	acc = over(acc, vec3(0.115, 0.120, 0.125), 0.97 * inside);
	float edge = diamond_edge(d, r);
	acc = over(acc, vec3(0.025, 0.027, 0.030), 0.98 * line_cover(edge, 3.0));
	acc = over(acc, vec3(0.24, 0.22, 0.17), 0.92 * line_cover(edge, 1.25));
	acc = over(acc, vec3(0.25, 0.27, 0.28), 0.78 * line_cover(diamond_edge(d, r - INNER_INSET), 1.0));

	float remaining = clamp(fill, 0.0, 1.0) * SIDES;
	float gauge = 1e6;
	for (int i = 0; i < 4; i++) {
		float amount = clamp(remaining - float(i), 0.0, 1.0);
		if (amount <= 0.0) break;
		vec2 a = corner(i, c, r);
		vec2 b = mix(a, corner(i + 1, c, r), amount);
		gauge = min(gauge, segment_distance(local, a, b));
	}
	acc = over(acc, vec3(0.86, 0.64, 0.22), 0.18 * line_cover(gauge, 4.0));
	acc = over(acc, vec3(0.86, 0.66, 0.27), 0.98 * line_cover(gauge, 1.6));
	acc = over(acc, vec3(1.00, 0.82, 0.39), 0.72 * line_cover(gauge, 0.65));

	if (acc.a <= 0.0) discard;
	COLOR = vec4(acc.rgb / acc.a, acc.a);
}
