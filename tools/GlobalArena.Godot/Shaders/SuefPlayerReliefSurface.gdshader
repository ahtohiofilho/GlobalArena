shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_schlick_ggx;

uniform sampler2D grain_atlas : repeat_enable, filter_linear_mipmap;
varying vec3 terrain_pos;
varying vec4 terrain_tint;
varying float open_water;

void vertex() {
    terrain_pos = vec3(UV.y, UV2.x, UV2.y);
    terrain_tint = COLOR;
    open_water = UV.x;
}
void fragment() {
    // Blend the three globe-fixed projections smoothly, including at
    // the poles. Repeat sampling uses the periodic baked noise atlas.
    vec3 p = terrain_pos * 0.5;
    vec3 w = abs(normalize(terrain_pos));
    w *= w;
    w *= w;
    w /= max(dot(w, vec3(1.0)), 0.0001);
    float grain = texture(grain_atlas, p.yz).r * w.x
                + texture(grain_atlas, p.xz).r * w.y
                + texture(grain_atlas, p.xy).r * w.z;
    ALBEDO = terrain_tint.rgb * (0.88 + 0.20 * grain);
    ROUGHNESS = 0.94;
    SPECULAR = 0.12;
    if (open_water > 0.5) {
        float ripple = sin(dot(terrain_pos, vec3(19.0,7.0,11.0)) + TIME * 1.1 + grain * 2.0);
        float cross_wave = sin(dot(terrain_pos, vec3(-5.0,17.0,9.0)) - TIME * 0.7);
        ALBEDO = terrain_tint.rgb * (0.91 + 0.13 * grain + 0.026 * ripple + 0.018 * cross_wave);
        ROUGHNESS = 0.72;
        SPECULAR = 0.18;
    }
}
