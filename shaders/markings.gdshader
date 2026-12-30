shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Lane paint and crosswalks. Slightly self-lit at night to fake street-lamp spill.
global uniform float night_factor;
global uniform float wetness;

void fragment()
{
    vec3 base = COLOR.rgb;
    ALBEDO = base * mix(1.0, 0.6, wetness);
    ROUGHNESS = mix(0.88, 0.35, wetness);
    METALLIC = 0.0;
    EMISSION = base * night_factor * 0.10;
}
