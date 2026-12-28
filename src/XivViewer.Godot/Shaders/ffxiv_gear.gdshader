shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D base_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D id_tex : filter_nearest, repeat_enable;
// 32x3 RGBAF LUT: y=0 Diffuse.rgb + roughness.a, y=1 Specular.rgb + metallic.a, y=2 Emissive.rgb
uniform sampler2D colorset_lut : filter_nearest, repeat_disable;

uniform bool has_base_tex = false;
uniform bool has_norm_tex = false;
uniform bool has_mask_tex = false;
uniform bool has_id_tex = false;
uniform bool has_colorset = false;
uniform bool is_legacy_colorset = false;
uniform bool is_stockings = false;
uniform bool norm_is_two_channel = false;
uniform vec4 skin_color : source_color = vec4(0.93, 0.78, 0.69, 1.0);
uniform float normal_strength : hint_range(0.0, 2.0) = 0.85;
uniform float emissive_scale : hint_range(0.0, 3.0) = 1.0;

void fragment() {
    vec4 base_sample = has_base_tex ? texture(base_tex, UV) : vec4(1.0);
    vec4 norm_sample = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 1.0, 1.0);
    vec4 mask_sample = has_mask_tex ? texture(mask_tex, UV) : vec4(0.85, 0.5, 0.25, 1.0);

    // Alpha cutout for FFXIV equipment:
    // Equipment _n.tex/_norm.tex stores alpha cutout in B channel (or A when B is solid), and _d.tex in A.
    float alpha = 1.0;
    if (has_base_tex && base_sample.a < 0.99) {
        alpha = base_sample.a;
    } else if (has_norm_tex && !norm_is_two_channel) {
        alpha = min(norm_sample.b, norm_sample.a);
    }
    if (alpha < 0.42) {
        discard;
    }

    vec3 albedo_col = base_sample.rgb;
    float roughness_val = 0.55;
    float metallic_val = 0.04;
    float specular_val = 0.45;
    vec3 emissive_col = vec3(0.0);

    if (has_colorset && has_id_tex) {
        vec4 id_sample = texture(id_tex, UV);
        float pair_idx = clamp(floor(id_sample.r * 15.0 + 0.5), 0.0, 15.0);

        vec4 lut_diff;
        vec4 lut_spec;
        vec4 lut_emis;

        if (is_legacy_colorset) {
            // Pure 16-row ColorSet indexes rows 0..15 directly via id.r
            float u = (pair_idx + 0.5) / 32.0;
            lut_diff = texture(colorset_lut, vec2(u, 0.5 / 3.0));
            lut_spec = texture(colorset_lut, vec2(u, 1.5 / 3.0));
            lut_emis = texture(colorset_lut, vec2(u, 2.5 / 3.0));
        } else {
            // Dawntrail 32-row ColorSet (character.shpk, characterlegacy.shpk, characterstockings.shpk):
            // id.g = 0.0 selects the primary (odd) row 2*k+1; id.g = 1.0 blends toward the secondary (even) row 2*k!
            float u_primary = (pair_idx * 2.0 + 1.5) / 32.0;
            float u_secondary = (pair_idx * 2.0 + 0.5) / 32.0;
            float blend = clamp(id_sample.g, 0.0, 1.0);
            lut_diff = mix(texture(colorset_lut, vec2(u_primary, 0.5 / 3.0)), texture(colorset_lut, vec2(u_secondary, 0.5 / 3.0)), blend);
            lut_spec = mix(texture(colorset_lut, vec2(u_primary, 1.5 / 3.0)), texture(colorset_lut, vec2(u_secondary, 1.5 / 3.0)), blend);
            lut_emis = mix(texture(colorset_lut, vec2(u_primary, 2.5 / 3.0)), texture(colorset_lut, vec2(u_secondary, 2.5 / 3.0)), blend);
        }

        // Apply fabric fold/seam shading from _m.tex/_mask.tex R channel
        float ao_shade = has_mask_tex ? mix(0.28, 1.10, mask_sample.r) : 1.0;
        vec3 cs_diffuse = lut_diff.rgb * ao_shade;
        albedo_col = has_base_tex ? (base_sample.rgb * lut_diff.rgb) : cs_diffuse;

        metallic_val = clamp(lut_spec.a, 0.0, 0.94);
        roughness_val = clamp(lut_diff.a, 0.16, 0.92);
        if (has_mask_tex) {
            roughness_val = clamp(roughness_val * mix(0.76, 1.18, 1.0 - mask_sample.g * 0.45), 0.14, 0.94);
        }

        // Dielectric glossy leather/silk uses lut_spec luminance for specular reflectance (never turning black leather white!)
        float spec_lum = dot(lut_spec.rgb, vec3(0.2126, 0.7152, 0.0722));
        specular_val = clamp(mix(0.28, 0.85, spec_lum), 0.25, 0.88);

        // Smooth continuous metallic tinting ONLY for true high-metalness surfaces (no hard threshold artifacts!)
        float metal_tint = smoothstep(0.50, 0.90, metallic_val);
        albedo_col = mix(albedo_col, lut_spec.rgb * ao_shade, metal_tint * 0.78);

        // Native FFXIV characterstockings.shpk sheer nylon/tights simulation:
        // Front-facing sheer parts subtly reveal warm underlying skin; grazing angles & opaque bands stay solid!
        if (is_stockings) {
            float diff_lum = dot(lut_diff.rgb, vec3(0.2126, 0.7152, 0.0722));
            // Sheer nylon lives on primary row (id.g low); opaque shadow/band has higher id.g or bright diff_lum
            float sheer_mask = (1.0 - smoothstep(0.18, 0.42, diff_lum)) * clamp(1.0 - id_sample.g * 0.80, 0.15, 1.0);
            float ndotv = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
            float skin_through = pow(ndotv, 1.45) * 0.34 * sheer_mask;
            albedo_col = mix(albedo_col, skin_color.rgb * ao_shade * 0.85, skin_through);
            roughness_val = mix(roughness_val, 0.68, sheer_mask);
            specular_val = mix(specular_val, 0.26, sheer_mask);
            metallic_val = 0.0;
        }

        emissive_col = lut_emis.rgb;
    } else if (has_mask_tex && !has_base_tex) {
        albedo_col = vec3(mask_sample.r);
    }

    ALBEDO = clamp(albedo_col, vec3(0.0), vec3(1.5));
    ROUGHNESS = roughness_val;
    METALLIC = metallic_val;
    SPECULAR = specular_val;
    EMISSION = emissive_col * emissive_scale;

    if (has_norm_tex) {
        vec2 n_xy = norm_sample.rg * 2.0 - 1.0;
        n_xy.y = -n_xy.y;
        float n_z = sqrt(max(0.0, 1.0 - dot(n_xy, n_xy)));
        NORMAL_MAP = vec3(n_xy * 0.5 + 0.5, n_z * 0.5 + 0.5);
        NORMAL_MAP_DEPTH = normal_strength;
    }
}
