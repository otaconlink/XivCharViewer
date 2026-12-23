shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D base_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable;

uniform bool has_base_tex = false;
uniform bool has_norm_tex = false;
uniform bool has_mask_tex = false;

uniform vec4 eye_color_left : source_color = vec4(0.29, 0.61, 0.83, 1.0);
uniform vec4 eye_color_right : source_color = vec4(0.29, 0.61, 0.83, 1.0);
uniform bool enable_odd_eyes = false;

varying float v_eye_side;

void vertex() {
    // In FFXIV bind space, character's left eye is at +X and right eye is at -X
    v_eye_side = VERTEX.x;
}

void fragment() {
    vec4 base_sample = has_base_tex ? texture(base_tex, UV) : vec4(1.0);
    vec4 norm_sample = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 1.0, 1.0);
    vec4 mask_sample = has_mask_tex ? texture(mask_tex, UV) : vec4(0.0, 0.2, 1.0, 1.0);

    // eye01_mask.b separates the iris (1.0) from the sclera (0.0)
    float iris_mask = has_mask_tex ? clamp(mask_sample.b, 0.0, 1.0) : 1.0;

    vec3 chosen_eye = (enable_odd_eyes && v_eye_side < 0.0) ? eye_color_right.rgb : eye_color_left.rgb;
    // Keep sclera crisp luminous white and iris rich & vibrant like FFXIV Dawntrail
    vec3 sclera = base_sample.rgb * 1.06;
    vec3 iris = base_sample.rgb * chosen_eye * 1.65;
    vec3 eye_albedo = mix(sclera, iris, iris_mask);
    ALBEDO = eye_albedo;

    // Gentle ambient self-illumination prevents deep eyelid shadows from turning eyes murky grey
    EMISSION = eye_albedo * mix(0.14, 0.22, iris_mask);

    // Wet glossy cornea clearcoat for crisp anime/FFXIV studio catchlights
    ROUGHNESS = mix(0.14, 0.04, iris_mask);
    SPECULAR = 0.95;
    CLEARCOAT = 1.0;
    CLEARCOAT_ROUGHNESS = 0.03;
    METALLIC = 0.0;

    if (has_norm_tex) {
        vec2 n_xy = norm_sample.rg * 2.0 - 1.0;
        n_xy.y = -n_xy.y;
        float n_z = sqrt(max(0.0, 1.0 - dot(n_xy, n_xy)));
        NORMAL_MAP = vec3(n_xy * 0.5 + 0.5, n_z * 0.5 + 0.5);
        NORMAL_MAP_DEPTH = 0.35;
    }
}
