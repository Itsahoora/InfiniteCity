shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// Deterministic shader-driven facades: window grids, storefronts, roofs.
// Per-instance data: COLOR.rgb = facade tint, COLOR.a = seed high byte,
// INSTANCE_CUSTOM = (window density, storefront flag, facade type, seed low byte).
// Windows are computed in LOCAL box space so they are never clipped by box edges,
// and lighting is stable across distance/LOD.
global uniform float night_factor;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec4 v_custom;
varying vec4 v_color;
varying vec3 v_local;
varying float v_box_h;
varying float v_box_w;

float hash12(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float hash13(vec3 p3)
{
    p3 = fract(p3 * 0.1031);
    p3 += dot(p3, p3.zyx + 31.32);
    return fract((p3.x + p3.y) * p3.z);
}

void vertex()
{
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    v_custom = INSTANCE_CUSTOM;
    v_color = COLOR;
    v_local = VERTEX; // unit box: -0.5..0.5
    v_box_h = length(MODEL_MATRIX[1].xyz);
    v_box_w = max(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
}

void fragment()
{
    vec3 n = normalize(v_world_normal);
    vec3 tint = v_color.rgb;
    float seed = (v_color.a * 255.0 + floor(v_custom.w * 255.0 + 0.5)) / 65535.0 * 65531.0;
    float density = v_custom.x;
    float storefront = v_custom.y;
    float ftype = floor(v_custom.z * 255.0 + 0.5);

    float dist = length(VERTEX); // view-space distance
    float detail = 1.0 - smoothstep(240.0, 520.0, dist); // window detail fade

    // ---------------- roofs & undersides ----------------
    if (n.y > 0.5)
    {
        float grain = hash12(floor(v_world_pos.xz * 1.5));
        ALBEDO = tint * 0.42 * (0.85 + 0.3 * grain);
        ROUGHNESS = 0.96;
        METALLIC = 0.0;
        // parapet highlight near box edge
        float edge = max(abs(v_local.x), abs(v_local.z)) * 2.0;
        ALBEDO = mix(ALBEDO, tint * 0.55, smoothstep(0.93, 0.99, edge));
        EMISSION = vec3(0.0);
    }
    else if (n.y < -0.5)
    {
        ALBEDO = tint * 0.12;
        ROUGHNESS = 1.0;
    }
    // ---------------- facades ----------------
    else
    {
        // Wall-space coordinates (local, in meters)
        float alongWidth, widthM;
        if (abs(n.x) > 0.5)
        {
            widthM = length(MODEL_MATRIX[2].xyz);
            alongWidth = (v_local.z + 0.5) * widthM;
        }
        else
        {
            widthM = length(MODEL_MATRIX[0].xyz);
            alongWidth = (v_local.x + 0.5) * widthM;
        }
        float heightM = (v_local.y + 0.5) * v_box_h;

        float floorH = mix(3.35, 3.0, step(1.5, ftype));
        float periodW = mix(4.0, 2.6, step(1.5, ftype) * (1.0 - step(2.5, ftype)));

        int cols_i = max(1, int(floor(widthM / periodW)));
        float cols = float(cols_i);
        float u = clamp(alongWidth / widthM, 0.0, 1.0);
        float cx = floor(u * cols);
        float c = fract(u * cols);
        float groundH = 4.6;
        float vy = max(0.0, heightM - groundH);
        float ry = floor(vy / floorH);
        float r = fract(vy / floorH);
        float rows = max(1.0, floor((v_box_h - groundH - 0.9) / floorH));

        // Window mask per facade type
        float win = 0.0;
        bool isStore = storefront > 0.5 && heightM < groundH;
        if (isStore)
        {
            win = step(0.07, c) * step(c, 0.93) * step(0.10, r) * step(r, 0.86);
        }
        else if (heightM < v_box_h - 1.0)
        {
            float in_c = smoothstep(0.16, 0.2, c) * smoothstep(0.84, 0.8, c);
            float in_r = smoothstep(0.16, 0.22, r) * smoothstep(0.78, 0.72, r);
            if (ftype < 0.5)          // concrete panels
                win = in_c * in_r;
            else if (ftype < 1.5)      // glass curtain wall
                win = smoothstep(0.04, 0.08, c) * smoothstep(0.96, 0.92, c)
                    * smoothstep(0.06, 0.10, r) * smoothstep(0.94, 0.90, r);
            else if (ftype < 2.5)      // punched windows (residential)
                win = in_c * in_r * step(0.5, hash12(vec2(cx, ry) + seed));
            else                       // industrial: sparse
                win = in_c * in_r * step(0.66, hash12(vec2(cx, ry) + seed));
        }

        // Facade base albedo with subtle per-panel variation + soot toward the ground
        float panel = 0.9 + 0.2 * hash12(vec2(floor(u * cols * 2.0), ry) + seed * 13.7);
        float soot = clamp(1.0 - (heightM - 1.0) * 0.012, 0.86, 1.0);
        vec3 facade = tint * panel * soot;
        if (ftype > 2.5)
        {
            float rib = 0.94 + 0.06 * sin(alongWidth * 18.0); // corrugation
            facade *= rib;
        }
        if (ftype > 1.5 && ftype < 2.5)
        {
            // Balcony bands (residential): darker floor band + thin rail line
            float band = smoothstep(0.02, 0.06, r) * smoothstep(0.16, 0.12, r);
            float rail = smoothstep(0.10, 0.12, r) * smoothstep(0.16, 0.14, r);
            facade *= 1.0 - band * 0.28;
            facade += vec3(0.1) * rail * win;
        }

        // Glass
        vec3 glassDay = mix(vec3(0.07, 0.09, 0.12), vec3(0.16, 0.20, 0.24), hash12(vec2(cx, ry) + seed * 3.1));
        vec3 albedo = mix(facade, glassDay, win);
        float roughness = mix(mix(0.78, 0.66, ftype * 0.2), 0.07, win);
        float metallic = win * 0.22;

        // Deterministic interior lighting
        float litProb = density * smoothstep(0.10, 0.65, night_factor);
        litProb = max(litProb, 0.012); // a few lights during the day
        float wh = hash13(vec3(cx, ry, seed * 911.0));
        vec3 emis = vec3(0.0);
        if (win > 0.5)
        {
            if (wh < litProb)
            {
                float warm = hash13(vec3(cx + 17.0, ry, seed * 5.0));
                vec3 warmCol = vec3(1.0, 0.72, 0.42);
                vec3 coolCol = vec3(0.62, 0.78, 1.0);
                vec3 interior = mix(coolCol, warmCol, smoothstep(0.2, 0.8, warm));
                float bright = 0.7 + 2.6 * hash13(vec3(cx, ry + 31.0, seed * 7.0));
                float flick = 0.9 + 0.1 * sin(night_factor * 7.0 + wh * 40.0);
                emis = interior * bright * flick * density;
                if (isStore)
                    emis *= 1.8; // storefronts glow harder
            }
        }

        // Distance fade: replace window detail with a stable average so the night
        // skyline keeps its glow without per-window shimmer.
        float areaRatio = clamp(density * 0.5, 0.0, 0.5);
        vec3 avgEmis = density * mix(vec3(0.62, 0.78, 1.0), vec3(1.0, 0.76, 0.5), 0.5) * 1.15 * smoothstep(0.10, 0.65, night_factor);
        ALBEDO = mix(mix(facade, mix(facade, glassDay, areaRatio), 0.5), albedo, detail);
        ROUGHNESS = mix(0.75, roughness, detail);
        METALLIC = mix(metallic * areaRatio, metallic, detail);
        EMISSION = mix(avgEmis * density, emis, detail);
        if (isStore) EMISSION = mix(vec3(1.0, 0.75, 0.5) * 0.9 * density, EMISSION, detail);
    }
}
