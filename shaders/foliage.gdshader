shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Procedural trees. Mesh UV2.x = 0 for trunk, 1 for foliage (sway + leaf tint).
// Instance COLOR.rgb = per-tree foliage tint, INSTANCE_CUSTOM.x = sway phase.
global uniform float rain_intensity;

varying float v_leaf;
varying vec4 v_tint;

void vertex()
{
    v_leaf = UV2.x;
    v_tint = COLOR;
    float phase = INSTANCE_CUSTOM.x * 6.2831;
    vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float wind = 0.5 + rain_intensity * 2.2;
    float sway = sin(TIME * 1.25 + phase + wpos.x * 0.15 + wpos.z * 0.21) * v_leaf * 0.11 * wind;
    float sway2 = cos(TIME * 0.9 + phase * 1.7 + wpos.z * 0.13) * v_leaf * 0.07 * wind;
    VERTEX.x += sway;
    VERTEX.z += sway2;
}

void fragment()
{
    vec3 trunk = vec3(0.16, 0.11, 0.07);
    ALBEDO = mix(trunk, v_tint.rgb, v_leaf);
    ROUGHNESS = mix(0.9, 0.82, v_leaf);
    METALLIC = 0.0;
    EMISSION = vec3(0.0);
}
