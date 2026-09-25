shader_type canvas_item;

uniform float remain = 0.0;
uniform vec2 rect_size = vec2(1.0);
uniform vec4 shade = vec4(0.02, 0.02, 0.03, 0.62);

void fragment() {
	vec2 d = (UV - vec2(0.5)) * rect_size;
	if (remain <= 0.0 || length(d) > min(rect_size.x, rect_size.y) * 0.5) discard;
	if (fract(atan(d.x, -d.y) / TAU + 1.0) > remain) discard;
	COLOR = shade;
}
