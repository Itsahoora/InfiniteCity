shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Vehicles. Mesh UV2 codes: 0 = paint, 1 = headlight lens, 2 = taillight lens.
// Instance COLOR.rgb = paint tint, INSTANCE_CUSTOM.x = 1 when lights are on.
// Mesh vertex colors carry the fixed dark trim (glass, wheels, bumpers).
global uniform float night_factor;

varying float v_code;
varying vec4 v_color;
varying float v_lights;

void vertex()
{
    v_code = UV2.x;
    v_color = COLOR;
    v_lights = INSTANCE_CUSTOM.x;
}

void fragment()
{
    vec3 trim = vec3(0.05, 0.05, 0.06);
    vec3 paint = v_color.rgb;

    // clear-coat paint
    ALBEDO = paint;
    ROUGHNESS = 0.22;
    METALLIC = 0.55;
    SPECULAR = 0.7;

    vec3 emis = vec3(0.0);
    if (v_code > 1.5)
    {
        // taillights: red, on with lights flag, brighter when wet/night
        emis = vec3(1.6, 0.06, 0.04) * max(v_lights * night_factor, v_lights * 0.25);
        ALBEDO = vec3(0.2, 0.01, 0.01);
        ROUGHNESS = 0.15;
    }
    else if (v_code > 0.5)
    {
        // headlights: warm white
        emis = vec3(1.9, 1.75, 1.5) * max(v_lights * night_factor, v_lights * 0.2);
        ALBEDO = vec3(0.35, 0.33, 0.28);
        ROUGHNESS = 0.1;
    }
    EMISSION = emis;
}
