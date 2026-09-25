global uniform float fx_time;
global uniform float fx_coverage_cap;
uniform float start_time;
uniform float life;
uniform float fade_in;
uniform float fade_out;
uniform float hide_time;
uniform float show_time;
uniform float add_boost = 1.0;
uniform bool fade_rgb;
uniform vec2 atlas_grid = vec2(1.0);
uniform float atlas_frames = 1.0;
uniform bool animate_atlas;
uniform float frame_count = 1.0;
uniform float texture_fps;
uniform bool frame_wrap;

float fx_srgb_to_linear(float c) {
	return c < 0.04045 ? c * (1.0 / 12.92) : pow((c + 0.055) * (1.0 / 1.055), 2.4);
}

float part_total() {
	return life > 0.001 ? fade_in + life + fade_out : 0.0;
}

bool part_blinked(float t) {
	return hide_time > 0.001 && show_time > 0.001 && mod(t, show_time + hide_time) >= show_time;
}

bool part_shown(float t) {
	float total = part_total();
	if (t < 0.0 || (total > 0.001 && t >= total)) return false;
	return !part_blinked(t);
}

float part_alpha(float t) {
	float total = part_total();
	if (total > 0.001) {
		if (fade_in > 0.001 && t < fade_in) return clamp(t / fade_in, 0.0, 1.0);
		if (fade_out > 0.001 && t > fade_in + life) return clamp((total - t) / fade_out, 0.0, 1.0);
		return 1.0;
	}
	return fade_in > 0.001 ? clamp(t / fade_in, 0.0, 1.0) : 1.0;
}

float part_frame(float t) {
	return max(0.0, floor(texture_fps * t));
}

vec2 part_uv(vec2 uv, float t) {
	float cell = 0.0;
	if (animate_atlas) {
		float frame = part_frame(t);
		cell = frame_wrap ? mod(frame, atlas_frames) : min(frame, atlas_frames - 1.0);
	}
	return (uv + vec2(mod(cell, atlas_grid.x), floor(cell / atlas_grid.x))) / atlas_grid;
}

vec4 part_tint(float t) {
	float a = part_alpha(t);
	float rgb = fx_srgb_to_linear(fade_rgb ? add_boost * a : add_boost);
	return vec4(rgb, rgb, rgb, a);
}

float part_layer(float t) {
	if (texture_fps <= 0.0) return 0.0;
	float frame = part_frame(t);
	return frame_wrap ? mod(frame, frame_count) : min(frame, frame_count - 1.0);
}

float fx_coverage_fade(vec3 centre, float radius, vec3 eye) {
	float cover = radius / max(distance(centre, eye), 0.001);
	return cover > fx_coverage_cap ? fx_coverage_cap / cover : 1.0;
}

vec3 fx_hidden_vertex() {
	return vec3(0.0, 0.0, 1.0);
}
