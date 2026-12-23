shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never;

// 0 = Estúdio Claro
// 1 = Estúdio Escuro
// 2 = Etéreo (Criador FFXIV)
// 3 = Pôr do Sol (Costa del Sol)
// 4 = Luar (Ishgard)
// 5 = Elpis (Pastel)
// 6 = Preto Infinito (Spotlight)
// 7 = Estúdio Quente (Creme)
// 8 = Chroma Key (Verde)
// 9 = Chroma Key (Branco Puro)
uniform int sky_mode = 0;
uniform bool show_grid = true;

varying vec3 v_dir;

void vertex() {
    v_dir = normalize(VERTEX);
}

// Hash used ONLY for point-like procedural stars (strictly inside each cell radius)
float hash31(vec3 p) {
    vec3 q = fract(p * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

// Infinitely smooth (C-infinity) 3D Gyroid fBM:
// Uses ZERO floor()/fract() lattice cells — seams or square blocks are mathematically impossible!
float gyroid(vec3 p) {
    return dot(sin(p), cos(p.yzx));
}

float smooth_fbm(vec3 p) {
    float v = 0.0;
    float amp = 0.50;
    vec3 q = p;
    for (int i = 0; i < 5; i++) {
        float g = gyroid(q);
        v += amp * (g / 3.0 + 0.5);
        // Smooth 3D rotation + frequency scaling + gentle domain warp for organic nebula/cloud swirls
        q = vec3(
            0.80 * q.x - 0.60 * q.z,
            0.80 * q.y + 0.60 * q.x,
            0.80 * q.z + 0.60 * q.y
        ) * 1.92 + vec3(1.37, 2.81, 0.93) + g * 0.38;
        amp *= 0.50;
    }
    return clamp(v / 0.96875, 0.0, 1.0);
}

float star_layer(vec3 dir, float scale, float threshold) {
    vec3 p = dir * scale;
    vec3 cell = floor(p);
    vec3 local = fract(p) - 0.5;
    float rnd = hash31(cell);
    if (rnd < threshold) {
        return 0.0;
    }
    vec3 jitter = vec3(
        hash31(cell + 13.7) - 0.5,
        hash31(cell + 29.3) - 0.5,
        hash31(cell + 47.1) - 0.5
    ) * 0.44;
    float d = length(local - jitter);
    float twinkle = 0.74 + 0.26 * sin(TIME * (1.2 + rnd * 2.4) + rnd * 62.8);
    return smoothstep(0.14, 0.012, d) * ((rnd - threshold) / (1.0 - threshold)) * twinkle;
}

vec3 apply_studio_grid(vec3 col, vec3 dir, vec3 line_col, float strength) {
    float y = dir.y;
    float wall_mask = smoothstep(-0.02, 0.06, y) * (1.0 - smoothstep(0.68, 0.92, y));
    float az = atan(dir.x, -dir.z);
    vec2 grid_uv = vec2(az * 4.5, y * 5.5);

    float tilt = 0.10;
    vec2 tilted = vec2(
        grid_uv.x * cos(tilt) - grid_uv.y * sin(tilt),
        grid_uv.x * sin(tilt) + grid_uv.y * cos(tilt)
    );

    vec2 cell = abs(fract(tilted - 0.5) - 0.5) / max(fwidth(tilted), vec2(0.0005));
    float major_line = 1.0 - clamp(min(cell.x, cell.y), 0.0, 1.0);

    vec2 sub_uv = tilted * 4.0;
    vec2 sub_cell = abs(fract(sub_uv - 0.5) - 0.5) / max(fwidth(sub_uv), vec2(0.0005));
    float minor_line = 1.0 - clamp(min(sub_cell.x, sub_cell.y), 0.0, 1.0);

    float line_alpha = (major_line * 0.18 + minor_line * 0.055) * wall_mask * strength;
    return mix(col, line_col, line_alpha);
}

void fragment() {
    vec3 dir = normalize(v_dir);
    float y = dir.y;
    vec3 col = vec3(0.5);

    if (sky_mode == 0) {
        // 0. Estúdio Claro (Neutral Cool Grey)
        vec3 top_c = vec3(0.68, 0.71, 0.75);
        vec3 hor_c = vec3(0.53, 0.56, 0.60);
        vec3 gnd_c = vec3(0.11, 0.13, 0.15);
        col = mix(hor_c, top_c, smoothstep(-0.02, 0.55, y));
        col = mix(gnd_c, col, smoothstep(-0.18, 0.02, y));
        if (show_grid) {
            col = apply_studio_grid(col, dir, vec3(0.16, 0.18, 0.21), 0.85);
        }
    } else if (sky_mode == 1) {
        // 1. Estúdio Escuro (Charcoal)
        vec3 top_c = vec3(0.014, 0.018, 0.026);
        vec3 hor_c = vec3(0.026, 0.034, 0.048);
        vec3 gnd_c = vec3(0.008, 0.010, 0.014);
        col = mix(hor_c, top_c, smoothstep(-0.02, 0.55, y));
        col = mix(gnd_c, col, smoothstep(-0.18, 0.02, y));
        if (show_grid) {
            col = apply_studio_grid(col, dir, vec3(0.18, 0.22, 0.29), 0.90);
        }
    } else if (sky_mode == 2) {
        // 2. Etéreo / Criador de Personagem (FFXIV Cosmic Blue Nebula + Twinkling Stars)
        vec3 deep_space = vec3(0.005, 0.012, 0.036);
        vec3 mid_indigo = vec3(0.014, 0.038, 0.105);
        vec3 aether_cyan = vec3(0.05, 0.22, 0.52);
        vec3 aether_violet = vec3(0.16, 0.05, 0.24);

        col = mix(mid_indigo, deep_space, smoothstep(-0.08, 0.65, abs(y)));

        // Seamless C-infinity swirling cosmic nebula
        float n1 = smooth_fbm(dir * 2.6 + vec3(0.0, 0.0, TIME * 0.008));
        float n2 = smooth_fbm(dir * 4.4 + vec3(n1 * 1.6, -n1 * 1.1, 2.3));
        float band = exp(-pow((y + dir.x * 0.22) * 2.5, 2.0));

        col += aether_cyan * smoothstep(0.34, 0.80, n1 * 0.62 + n2 * 0.52) * (0.28 + band * 0.78);
        col += aether_violet * smoothstep(0.42, 0.84, n2) * (0.24 + band * 0.48);

        // Soft radiant aether glow behind the character (-Z)
        float back_glow = pow(max(dot(dir, normalize(vec3(-0.15, 0.06, -1.0))), 0.0), 4.0);
        col += vec3(0.08, 0.28, 0.65) * back_glow * 0.44;

        // Multi-scale crisp twinkling starfield
        float stars = star_layer(dir, 58.0, 0.968) * 1.15
                    + star_layer(dir, 118.0, 0.976) * 0.85
                    + star_layer(dir, 26.0, 0.985) * 1.55;
        vec3 star_tint = mix(vec3(0.72, 0.88, 1.0), vec3(1.0, 0.94, 0.82), hash31(floor(dir * 58.0)));
        col += star_tint * stars;
    } else if (sky_mode == 3) {
        // 3. Pôr do Sol / Golden Hour (Costa del Sol)
        vec3 zenith = vec3(0.04, 0.06, 0.19);
        vec3 mid_sky = vec3(0.28, 0.13, 0.26);
        vec3 horizon = vec3(0.88, 0.36, 0.12);
        vec3 below = vec3(0.07, 0.05, 0.07);

        col = mix(horizon, mid_sky, smoothstep(0.0, 0.24, y));
        col = mix(col, zenith, smoothstep(0.18, 0.68, y));
        col = mix(below, col, smoothstep(-0.14, 0.02, y));

        // Glowing low setting sun & warm atmospheric scatter
        vec3 sun_dir = normalize(vec3(0.42, 0.11, -0.90));
        float sun_dot = max(dot(dir, sun_dir), 0.0);
        float sun_halo = pow(sun_dot, 7.0) * 0.55 + pow(sun_dot, 42.0) * 0.75;
        float sun_disc = smoothstep(0.9975, 0.9992, sun_dot) * 2.2;
        col += vec3(1.0, 0.62, 0.22) * sun_halo + vec3(1.0, 0.92, 0.72) * sun_disc;

        // Seamless C-infinity golden-lit twilight clouds (horizontally layered on the sphere)
        vec3 cloud_p = vec3(dir.x * 2.4, dir.y * 6.5, dir.z * 2.4) + vec3(TIME * 0.010, 0.0, 0.0);
        float cl = smooth_fbm(cloud_p);
        float cloud_mask = smoothstep(0.46, 0.76, cl) * smoothstep(-0.02, 0.14, y) * (1.0 - smoothstep(0.55, 0.90, y));
        vec3 cloud_col = mix(vec3(0.24, 0.11, 0.20), vec3(1.0, 0.58, 0.26), clamp(sun_dot * 1.2 + 0.18, 0.0, 1.0));
        col = mix(col, cloud_col, cloud_mask * 0.58);
    } else if (sky_mode == 4) {
        // 4. Luar / Noite Fria (Ishgard Moonlight)
        vec3 zenith = vec3(0.008, 0.015, 0.036);
        vec3 horizon = vec3(0.045, 0.085, 0.145);
        vec3 below = vec3(0.010, 0.015, 0.024);

        col = mix(horizon, zenith, smoothstep(0.0, 0.55, y));
        col = mix(below, col, smoothstep(-0.15, 0.02, y));

        // Silver-blue moon + icy atmospheric halo
        vec3 moon_dir = normalize(vec3(-0.34, 0.30, -0.89));
        float m_dot = max(dot(dir, moon_dir), 0.0);
        float moon_halo = pow(m_dot, 10.0) * 0.35 + pow(m_dot, 64.0) * 0.55;
        float moon_disc = smoothstep(0.9982, 0.9993, m_dot) * 1.8;
        col += vec3(0.45, 0.68, 0.96) * moon_halo + vec3(0.92, 0.96, 1.0) * moon_disc;

        // Seamless C-infinity cold winter mist wisps
        float mist = smooth_fbm(vec3(dir.x * 2.8, dir.y * 5.0, dir.z * 2.8) + vec3(0.0, TIME * 0.006, 1.7));
        float mist_band = smoothstep(0.44, 0.78, mist) * smoothstep(-0.02, 0.20, y) * (1.0 - smoothstep(0.35, 0.72, y));
        col += vec3(0.06, 0.13, 0.22) * mist_band * 0.55;

        float stars = (star_layer(dir, 66.0, 0.972) + star_layer(dir, 128.0, 0.980) * 0.7) * smoothstep(0.02, 0.22, y);
        col += vec3(0.80, 0.90, 1.0) * stars * (1.0 - moon_disc);
    } else if (sky_mode == 5) {
        // 5. Céu Pastel / Elpis (Dreamy Lavender, Peach & Cerulean)
        vec3 zenith = vec3(0.24, 0.45, 0.78);
        vec3 mid_lav = vec3(0.56, 0.48, 0.74);
        vec3 horizon = vec3(0.88, 0.68, 0.66);
        vec3 below = vec3(0.42, 0.38, 0.46);

        col = mix(horizon, mid_lav, smoothstep(0.0, 0.26, y));
        col = mix(col, zenith, smoothstep(0.22, 0.75, y));
        col = mix(below, col, smoothstep(-0.16, 0.02, y));

        // Seamless C-infinity silky pastel clouds
        vec3 cloud_p = vec3(dir.x * 2.2, dir.y * 5.8, dir.z * 2.2) + vec3(TIME * 0.008, 0.0, 0.0);
        float cl = smooth_fbm(cloud_p);
        float cloud_mask = smoothstep(0.45, 0.78, cl) * smoothstep(-0.02, 0.16, y) * (1.0 - smoothstep(0.58, 0.95, y));
        col = mix(col, vec3(0.95, 0.90, 0.92), cloud_mask * 0.54);
    } else if (sky_mode == 6) {
        // 6. Preto Infinito (Dramatic Spotlight)
        float spot = exp(-pow(length(vec2(dir.x, dir.y - 0.12)) * 2.2, 2.0)) * smoothstep(0.0, 0.9, -dir.z);
        col = vec3(0.003, 0.0035, 0.005) + vec3(0.022, 0.025, 0.032) * spot;
    } else if (sky_mode == 7) {
        // 7. Estúdio Quente (Fashion Beige / Creme)
        vec3 top_c = vec3(0.76, 0.69, 0.60);
        vec3 hor_c = vec3(0.60, 0.53, 0.45);
        vec3 gnd_c = vec3(0.16, 0.13, 0.11);
        col = mix(hor_c, top_c, smoothstep(-0.02, 0.55, y));
        col = mix(gnd_c, col, smoothstep(-0.18, 0.02, y));
        if (show_grid) {
            col = apply_studio_grid(col, dir, vec3(0.28, 0.23, 0.18), 0.70);
        }
    } else if (sky_mode == 8) {
        // 8. Chroma Key (Verde)
        col = vec3(0.0, 0.58, 0.08);
    } else {
        // 9. Chroma Key (Branco Puro)
        col = vec3(3.2, 3.2, 3.2);
    }

    ALBEDO = col;
}
