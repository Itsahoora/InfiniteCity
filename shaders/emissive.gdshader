shader_type spatial;
render_mode cull_back;

// Always-on emissive markers. Emission color comes from per-instance data:
// INSTANCE_CUSTOM.rgb (aviation beacons) or COLOR.rgb (traffic-light state dots).
varying vec4 v_custom;
varying vec4 v_color;

void vertex()
{
    v_custom = INSTANCE_CUSTOM;
    v_color = COLOR;
}

void fragment()
{
    ALBEDO = vec3(0.02, 0.02, 0.02);
    vec3 e = max(v_custom.rgb, v_color.rgb * 2.4);
    EMISSION = e;
    ROUGHNESS = 1.0;
    METALLIC = 0.0;
}
