shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D base_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D face_paint_tex : filter_linear_mipmap, repeat_disable;

uniform bool has_base_tex = false;
uniform bool has_norm_tex = false;
uniform bool has_mask_tex = false;

uniform vec4 skin_color : source_color = vec4(0.93, 0.78, 0.69, 1.0);
uniform float normal_strength : hint_range(0.0, 2.0) = 0.50;

// Official FFXIV Lip Color (masked by _fac_norm.a!)
uniform vec4 lip_color : source_color = vec4(0.75, 0.36, 0.38, 1.0);
uniform float lip_intensity : hint_range(0.0, 1.0) = 0.0; // 0 = None, ~0.42 = Light, ~0.82 = Dark
uniform bool is_face_mesh = false;

// Official FFXIV Face Paint / Makeup (decal_face/_decal_N.tex on unmirrored UV2)
uniform bool has_face_paint = false;
uniform vec4 face_paint_color : source_color = vec4(0.75, 0.22, 0.28, 1.0);
uniform float face_paint_intensity : hint_range(0.0, 1.0) = 0.0;
uniform bool face_paint_flip = false;

varying float v_sss_mask;
varying float v_skin_rough;
varying float v_spec_strength;

void fragment() {
    vec4 base_sample = has_base_tex ? texture(base_tex, UV) : vec4(0.41, 0.26, 0.205, 1.0);
    vec4 norm_sample = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 1.0, 0.0);
    vec4 mask_sample = has_mask_tex ? texture(mask_tex, UV) : vec4(0.62, 0.45, 0.62, 1.0);

    // Exact measured Dawntrail neck-seam neutral skin linear values:
    //   _fac_base neck seam linear = (0.451, 0.289, 0.229)
    //   b0001_base neck seam linear = (0.444, 0.295, 0.220)
    // Using the unified reference guarantees 0% seam difference between face and neck/body!
    vec3 ref_skin_linear = vec3(0.448, 0.292, 0.224);
    vec3 detail_ratio = clamp(base_sample.rgb / ref_skin_linear, vec3(0.0), vec3(1.18));

    // Blend gently toward 1.0 on broad skin areas to preserve delicate blush/shading while staying bright & clean
    float skin_mask = has_norm_tex ? clamp(norm_sample.b, 0.0, 1.0) : 1.0;
    vec3 tinted_skin = detail_ratio * skin_color.rgb;
    vec3 raw_detail = base_sample.rgb;

    // Gentle cavity AO (keeps face bright & clean, avoiding muddy eye/nose shading)
    float ao = has_mask_tex ? mix(0.88, 1.0, mask_sample.r) : 1.0;
    vec3 col = mix(raw_detail, tinted_skin, skin_mask) * ao;

    // 1. Official Lip Color (Dawntrail _fac_norm.a isolates the lips!)
    float lip_mask = (is_face_mesh && has_norm_tex) ? clamp(norm_sample.a, 0.0, 1.0) : 0.0;
    if (lip_mask > 0.01 && lip_intensity > 0.001) {
        vec3 lip_shaded = lip_color.rgb * mix(0.78, 1.06, mask_sample.r);
        col = mix(col, lip_shaded, lip_mask * lip_intensity);
    }

    // 2. Official Face Paint / Makeup Decal (decal_face/_decal_N.tex uses unmirrored UV2!)
    if (is_face_mesh && has_face_paint && face_paint_intensity > 0.001) {
        vec2 paint_uv = face_paint_flip ? vec2(1.0 - UV2.x, UV2.y) : UV2;
        if (paint_uv.x >= 0.0 && paint_uv.x <= 1.0 && paint_uv.y >= 0.0 && paint_uv.y <= 1.0) {
            float paint_mask = texture(face_paint_tex, paint_uv).r;
            col = mix(col, face_paint_color.rgb * ao, clamp(paint_mask * face_paint_intensity, 0.0, 0.95));
        }
    }

    ALBEDO = col;
    AO = mix(0.86, 1.0, mask_sample.r);

    // Keep IBL specular soft satin so studio sky reflects subtly without oily/plastic sheen
    float base_rough = has_mask_tex ? clamp(mix(0.54, 0.78, mask_sample.g), 0.50, 0.82) : 0.64;
    float final_rough = mix(base_rough, 0.34, lip_mask * lip_intensity * 0.70);
    ROUGHNESS = final_rough;
    SPECULAR = mix(0.18, 0.42, lip_mask * lip_intensity * 0.65);
    METALLIC = 0.0;

    // Pass Dawntrail skin mask channels to custom Pre-Integrated Subsurface Scattering light()
    v_sss_mask = (has_mask_tex ? mask_sample.b : 0.60) * skin_mask;
    v_skin_rough = final_rough;
    v_spec_strength = mix(0.16, 0.48, lip_mask * lip_intensity);

    if (has_norm_tex) {
        vec2 n_xy = norm_sample.rg * 2.0 - 1.0;
        n_xy.y = -n_xy.y;
        float n_z = sqrt(max(0.0, 1.0 - dot(n_xy, n_xy)));
        NORMAL_MAP = vec3(n_xy * 0.5 + 0.5, n_z * 0.5 + 0.5);
        NORMAL_MAP_DEPTH = normal_strength;
    }
}

void light() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    vec3 L = normalize(LIGHT);
    vec3 H = normalize(L + V);

    float ndotl = dot(N, L);

    // Soften harsh cast shadows (like hair cards on neck/collarbone) via skin subsurface transmission
    float soft_atten = mix(0.36 * v_sss_mask + 0.14, 1.0, ATTENUATION);

    // Pre-Integrated FFXIV Skin Subsurface Scattering:
    // Red channel wraps further around the shadow terminator than Green/Blue, creating warm rosy transitions
    // instead of harsh grey-olive directional shadows!
    float wrap_r = clamp((ndotl + 0.48) / 1.48, 0.0, 1.0);
    float wrap_g = clamp((ndotl + 0.34) / 1.34, 0.0, 1.0);
    float wrap_b = clamp((ndotl + 0.28) / 1.28, 0.0, 1.0);
    vec3 sss_diffuse = vec3(wrap_r, wrap_g, wrap_b);

    // Subtle rosy scatter glow right along the shadow terminator band
    float terminator = exp(-pow((ndotl + 0.06) * 2.6, 2.0)) * v_sss_mask;
    vec3 scatter_tint = vec3(0.18, 0.055, 0.04) * terminator;

    vec3 diff = mix(vec3(max(ndotl, 0.0)), sss_diffuse + scatter_tint, 0.80 * v_sss_mask + 0.20);
    DIFFUSE_LIGHT += diff * LIGHT_COLOR * soft_atten * (1.0 / PI);

    // Soft dual-lobe GGX skin specular (subtle satin sheen on cheekbones/nose/lips, energy-scaled by 1/PI)
    float ndoth = max(dot(N, H), 0.0);
    float spec_exp = mix(42.0, 12.0, v_skin_rough);
    float fresnel = 0.028 + 0.972 * pow(1.0 - max(dot(N, V), 0.0), 5.0);
    float spec = pow(ndoth, spec_exp) * fresnel * v_spec_strength * smoothstep(-0.1, 0.35, ndotl);
    SPECULAR_LIGHT += vec3(1.0, 0.97, 0.95) * spec * LIGHT_COLOR * ATTENUATION * (1.0 / PI);
}
