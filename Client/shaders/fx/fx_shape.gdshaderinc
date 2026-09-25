const float FX_KEY_RATE = 30.0;
const int FX_POS_ROW = 0;
const int FX_ROT_ROW = 1;
const int FX_SCALE_ROW = 2;

vec4 fx_shape_key(sampler2D keys, int row, float count, float rate, float frame) {
	float kp = frame * rate / FX_KEY_RATE;
	int last = int(count) - 1;
	int i = clamp(int(kp), 0, last);
	int j = min(i + 1, last);
	vec4 a = texelFetch(keys, ivec2(i, row), 0);
	vec4 b = texelFetch(keys, ivec2(j, row), 0);
	float f = clamp(kp - float(i), 0.0, 1.0);
	if (row == FX_ROT_ROW) {
		if (dot(a, b) < 0.0) b = -b;
		return normalize(mix(a, b, f));
	}
	return mix(a, b, f);
}

mat3 fx_quat_basis(vec4 q) {
	float x2 = q.x + q.x, y2 = q.y + q.y, z2 = q.z + q.z;
	float xx = q.x * x2, xy = q.x * y2, xz = q.x * z2;
	float yy = q.y * y2, yz = q.y * z2, zz = q.z * z2;
	float wx = q.w * x2, wy = q.w * y2, wz = q.w * z2;
	return mat3(
		vec3(1.0 - (yy + zz), xy + wz, xz - wy),
		vec3(xy - wz, 1.0 - (xx + zz), yz + wx),
		vec3(xz + wy, yz - wx, 1.0 - (xx + yy)));
}
