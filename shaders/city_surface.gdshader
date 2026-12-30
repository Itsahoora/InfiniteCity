shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Vertex-colored city surfaces: ground, roads, sidewalks, bridges, props.
// Rain wetness darkens albedo and adds reflective puddle patches.
global uniform float night_factor;
global uniform float wetness;

varying vec3 v_world_pos;
varying vec3 v_world_normal;

float hash12(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

void vertex()
{
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment()
{
    vec3 base = COLOR.rgb;

    // Only horizontal surfaces gather water.
    float flat_ = step(0.75, abs(v_world_normal.y));

    vec2 pc = v_world_pos.xz * 0.085;
    vec2 cell = floor(pc);
    float ph = hash12(cell);
    float puddle = flat_ * step(0.66, ph) * wetness;

    ALBEDO = base * mix(1.0, 0.58, wetness * flat_);
    ROUGHNESS = mix(mix(0.93, 0.30, wetness * flat_ * 0.7), 0.07, puddle);
    SPECULAR = mix(0.4, 0.95, max(puddle, wetness * flat_ * 0.5));
    METALLIC = 0.0;
    EMISSION = vec3(0.0);
}
