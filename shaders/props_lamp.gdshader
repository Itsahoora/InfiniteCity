shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Street lamps. Mesh UV2.x = 1 marks the emissive lens (warm sodium/LED glow at night).
// Instance COLOR carries per-lamp hue variation (dark pole = vertex colors).
global uniform float night_factor;

varying float v_lens;
varying vec4 v_color;

void vertex()
{
    v_lens = UV2.x;
    v_color = COLOR;
}

void fragment()
{
    ALBEDO = v_color.rgb;
    ROUGHNESS = 0.7;
    METALLIC = 0.1;
    float warm = 0.6 + 0.4 * v_color.r;
    vec3 lampCol = vec3(1.0, 0.78 + 0.1 * warm, 0.52 + 0.24 * warm);
    EMISSION = lampCol * v_lens * night_factor * 7.0;
}
