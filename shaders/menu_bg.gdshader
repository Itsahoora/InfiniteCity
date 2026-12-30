shader_type canvas_item;

// Animated main-menu background: dusk gradient, drifting clouds,
// and a hash-based procedural skyline silhouette.
uniform float u_time = 0.0;

float hash11(float p)
{
    p = fract(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return fract(p);
}

float hash21(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float vnoise(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1, 0)), u.x),
               mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), u.x), u.y);
}

void fragment()
{
    vec2 uv = UV;
    vec2 pos = uv * vec2(1.77, 1.0);

    // dusk sky
    vec3 top = vec3(0.05, 0.08, 0.16);
    vec3 mid = vec3(0.16, 0.12, 0.24);
    vec3 bottom = vec3(0.95, 0.42, 0.18);
    vec3 col = mix(mid, top, smoothstep(0.35, 1.0, uv.y));
    col = mix(bottom, col, smoothstep(0.0, 0.38, uv.y));

    // stars in the upper sky
    float star = hash21(floor(pos * 160.0));
    if (star > 0.994 && uv.y > 0.5)
        col += vec3(0.7, 0.75, 0.9) * (star - 0.994) * 140.0 * smoothstep(0.5, 0.9, uv.y);

    // drifting cloud band
    float cl = vnoise(pos * vec2(3.0, 6.0) + vec2(u_time * 0.012, 0.0));
    col = mix(col, vec3(0.30, 0.16, 0.14), smoothstep(0.55, 0.9, cl) * 0.5 * (1.0 - uv.y * 0.4));

    // skyline silhouette with a few lit windows
    float horizon = 0.24 + 0.05 * vnoise(vec2(pos.x * 6.0, 3.7));
    if (uv.y < horizon)
    {
        col = mix(col, vec3(0.02, 0.03, 0.05), 0.92);
        // lit windows
        vec2 cell = floor(pos * vec2(120.0, 90.0));
        float lit = hash21(cell);
        vec2 f = fract(pos * vec2(120.0, 90.0));
        if (lit > 0.82 && f.x > 0.25 && f.x < 0.75 && f.y > 0.3 && f.y < 0.8)
            col = mix(col, vec3(1.0, 0.72, 0.38) * (0.4 + 0.6 * hash11(lit * 97.0)), 0.85);
    }

    // vignette
    vec2 vc = uv - 0.5;
    col *= 1.0 - dot(vc, vc) * 0.55;

    COLOR = vec4(col, 1.0);
}
