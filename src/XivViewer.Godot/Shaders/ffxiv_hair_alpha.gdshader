shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable;

uniform bool has_norm_tex = false;
uniform bool has_mask_tex = false;

uniform vec4 hair_color : source_color = vec4(0.62, 0.22, 0.17, 1.0);
uniform vec4 highlight_color : source_color = vec4(0.90, 0.65, 0.45, 1.0);
uniform bool enable_highlights = false;
uniform bool is_eyelash_or_brow = false;
uniform bool full_alpha_pass = false;
uniform float normal_strength : hint_range(0.0, 2.0) = 0.85;

varying float v_strand_ao;
varying float v_front_facing;
varying vec3 v_sculpted_normal;

void vertex() {
    v_sculpted_normal = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    vec4 norm_sample = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 0.0, 1.0);
    vec4 mask_sample = has_mask_tex ? texture(mask_tex, UV) : vec4(0.65, 0.45, 0.2, 1.0);

    float raw_alpha = has_norm_tex ? norm_sample.a : 1.0;
    if (raw_alpha < 0.02) {
        discard;
    }
    // For Hair NextPass, skip pixels already rendered opaquely by Pass 1 (preserves Pass 1 Kajiya-Kay sheen!)
    bool use_full_alpha = is_eyelash_or_brow || full_alpha_pass;
    if (!use_full_alpha && raw_alpha >= 0.68) {
        discard;
    }

    // Soft feathered transparency:
    // - On eyebrows/eyelashes (_etc_a) and standalone translucent overlays: full smooth alpha!
    // - On hair NextPass: smoothly blends wispy hairline & strand tips over forehead/background!
    float final_alpha = use_full_alpha
        ? clamp(raw_alpha * (is_eyelash_or_brow ? 1.18 : 1.0), 0.0, 1.0)
        : smoothstep(0.02, 0.68, raw_alpha);

    ALPHA = final_alpha;

    float hl_weight = (enable_highlights && has_norm_tex && !is_eyelash_or_brow)
        ? smoothstep(0.05, 0.85, norm_sample.b * 1.40)
        : 0.0;
    vec3 base_hair = mix(hair_color.rgb, highlight_color.rgb, hl_weight);

    // On _etc_a (FFXIV hair.shpk with 0xB7FA33E2 = 0.30):
    // - Upper UV half (UV.y < 0.50) = Eyelashes -> crisp dark charcoal-black lash color
    // - Lower UV half (UV.y >= 0.50) = Eyebrows -> darkened/muted hair shade (~0.36x) matching in-game FFXIV!
    if (is_eyelash_or_brow) {
        float uv_lash = 1.0 - smoothstep(0.45, 0.53, UV.y);
        float mask_lash = has_mask_tex ? smoothstep(0.58, 0.80, mask_sample.b) : 0.0;
        float lash_mask = max(uv_lash, mask_lash);

        vec3 dark_brow = base_hair * 0.36 + vec3(0.010, 0.008, 0.008);
        vec3 dark_lash = base_hair * 0.06 + vec3(0.010, 0.009, 0.010);
        base_hair = mix(dark_brow, dark_lash, lash_mask);
    }

    float strand_ao = has_mask_tex ? mask_sample.r : 0.70;
    float ao_curve = is_eyelash_or_brow
        ? mix(0.58, 1.02, strand_ao)
        : mix(0.46, 1.06, smoothstep(0.06, 0.92, strand_ao));
    float is_front = FRONT_FACING ? 1.0 : 0.0;

    vec3 final_albedo = base_hair * ao_curve * (is_eyelash_or_brow ? 1.0 : mix(0.64, 1.0, is_front));

    ALBEDO = final_albedo;
    AO = mix(0.70, 1.0, strand_ao);
    ROUGHNESS = is_eyelash_or_brow ? 0.82 : 0.74;
    SPECULAR = 0.06;
    METALLIC = 0.0;

    v_strand_ao = strand_ao;
    v_front_facing = is_front;

    if (has_norm_tex && !is_eyelash_or_brow) {
        vec2 n_xy = norm_sample.rg * 2.0 - 1.0;
        n_xy.y = -n_xy.y;
        float n_z = sqrt(max(0.0, 1.0 - dot(n_xy, n_xy)));
        NORMAL_MAP = vec3(n_xy * 0.5 + 0.5, n_z * 0.5 + 0.5);
        NORMAL_MAP_DEPTH = normal_strength * 0.65;
    }
}

void light() {
    vec3 N = normalize(NORMAL);
    vec3 L = normalize(LIGHT);
    vec3 shade_N = normalize(mix(normalize(v_sculpted_normal), N, mix(0.45, 1.0, v_front_facing)));
    float ndotl = dot(shade_N, L);
    float wrapped = clamp((ndotl + 0.50) / 1.50, 0.0, 1.0);
    float soft_atten = mix(0.76, 1.0, ATTENUATION);
    vec3 shadow_tint = vec3(0.16, 0.16, 0.18);
    DIFFUSE_LIGHT += mix(shadow_tint, vec3(1.0), wrapped * soft_atten) * LIGHT_COLOR * (1.0 / PI);
}
