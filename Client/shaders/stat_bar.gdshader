shader_type canvas_item;
render_mode blend_mix;

const float FLOW_WRAP = 120.0;
const int STREAKS = 18;
const int SPARKLES = 76;
const int PULSE_EVERY = 13;
const int DOTS = 7;
const float SKEW = 14.0;

uniform int style = 1;
uniform vec2 s0;
uniform vec2 s1;
uniform vec2 s2;
uniform vec2 s3;
uniform vec2 bar_size;
uniform vec4 fill_color = vec4(1.0);
uniform float fill = 1.0;
uniform float edge_dark = 0.45;
uniform float core_boost = 0.0;

varying vec2 local;

void vertex() {
	local = VERTEX;
}

float cross2(vec2 a, vec2 b) {
	return a.x * b.y - a.y * b.x;
}

vec2 inv_bilinear(vec2 p, vec2 a, vec2 b, vec2 c, vec2 d) {
	vec2 e = b - a;
	vec2 f = d - a;
	vec2 g = a - b + c - d;
	vec2 h = p - a;
	float k2 = cross2(g, f);
	float k1 = cross2(e, f) + cross2(h, g);
	float k0 = cross2(h, e);
	if (abs(k2) < 1e-4) {
		float v = -k0 / k1;
		return vec2((h.x - f.x * v) / (e.x + g.x * v), v);
	}
	float w = k1 * k1 - 4.0 * k0 * k2;
	if (w < 0.0) return vec2(-1.0);
	w = sqrt(w);
	float ik2 = 0.5 / k2;
	float v = (-k1 - w) * ik2;
	float u = (h.x - f.x * v) / (e.x + g.x * v);
	if (u < 0.0 || u > 1.0 || v < 0.0 || v > 1.0) {
		v = (-k1 + w) * ik2;
		u = (h.x - f.x * v) / (e.x + g.x * v);
	}
	return vec2(u, v);
}

bool inside(vec2 uv) {
	return uv.x >= 0.0 && uv.x <= 1.0 && uv.y >= 0.0 && uv.y <= 1.0;
}

vec2 quad_point(vec2 a, vec2 b, vec2 c, vec2 d, float u, float v) {
	return mix(mix(a, b, u), mix(d, c, u), v);
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
	vec2 ab = b - a;
	float t = clamp(dot(p - a, ab) / max(dot(ab, ab), 1e-6), 0.0, 1.0);
	return length(p - a - ab * t);
}

float outline_distance(vec2 p, vec2 a, vec2 b, vec2 c, vec2 d) {
	return min(min(segment_distance(p, a, b), segment_distance(p, b, c)),
		min(segment_distance(p, c, d), segment_distance(p, d, a)));
}

float line_cover(float dist, float width) {
	return clamp(width * 0.5 + 0.5 - dist, 0.0, 1.0);
}

float dot_cover(float dist, float radius) {
	return clamp(radius + 0.5 - dist, 0.0, 1.0) * min(1.0, 4.0 * radius * radius);
}

float hash01(int value) {
	uint x = uint(value);
	x ^= x >> 16u;
	x *= 0x7feb352du;
	x ^= x >> 15u;
	x *= 0x846ca68bu;
	x ^= x >> 16u;
	return float(x & 0x00ffffffu) / 16777215.0;
}

vec3 lightened(vec3 c, float amount) {
	return c + (vec3(1.0) - c) * amount;
}

vec3 darkened(vec3 c, float amount) {
	return c * (1.0 - amount);
}

vec4 over(vec4 acc, vec3 rgb, float a) {
	return vec4(rgb * a, a) + acc * (1.0 - a);
}

vec4 ribbon(vec2 p) {
	vec4 acc = vec4(0.0);
	vec2 uv = inv_bilinear(p, s0, s1, s2, s3);
	bool in_shape = inside(uv);
	if (in_shape) acc = over(acc, vec3(0.035, 0.038, 0.040), 0.90);

	if (fill > 0.0) {
		float t = mod(TIME, FLOW_WRAP);
		vec3 edge = darkened(fill_color.rgb, edge_dark);
		float breathe = 0.19 + sin(t * 0.62) * 0.025;
		vec3 core = lightened(fill_color.rgb, breathe + core_boost);
		float a = fill_color.a;
		if (in_shape && uv.x <= fill) {
			acc = over(acc, edge, a);
			if (uv.y >= 0.22 && uv.y <= 0.72) acc = over(acc, mix(edge, core, (uv.y - 0.22) / 0.50), a);
			if (uv.y >= 0.48 && uv.y <= 0.88) acc = over(acc, mix(core, edge, (uv.y - 0.48) / 0.40), a);
		}

		float right = mix(s0, s1, fill).x;
		for (int i = 0; i < STREAKS; i++) {
			float speed = 0.010 + hash01(i * 73 + 9) * 0.012;
			float u = mod(hash01(i * 17 + 3) + t * speed, 1.0);
			float v = 0.20 + hash01(i * 29 + 11) * 0.60;
			vec2 at = quad_point(s0, s1, s2, s3, u * fill, v);
			float len = min(4.0 + hash01(i * 43 + 7) * 10.0, max(0.0, right - at.x - 1.5));
			if (len < 0.5) continue;
			float d = segment_distance(p, at, at + vec2(len, 0.15));
			if (d > 2.5) continue;
			acc = over(acc, vec3(1.0, 1.0, 0.88), 0.025 * line_cover(d, 3.0));
			acc = over(acc, vec3(1.0, 1.0, 0.90), 0.075 * line_cover(d, 0.7));
		}

		for (int i = 0; i < SPARKLES; i++) {
			float speed = 0.006 + hash01(i * 53 + 19) * 0.016;
			float u = mod(hash01(i * 31 + 5) + t * speed, 1.0);
			float v = 0.13 + hash01(i * 47 + 13) * 0.74;
			vec2 at = quad_point(s0, s1, s2, s3, u * fill, v);
			float d = length(p - at);
			if (d > 3.5) continue;
			float radius = 0.22 + hash01(i * 67 + 23) * 0.52;
			acc = over(acc, vec3(1.0, 1.0, 0.88), (0.08 + radius * 0.10) * dot_cover(d, radius));
			if (i % PULSE_EVERY == 0) {
				float pulse = 0.5 + 0.5 * sin(t * 1.15 + float(i) * 1.7);
				acc = over(acc, vec3(1.0, 1.0, 0.90), (0.025 + pulse * 0.025) * dot_cover(d, 1.8 + pulse * 0.8));
				acc = over(acc, vec3(1.0, 1.0, 0.92), (0.22 + pulse * 0.20) * dot_cover(d, 0.45 + pulse * 0.30));
			}
		}
	}

	float border = outline_distance(p, s0, s1, s2, s3);
	acc = over(acc, fill_color.rgb, 0.13 * line_cover(border, 3.0));
	acc = over(acc, vec3(0.055, 0.060, 0.060), 0.96 * line_cover(border, 1.5));
	acc = over(acc, vec3(0.56, 0.48, 0.27), 0.48 * line_cover(border, 0.75));
	return acc;
}

vec4 skewed(vec2 p) {
	float w = bar_size.x;
	float h = bar_size.y;
	vec2 o0 = vec2(SKEW, 0.0);
	vec2 o1 = vec2(w, 0.0);
	vec2 o2 = vec2(w - SKEW, h);
	vec2 o3 = vec2(0.0, h);
	vec4 acc = vec4(0.0);
	if (inside(inv_bilinear(p, o0, o1, o2, o3))) acc = over(acc, vec3(0.025, 0.026, 0.030), 0.92);

	if (fill > 0.0) {
		vec2 f0 = vec2(SKEW + 2.0, 3.0);
		vec2 f1 = vec2(w - 3.0, 3.0);
		vec2 f2 = vec2(w - SKEW - 2.0, h - 3.0);
		vec2 f3 = vec2(3.0, h - 3.0);
		vec2 fuv = inv_bilinear(p, f0, f1, f2, f3);
		if (inside(fuv) && fuv.x <= fill) {
			vec3 top = lightened(fill_color.rgb, 0.34);
			vec3 bottom = darkened(fill_color.rgb, 0.38);
			acc = over(acc, mix(top, bottom, fuv.y), fill_color.a);
		}
		float top_right = mix(f0.x, f1.x, fill);
		float span = max(0.0, top_right - f0.x);
		for (int i = 0; i < DOTS; i++) {
			float x = f0.x + span * (float(i) + 1.0) / 8.0;
			if (x >= top_right - 3.0) break;
			float y = 5.0 + float((i * 7) % max(2, int(h) - 10));
			bool big = i % 3 == 0;
			float d = length(p - vec2(x, y));
			acc = over(acc, vec3(1.0, 1.0, 0.9), (big ? 0.24 : 0.15) * dot_cover(d, big ? 1.1 : 0.65));
		}
	}

	vec2 g0 = vec2(SKEW + 1.0, 2.0);
	vec2 g1 = vec2(w - 2.0, 2.0);
	vec2 g2 = vec2(w - SKEW * 0.42, h * 0.43);
	vec2 g3 = vec2(SKEW * 0.58, h * 0.43);
	if (inside(inv_bilinear(p, g0, g1, g2, g3))) acc = over(acc, vec3(1.0), 0.09);

	float border = outline_distance(p, o0, o1, o2, o3);
	acc = over(acc, vec3(0.025, 0.027, 0.031), 0.98 * line_cover(border, 3.0));
	acc = over(acc, vec3(0.49, 0.41, 0.23), 0.90 * line_cover(border, 1.25));
	return acc;
}

void fragment() {
	vec2 p = local;
	vec4 acc = style == 1 ? ribbon(p) : skewed(p);
	if (acc.a <= 0.0) discard;
	COLOR = vec4(acc.rgb / acc.a, acc.a);
}
