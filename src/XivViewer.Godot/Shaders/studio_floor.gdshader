shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform int sky_mode = 0;
uniform bool show_grid = true;
uniform vec3 accent_gold : source_color = vec3(0.875, 0.745, 0.455);

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    vec2 p = v_world_pos.xz;
    float r = length(p);

    vec3 c_center = vec3(0.065, 0.073, 0.088);
    vec3 c_outer = vec3(0.18, 0.20, 0.23);
    vec3 c_hor = vec3(0.53, 0.56, 0.60);
    vec3 line_col = vec3(0.45, 0.48, 0.53);
    vec3 tick_col = accent_gold;
    float floor_opacity = 1.0;
    float floor_rough_center = 0.62;
    float grid_strength = show_grid ? 1.0 : 0.0;

    if (sky_mode == 1) {
        // Estúdio Escuro
        c_center = vec3(0.011, 0.013, 0.018);
        c_outer = vec3(0.019, 0.024, 0.033);
        c_hor = vec3(0.026, 0.034, 0.048);
        line_col = vec3(0.18, 0.21, 0.28);
    } else if (sky_mode == 2) {
        // Etéreo (Criador FFXIV): sutil plataforma cósmica translúcida
        c_center = vec3(0.010, 0.024, 0.068);
        c_outer = vec3(0.008, 0.018, 0.050);
        c_hor = vec3(0.008, 0.016, 0.045);
        line_col = vec3(0.22, 0.52, 0.95);
        tick_col = vec3(0.40, 0.78, 1.0);
        floor_opacity = 0.52 * (1.0 - smoothstep(1.2, 4.2, r));
        floor_rough_center = 0.35;
    } else if (sky_mode == 3) {
        // Pôr do Sol (Costa del Sol)
        c_center = vec3(0.075, 0.048, 0.050);
        c_outer = vec3(0.14, 0.08, 0.07);
        c_hor = vec3(0.32, 0.14, 0.09);
        line_col = vec3(0.75, 0.45, 0.28);
        tick_col = vec3(1.0, 0.72, 0.30);
        floor_rough_center = 0.46;
    } else if (sky_mode == 4) {
        // Luar (Ishgard)
        c_center = vec3(0.014, 0.022, 0.038);
        c_outer = vec3(0.024, 0.040, 0.068);
        c_hor = vec3(0.045, 0.085, 0.145);
        line_col = vec3(0.36, 0.54, 0.78);
        tick_col = vec3(0.65, 0.85, 1.0);
        floor_rough_center = 0.42;
    } else if (sky_mode == 5) {
        // Elpis (Pastel)
        c_center = vec3(0.36, 0.32, 0.40);
        c_outer = vec3(0.52, 0.46, 0.54);
        c_hor = vec3(0.76, 0.62, 0.64);
        line_col = vec3(0.88, 0.84, 0.94);
        tick_col = vec3(0.95, 0.82, 0.90);
        floor_rough_center = 0.58;
    } else if (sky_mode == 6) {
        // Preto Infinito (Spotlight)
        c_center = vec3(0.006, 0.007, 0.009);
        c_outer = vec3(0.003, 0.0035, 0.005);
        c_hor = vec3(0.003, 0.0035, 0.005);
        line_col = vec3(0.10, 0.11, 0.14);
        floor_rough_center = 0.32;
    } else if (sky_mode == 7) {
        // Estúdio Quente (Creme)
        c_center = vec3(0.19, 0.15, 0.12);
        c_outer = vec3(0.34, 0.28, 0.23);
        c_hor = vec3(0.60, 0.53, 0.45);
        line_col = vec3(0.62, 0.54, 0.46);
        tick_col = vec3(0.88, 0.68, 0.36);
    }

    vec3 col = mix(c_center, c_outer, smoothstep(0.6, 5.5, r));

    // Subtle concentric turntable rings & floor grid (respects show_grid toggle!)
    float fw_r = max(fwidth(r), 0.002);
    float ring1 = 1.0 - smoothstep(0.004, 0.004 + fw_r * 1.5, abs(r - 0.85));
    float ring2 = 1.0 - smoothstep(0.006, 0.006 + fw_r * 1.5, abs(r - 1.45));
    float ring3 = 1.0 - smoothstep(0.004, 0.004 + fw_r * 1.5, abs(r - 2.30));

    vec2 g_uv = p * 0.85;
    vec2 g_cell = abs(fract(g_uv - 0.5) - 0.5) / max(fwidth(g_uv), vec2(0.001));
    float grid_line = (1.0 - clamp(min(g_cell.x, g_cell.y), 0.0, 1.0)) * (1.0 - smoothstep(1.8, 9.5, r));

    float front_tick = (1.0 - smoothstep(0.015, 0.020, abs(p.x)))
                     * smoothstep(0.75, 0.78, p.y)
                     * (1.0 - smoothstep(0.92, 0.95, p.y));

    col = mix(col, line_col, (ring1 * 0.22 + ring2 * 0.30 + ring3 * 0.14 + grid_line * 0.12) * grid_strength);
    col = mix(col, tick_col, front_tick * 0.72 * grid_strength);

    float far_fade = smoothstep(11.0, 19.5, r);
    col = mix(col, c_hor, far_fade * 0.65);

    ALBEDO = col;
    ALPHA = floor_opacity * (1.0 - smoothstep(13.0, 19.8, r));
    ROUGHNESS = mix(floor_rough_center, 0.90, smoothstep(1.0, 7.0, r));
    METALLIC = 0.06;
    SPECULAR = 0.35;
}
