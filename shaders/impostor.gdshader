shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Far-chunk merged geometry. Vertex color alpha carries the night-time
// window-glow ratio, so the distant skyline still lights up at night.
global uniform float night_factor;

varying vec3 v_world_normal;

void vertex()
{
    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment()
{
    ALBEDO = COLOR.rgb;
    ROUGHNESS = 0.92;
    METALLIC = 0.0;
    float lit = COLOR.a;
    EMISSION = COLOR.rgb * lit * night_factor * 2.6;
}
