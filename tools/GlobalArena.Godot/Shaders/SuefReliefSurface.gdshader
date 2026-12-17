shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_schlick_ggx;

varying vec3 terrain_pos;
varying vec4 terrain_tint;
varying float open_water;

float grain_hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}
float grain(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f*f*(3.0-2.0*f);
    return mix(mix(grain_hash(i), grain_hash(i+vec2(1.0,0.0)), u.x),
               mix(grain_hash(i+vec2(0.0,1.0)), grain_hash(i+vec2(1.0,1.0)), u.x),u.y);
}
void vertex() {
    terrain_pos = VERTEX;
    terrain_tint = COLOR;
    open_water = UV.x;
}
void fragment() {
    vec2 p = terrain_pos.xz;
    float broad = grain(p * 3.1);
    float fine = grain(p * 21.0);
    float variation = 0.84 + 0.24 * broad + 0.12 * fine;
    ALBEDO = terrain_tint.rgb * variation;
    ROUGHNESS = 0.94;
    SPECULAR = 0.12;
    if (open_water > 0.5) {
        // Animated surface color only; no displacement or expensive refraction.
        float ripple = sin(p.x * 19.0 + p.y * 7.0 + TIME * 1.1 + broad * 2.0);
        float cross_wave = sin(p.y * 17.0 - p.x * 5.0 - TIME * 0.7);
        ALBEDO = terrain_tint.rgb * (0.91 + 0.13 * broad + 0.026 * ripple + 0.018 * cross_wave);
        ROUGHNESS = 0.72;
        SPECULAR = 0.18;
    }
}
