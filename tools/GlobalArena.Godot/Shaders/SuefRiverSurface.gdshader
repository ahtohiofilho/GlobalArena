shader_type spatial;
render_mode unshaded, cull_disabled;

// A cartographic stroke on the actual clipped terrain path. Ordinary
// depth testing hides the stroke behind opaque water, ice and relief.
// Tiny clip-depth bias resolves coplanar rasterization only (reverse Z).
uniform vec4 river_color : source_color = vec4(0.32549, 0.77255, 0.93725, 1.0);

void vertex() {
    POSITION = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
    POSITION.z += 0.000001 * POSITION.w;
}

void fragment() {
    ALBEDO = river_color.rgb;
}
