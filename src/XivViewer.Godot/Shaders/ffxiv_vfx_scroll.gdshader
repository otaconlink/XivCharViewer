shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled;

uniform sampler2D vfx_tex : source_color, repeat_enable, filter_linear_mipmap;
uniform bool has_tex = false;
uniform vec3 primary_color : source_color = vec3(1.0, 0.85, 0.45);
uniform vec3 secondary_color : source_color = vec3(0.95, 0.45, 0.15);
uniform vec3 accent_color : source_color = vec3(1.0, 0.96, 0.88);
uniform vec2 uv_scale = vec2(1.0, 1.0);
uniform vec2 uv_scroll = vec2(0.0, 0.0);
uniform float uv_rotate = 0.0;
uniform float intensity = 1.4;
uniform float alpha_fade = 1.0;
// 0 = radial magic circle plane, 1 = vertical swirling cylinder pillar, 2 = curved crescent slash arc
uniform int feather_mode = 0;

void fragment() {
    vec2 uv = UV;
    float edge_mask = 1.0;

    if (feather_mode == 0) {
        // Radial magic circle sigil on floor/ground plane
        vec2 centered = UV - vec2(0.5);
        float r = length(centered) * 2.0;
        edge_mask = 1.0 - smoothstep(0.72, 1.0, r);
        float c = cos(uv_rotate);
        float s = sin(uv_rotate);
        vec2 rot_uv = vec2(centered.x * c - centered.y * s, centered.x * s + centered.y * c) + vec2(0.5);
        uv = rot_uv * uv_scale + uv_scroll;
    } else if (feather_mode == 1) {
        // Open-ended vertical vortex / spell pillar with smooth top & bottom fade
        edge_mask = smoothstep(0.0, 0.22, UV.y) * (1.0 - smoothstep(0.68, 1.0, UV.y));
        uv = UV * uv_scale + uv_scroll;
    } else if (feather_mode == 2) {
        // Curved crescent slash arc (feathered smoothly along both sweep U and thickness V)
        float u_fade = smoothstep(0.05, 0.30, UV.x) * (1.0 - smoothstep(0.52, 0.82, UV.x));
        float v_fade = smoothstep(0.0, 0.28, UV.y) * (1.0 - smoothstep(0.72, 1.0, UV.y));
        edge_mask = u_fade * v_fade;
        uv = UV * uv_scale + uv_scroll;
    } else {
        // Mode 3: Real 3D AVFX Modl mesh (no artificial UV edge clipping)
        edge_mask = 1.0;
        uv = UV * uv_scale + uv_scroll;
    }

    float lum;
    vec3 tex_tint = vec3(1.0);
    if (has_tex) {
        vec4 t = texture(vfx_tex, uv);
        lum = max(t.r, max(t.g, t.b));
        float a_weight = mix(1.0, t.a, step(0.02, 1.0 - t.a));
        lum *= a_weight;
        // Preserve multi-hue texture detail while tinting with the skill's real AVFX palette
        tex_tint = mix(vec3(1.0), t.rgb / max(lum, 0.001), 0.35);
    } else {
        vec2 c = UV - vec2(0.5);
        float d = length(c) * 2.0;
        lum = exp(-d * d * 3.2);
    }

    float shape = clamp(lum * edge_mask, 0.0, 1.0);
    vec3 col = mix(secondary_color, primary_color, pow(clamp(lum, 0.0, 1.0), 0.65));
    col = mix(col, accent_color, smoothstep(0.68, 1.0, lum) * 0.65);
    col *= tex_tint;

    float final_alpha = shape * alpha_fade;
    ALBEDO = col * intensity * final_alpha;
    ALPHA = clamp(final_alpha, 0.0, 1.0);
}
