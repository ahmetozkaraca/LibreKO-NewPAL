shader_type sky;

uniform vec3 zenith : source_color = vec3(0.2, 0.4, 0.75);
uniform vec3 horizon : source_color = vec3(0.7, 0.8, 0.9);
uniform vec3 ground : source_color = vec3(0.3, 0.3, 0.3);
uniform vec3 glow_color : source_color = vec3(1.0, 0.8, 0.5);
uniform float glow_strength = 0.6;
uniform float disc_strength = 8.0;
uniform float disc_size = 0.9996;
uniform float clouds = 0.4;
uniform vec3 cloud_lit : source_color = vec3(1.0, 0.95, 0.9);
uniform vec3 cloud_shade : source_color = vec3(0.5, 0.55, 0.65);
uniform float stars = 0.0;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), u.x), u.y);
}

float fbm(vec2 p) {
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 6; i++) {
        v += a * noise(p);
        p = p * 2.03 + vec2(1.7, 9.2);
        a *= 0.5;
    }
    return v;
}

void sky() {
    vec3 d = EYEDIR;
    float h = d.y;
    vec3 col = mix(horizon, zenith, pow(clamp(h, 0.0, 1.0), 0.45));
    vec3 sun = LIGHT0_DIRECTION;
    float s = max(dot(d, sun), 0.0);
    col += glow_color * glow_strength * (pow(s, 6.0) * 0.6 + pow(s, 48.0) * 0.8) * (1.0 - clamp(h, 0.0, 1.0) * 0.5);
    if (stars > 0.0 && h > 0.0) {
        vec2 sp = d.xz / (h + 0.3) * 260.0;
        float st = step(0.9965, hash(floor(sp))) * hash(floor(sp) + 3.1);
        col += vec3(st) * stars * smoothstep(0.0, 0.3, h);
    }
    if (h > 0.0 && clouds > 0.0) {
        vec2 cp = d.xz / (h + 0.12) * 1.6;
        float c = fbm(cp + vec2(3.0, 1.0));
        float cov = smoothstep(1.0 - clouds, 1.25 - clouds * 0.6, c);
        float lit = clamp(0.4 + 0.8 * pow(s, 3.0) + (c - fbm(cp + sun.xz * 0.08)) * 3.0, 0.0, 1.0);
        vec3 cc = mix(cloud_shade, cloud_lit, lit);
        col = mix(col, cc, cov * smoothstep(0.0, 0.18, h) * 0.92);
    }
    col += glow_color * disc_strength * smoothstep(disc_size, disc_size + 0.00015, s);
    if (h < 0.0) {
        col = mix(horizon, ground, clamp(-h * 3.0, 0.0, 1.0));
    }
    COLOR = col;
}
