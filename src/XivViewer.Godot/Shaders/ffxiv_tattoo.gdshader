shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D norm_tex : filter_linear_mipmap, repeat_enable;
uniform bool has_norm_tex = false;
uniform vec4 tattoo_color : source_color = vec4(0.18, 0.16, 0.15, 1.0);

void fragment() {
    vec4 n = has_norm_tex ? texture(norm_tex, UV) : vec4(0.5, 0.5, 1.0, 0.0);
    float alpha = has_norm_tex ? n.a : 0.0;
    ALPHA = alpha;
    ALPHA_SCISSOR_THRESHOLD = 0.35;
    ALPHA_ANTIALIASING_EDGE = 0.20;

    ALBEDO = tattoo_color.rgb;
    ROUGHNESS = 0.65;
    SPECULAR = 0.25;
    METALLIC = 0.0;
}
