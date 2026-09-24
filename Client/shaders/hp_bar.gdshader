shader_type spatial;
render_mode unshaded, depth_test_disabled;

uniform vec4 back_color : source_color;
uniform vec4 fill_color : source_color;
instance uniform float fill = 1.0;

void vertex() {
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
}

void fragment() {
    vec4 colour = UV.x < fill ? fill_color : back_color;
    ALBEDO = colour.rgb;
    ALPHA = colour.a;
}
