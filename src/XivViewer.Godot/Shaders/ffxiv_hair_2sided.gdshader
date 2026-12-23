shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable;

uniform bool has_norm_tex = false;
uniform bool has_mask_tex = false;

uniform vec4 hair_color : source_color = vec4(0.62, 0.22, 0.17, 1.0);
uniform vec4 highlight_color : source_color = vec4(0.90, 0.65, 0.45, 1.0);
uniform bool enable_highlights = false;
uniform bool use_alpha_scissor = true;
uniform float alpha_threshold : hint_range(0.0, 1.0) = 0.38;
uniform float normal_strength : hint_range(0.0, 2.5) = 1.65;

varying float v_strand_shift;
varying float v_strand_ao;
varying float v_spec_mask;
varying float v_front_facing;
varying vec3 v_hair_tint;
varying vec3 v_view_binormal;

void fragment() {
    vec4 norm_sample = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 0.0, 1.0);
    vec4 mask_sample = has_mask_tex ? texture(mask_tex, UV) : vec4(0.65, 0.45, 0.2, 1.0);

    float alpha = has_norm_tex ? norm_sample.a : 1.0;
    if (use_alpha_scissor) {
        ALPHA = alpha;
        ALPHA_SCISSOR_THRESHOLD = alpha_threshold;
        ALPHA_ANTIALIASING_EDGE = 0.18;
    }

    float hl_weight = (enable_highlights && has_norm_tex)
        ? smoothstep(0.05, 0.85, norm_sample.b * 1.40)
        : 0.0;
    vec3 base_hair = mix(hair_color.rgb, highlight_color.rgb, hl_weight);

    float strand_ao = has_mask_tex ? mask_sample.r : 0.72;
    float vert_ao = clamp(COLOR.r, 0.58, 1.0);
    float is_front = FRONT_FACING ? 1.0 : 0.0;

    // On genuinely 2-sided hairstyles (HideBackfaces=false, e.g. h0119), interior backfaces sit softly in shadow
    float fiber_curve = mix(0.30, 1.10, smoothstep(0.05, 0.92, strand_ao));
    vec3 final_albedo = base_hair * fiber_curve * vert_ao * mix(0.68, 1.0, is_front);

    ALBEDO = final_albedo;
    AO = mix(0.45, 1.0, strand_ao) * vert_ao;

    ROUGHNESS = has_mask_tex ? clamp(mix(0.58, 0.82, mask_sample.g), 0.54, 0.84) : 0.68;
    SPECULAR = 0.08;
    METALLIC = 0.0;

    float fine_shift = has_norm_tex ? (norm_sample.r - 0.5) * 0.42 : 0.0;
    v_strand_shift = (has_mask_tex ? (mask_sample.g - 0.5) * 0.55 : 0.0) + fine_shift;
    v_strand_ao = strand_ao * vert_ao;
    v_spec_mask = has_mask_tex ? clamp(mask_sample.b * 2.40, 0.35, 0.90) : 0.50;
    v_front_facing = is_front;
    v_hair_tint = base_hair;
    v_view_binormal = normalize(BINORMAL);

    if (has_norm_tex) {
        vec2 n_xy = norm_sample.rg * 2.0 - 1.0;
        n_xy.y = -n_xy.y;
        float n_z = sqrt(max(0.0, 1.0 - dot(n_xy, n_xy)));
        NORMAL_MAP = vec3(n_xy * 0.5 + 0.5, n_z * 0.5 + 0.5);
        NORMAL_MAP_DEPTH = FRONT_FACING ? normal_strength : normal_strength * 0.55;
    }
}

float strand_specular(vec3 T, vec3 V, vec3 L, float exponent) {
    vec3 H = normalize(L + V);
    float dotTH = dot(T, H);
    float sinTH = sqrt(max(0.0, 1.0 - dotTH * dotTH));
    float dirAtten = smoothstep(-0.5, 0.15, dotTH);
    return dirAtten * pow(sinTH, exponent);
}

void light() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    vec3 L = normalize(LIGHT);
    vec3 B = normalize(v_view_binormal);

    float ndotl = dot(N, L);
    float wrapped = clamp((ndotl + 0.24) / 1.24, 0.0, 1.0);
    float soft_atten = mix(0.76, 1.0, ATTENUATION);
    vec3 shadow_tint = vec3(0.07, 0.09, 0.14);
    vec3 diffuse_term = mix(shadow_tint, vec3(1.0), wrapped * soft_atten);
    DIFFUSE_LIGHT += diffuse_term * LIGHT_COLOR * (1.0 / PI);

    float lit_mask = smoothstep(-0.04, 0.42, ndotl) * mix(0.22, 1.0, v_strand_ao) * v_spec_mask * soft_atten * v_front_facing;

    vec3 T1 = normalize(B + N * (v_strand_shift - 0.12));
    float spec1 = strand_specular(T1, V, L, 84.0) * 0.46;

    vec3 T2 = normalize(B + N * (v_strand_shift + 0.20));
    float spec2 = strand_specular(T2, V, L, 24.0) * 0.50;

    vec3 primary_col = mix(v_hair_tint * 1.35 + vec3(0.05), vec3(1.0, 0.99, 0.97), 0.30);
    vec3 secondary_col = v_hair_tint * 1.40;

    float fresnel = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 3.2);
    vec3 rim_sheen = (v_hair_tint * 0.50 + vec3(0.06)) * fresnel * 0.14 * smoothstep(-0.15, 0.55, ndotl) * soft_atten * v_front_facing;

    SPECULAR_LIGHT += ((primary_col * spec1 + secondary_col * spec2) * lit_mask + rim_sheen) * LIGHT_COLOR * (1.0 / PI);
}
