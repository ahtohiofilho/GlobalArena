shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_schlick_ggx;

uniform sampler2D grain_atlas : repeat_enable, filter_linear_mipmap;
// Same water material for the bank overlay; bias only coplanar fragments.
uniform bool river_overlay = false;
// Canonical flat sectors share the existing material and UV anchors.
uniform bool canonical_sector = false;
uniform vec3 canonical_east = vec3(1.0, 0.0, 0.0);
uniform vec3 canonical_north = vec3(0.0, 0.0, 1.0);
uniform float canonical_factor = 1.0;
varying vec3 terrain_pos;
varying vec4 terrain_tint;
varying float open_water;

void vertex() {
    terrain_pos = vec3(UV.y, UV2.x, UV2.y);
    terrain_tint = COLOR;
    open_water = UV.x;
    if (canonical_sector) {
        VERTEX.x = dot(terrain_pos, canonical_east) * canonical_factor;
        VERTEX.z = -dot(terrain_pos, canonical_north) * canonical_factor;
        NORMAL = vec3(0.0, 1.0, 0.0);
    }
    if (river_overlay) {
        POSITION = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
        POSITION.z += 0.000001 * POSITION.w;
    } else {
        POSITION = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
    }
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
    // -1: aquatic bed slope blend; -2: structural fault scarp;
    // -3: terrestrial slope blend over the existing biome material.
    // Alpha is a coverage weight, never transparency.
    if (open_water < -0.5) {
        float cover = open_water < -1.5 && open_water > -2.5 ? 1.0 : clamp(terrain_tint.a, 0.0, 1.0);
        vec3 q = terrain_pos * 5.0;
        float stone = texture(grain_atlas, q.yz).r * w.x
                    + texture(grain_atlas, q.xz).r * w.y
                    + texture(grain_atlas, q.xy).r * w.z;
        float seams = sin(dot(terrain_pos, vec3(9.0, 13.0, 11.0)) + 5.0 * grain);
        float strata = smoothstep(0.78, 0.98, seams);
        float blend = smoothstep(0.08, 0.92, clamp(cover + (grain - 0.5) * cover * (1.0 - cover), 0.0, 1.0));
        vec3 bedrock = vec3(0.43, 0.40, 0.36) * (0.75 + 0.55 * stone - 0.15 * strata);
        ALBEDO = mix(ALBEDO, bedrock, blend);
        ROUGHNESS = mix(0.94, 0.98, blend);
    }
    if (open_water > 0.5) {
        float ripple = sin(dot(terrain_pos, vec3(19.0,7.0,11.0)) + TIME * 1.1 + grain * 2.0);
        float cross_wave = sin(dot(terrain_pos, vec3(-5.0,17.0,9.0)) - TIME * 0.7);
        ALBEDO = terrain_tint.rgb * (0.91 + 0.13 * grain + 0.026 * ripple + 0.018 * cross_wave);
        ROUGHNESS = 0.72;
        SPECULAR = 0.18;
    }
}
