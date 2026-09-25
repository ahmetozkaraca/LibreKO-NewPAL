global uniform sampler2D fx_ground : filter_nearest, repeat_enable;
global uniform vec4 fx_ground_window;

bool fx_ground_cell(ivec2 cell, out float height) {
	int span = int(fx_ground_window.w);
	height = texelFetch(fx_ground, ivec2((cell.x % span + span) % span, (cell.y % span + span) % span), 0).r;
	return height > -1.0e8;
}

bool fx_ground_height(vec2 world_xz, out float height) {
	height = 0.0;
	if (fx_ground_window.w < 1.0) return false;
	vec2 cell = world_xz / fx_ground_window.z;
	vec2 base = floor(cell);
	vec2 origin = fx_ground_window.xy;
	if (base.x < origin.x || base.y < origin.y || base.x + 1.0 >= origin.x + fx_ground_window.w
		|| base.y + 1.0 >= origin.y + fx_ground_window.w) return false;
	ivec2 b = ivec2(base);
	float h00, h10, h01, h11;
	if (!fx_ground_cell(b, h00) || !fx_ground_cell(b + ivec2(1, 0), h10)
		|| !fx_ground_cell(b + ivec2(0, 1), h01) || !fx_ground_cell(b + ivec2(1, 1), h11)) return false;
	vec2 f = cell - base;
	height = mix(mix(h00, h10, f.x), mix(h01, h11, f.x), f.y);
	return true;
}
