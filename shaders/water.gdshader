shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx, blend_mix;

// Procedural water: two-gerstner-ish wave bands, fresnel transparency,
// sky reflection via environment radiance, sun/moon glint.
global uniform float night_factor;
global uniform float rain_intensity;

varying vec3 v_world_pos;
varying vec3 v_world_normal;

void vertex()
{
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment()
{
    vec3 wpos = v_world_pos;
    float t = TIME;

    // Animated normal perturbation from crossing wave bands
    float w1 = sin(wpos.x * 0.9 + t * 1.4) * 0.5 + sin(wpos.z * 1.3 - t * 1.1) * 0.5;
    float w2 = sin((wpos.x + wpos.z) * 2.1 + t * 2.6) * 0.35;
    float w3 = sin(wpos.x * 5.3 - t * 3.4) * 0.12 + sin(wpos.z * 6.1 + t * 2.9) * 0.12;
    float ripple = w1 * 0.5 + w2 * 0.3 + w3 * (0.6 + rain_intensity * 1.6);

    vec3 world_n = normalize(vec3(ripple * 0.28, 1.0, (w1 - w2) * 0.22));
    NORMAL = (VIEW_MATRIX * vec4(world_n, 0.0)).xyz;

    vec3 cam_pos = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    vec3 view_dir = normalize(cam_pos - wpos);
    float fresnel = pow(1.0 - clamp(dot(world_n, view_dir), 0.0, 1.0), 5.0);
    fresnel = 0.06 + 0.94 * fresnel;

    vec3 deep = mix(vec3(0.015, 0.045, 0.06), vec3(0.004, 0.010, 0.025), night_factor);
    vec3 shallow = mix(vec3(0.05, 0.14, 0.15), vec3(0.01, 0.03, 0.05), night_factor);

    ALBEDO = mix(shallow, deep, 0.65);
    METALLIC = 0.0;
    SPECULAR = 1.0;
    ROUGHNESS = 0.045 + rain_intensity * 0.12;
    EMISSION = vec3(0.0);
    ALPHA = clamp(mix(0.62, 0.97, fresnel), 0.0, 1.0);
}
