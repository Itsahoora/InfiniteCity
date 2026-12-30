shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Instance-tinted plain lambertian surface (roof-top mechanicals, tanks, silos).
void fragment()
{
    ALBEDO = COLOR.rgb;
    ROUGHNESS = 0.85;
    METALLIC = 0.0;
    EMISSION = vec3(0.0);
}
