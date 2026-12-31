shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque, shadows_disabled, fog_disabled;

uniform sampler2D backdrop_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform bool has_tex = false;
uniform float tex_aspect = 1.777778;
// 0 = Cover (fill screen preserving aspect), 1 = Contain (fit inside screen with subtle dark frame)
uniform int fit_mode = 0;
uniform float blur_amount : hint_range(0.0, 1.0) = 0.0;
uniform float brightness : hint_range(0.2, 1.6) = 1.0;

void vertex() {
    // Place quad on the exact Reverse-Z far plane (z = 0.00001 in Godot 4 Forward+)
    // so it always renders cleanly BEHIND all 3D character meshes, hair, VFX, and floor,
    // regardless of Camera FOV, HOffset, Roll, or 1x/2x capture resolution!
    POSITION = vec4(VERTEX.xy, 0.00001, 1.0);
}

vec2 compute_fitted_uv(vec2 screen_uv, float view_aspect) {
    vec2 uv = screen_uv;
    if (fit_mode == 0) {
        // Cover: crop excess edges cleanly while preserving exact image proportions
        if (view_aspect > tex_aspect) {
            float scale = tex_aspect / max(view_aspect, 0.001);
            uv.y = (uv.y - 0.5) * scale + 0.5;
        } else {
            float scale = view_aspect / max(tex_aspect, 0.001);
            uv.x = (uv.x - 0.5) * scale + 0.5;
        }
    } else {
        // Contain: fit full image inside viewport
        if (view_aspect > tex_aspect) {
            float scale = view_aspect / max(tex_aspect, 0.001);
            uv.x = (uv.x - 0.5) * scale + 0.5;
        } else {
            float scale = tex_aspect / max(view_aspect, 0.001);
            uv.y = (uv.y - 0.5) * scale + 0.5;
        }
    }
    return uv;
}

vec3 sample_blurred(vec2 uv, vec2 px_radius) {
    vec3 acc = texture(backdrop_tex, clamp(uv, vec2(0.0), vec2(1.0))).rgb * 0.16;

    // Inner ring (8 taps)
    for (int i = 0; i < 8; i++) {
        float ang = float(i) * 0.78539816;
        vec2 off = vec2(cos(ang), sin(ang)) * px_radius * 0.52;
        acc += texture(backdrop_tex, clamp(uv + off, vec2(0.0), vec2(1.0))).rgb * 0.065;
    }

    // Outer ring (8 taps, staggered 22.5 deg for smooth bokeh disk)
    for (int i = 0; i < 8; i++) {
        float ang = float(i) * 0.78539816 + 0.39269908;
        vec2 off = vec2(cos(ang), sin(ang)) * px_radius;
        acc += texture(backdrop_tex, clamp(uv + off, vec2(0.0), vec2(1.0))).rgb * 0.04;
    }

    return acc;
}

void fragment() {
    if (!has_tex) {
        ALBEDO = vec3(0.08, 0.09, 0.12);
    } else {
        float view_aspect = VIEWPORT_SIZE.x / max(VIEWPORT_SIZE.y, 1.0);
        vec2 uv = compute_fitted_uv(SCREEN_UV, view_aspect);

        if (fit_mode == 1 && (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)) {
            ALBEDO = vec3(0.05, 0.06, 0.08);
        } else {
            vec3 col;
            if (blur_amount > 0.005) {
                float r = blur_amount * 0.028;
                vec2 px_radius = vec2(r / max(tex_aspect, 0.5), r);
                col = sample_blurred(uv, px_radius);
            } else {
                col = texture(backdrop_tex, clamp(uv, vec2(0.0), vec2(1.0))).rgb;
            }
            ALBEDO = col * brightness;
        }
    }
}
