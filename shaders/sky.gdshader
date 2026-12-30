shader_type sky;

// Procedural sky: day/night gradient, sun disc + glow, moon, stars,
// scrolling cloud layer with weather cover. All uniforms are driven per frame
// from C# (DayNightCycle / WeatherSystem).
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform float night_factor = 0.0;
uniform float dusk_factor = 0.0;
uniform float cloud_cover = 0.3;
uniform float rain_intensity = 0.0;
uniform float u_time = 0.0;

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
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p)
{
    float v = 0.0;
    float amp = 0.5;
    for (int i = 0; i < 5; i++)
    {
        v += amp * vnoise(p);
        p = p * 2.13 + vec2(11.7, 9.2);
        amp *= 0.5;
    }
    return v;
}

void sky()
{
    vec3 dir = normalize(EYEDIR);
    float h = clamp(dir.y, -1.0, 1.0);

    // ---- gradient ----
    vec3 dayZen = vec3(0.13, 0.27, 0.58);
    vec3 dayHor = vec3(0.62, 0.73, 0.86);
    vec3 nightZen = vec3(0.008, 0.013, 0.036);
    vec3 nightHor = vec3(0.035, 0.05, 0.10);
    vec3 duskZen = vec3(0.22, 0.16, 0.32);
    vec3 duskHor = vec3(1.05, 0.45, 0.16);

    vec3 zen = mix(dayZen, nightZen, night_factor);
    vec3 hor = mix(dayHor, nightHor, night_factor);
    zen = mix(zen, duskZen, dusk_factor * 0.55);
    hor = mix(hor, duskHor, dusk_factor);

    float t = pow(clamp(h, 0.0, 1.0), 0.48);
    vec3 col = mix(hor, zen, t);

    // ---- sun ----
    vec3 sd = normalize(sun_dir);
    float sdot = clamp(dot(dir, sd), 0.0, 1.0);
    float sunUp = clamp(sd.y * 3.0, 0.0, 1.0);
    col += vec3(1.0, 0.72, 0.42) * pow(sdot, 18.0) * 0.38 * sunUp * (1.0 - night_factor);
    float disc = smoothstep(0.99955, 0.99985, sdot);
    vec3 sunCol = mix(vec3(1.6, 0.75, 0.35), vec3(1.45, 1.30, 1.05), sunUp);
    col = mix(col, sunCol * 2.4, disc * sunUp);

    // ---- moon ----
    vec3 md = normalize(vec3(-sd.x, max(0.24, -sd.y), -sd.z));
    float mdot = clamp(dot(dir, md), 0.0, 1.0);
    float mdisc = smoothstep(0.99978, 0.99993, mdot);
    float mglow = pow(mdot, 400.0);
    col += vec3(0.85, 0.92, 1.10) * (mdisc * 1.5 + mglow * 0.3) * night_factor;

    // ---- stars ----
    float starAmount = night_factor * smoothstep(0.0, 0.25, h);
    if (starAmount > 0.003)
    {
        vec2 sp = dir.xz / (abs(dir.y) + 0.35);
        vec2 grid = sp * 130.0;
        vec2 cell = floor(grid);
        float star = hash21(cell);
        if (star > 0.9935)
        {
            vec2 f = fract(grid) - 0.5;
            float s = smoothstep(0.42, 0.0, length(f)) * (star - 0.9935) * 153.0;
            float tw = 0.65 + 0.35 * sin(u_time * 2.2 + star * 900.0);
            col += vec3(0.75, 0.82, 1.0) * s * starAmount * tw;
        }
    }

    // ---- clouds ----
    float hf = smoothstep(0.015, 0.14, h);
    if (hf > 0.001)
    {
        vec2 cp = dir.xz / max(dir.y, 0.03);
        cp *= 0.42;
        cp += vec2(u_time * 0.007, u_time * 0.0035);
        float c = fbm(cp * 1.6);
        float cover = smoothstep(1.02 - cloud_cover * 1.25, 1.28 - cloud_cover * 0.75, c);
        cover *= hf;

        vec3 cloudBright = mix(vec3(1.02, 1.0, 0.98), vec3(1.0, 0.55, 0.28), dusk_factor * 0.75);
        vec3 cloudDark = mix(vec3(0.52, 0.56, 0.62), vec3(0.06, 0.07, 0.10), night_factor);
        cloudDark *= mix(1.0, 0.45, rain_intensity);
        float shade = smoothstep(0.2, 0.9, c);
        vec3 cloudCol = mix(cloudBright, cloudDark, shade);

        // silver lining near the sun
        cloudCol += vec3(1.0, 0.8, 0.55) * pow(sdot, 6.0) * 0.25 * sunUp * (1.0 - night_factor);

        col = mix(col, cloudCol, cover * 0.94);
    }

    COLOR = col;
}
