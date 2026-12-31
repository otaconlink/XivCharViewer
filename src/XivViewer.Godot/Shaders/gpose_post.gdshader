shader_type canvas_item;

// Smooth cinematic radial vignette overlay rendered inside the studio SubViewport.
// Pure alpha blend (no SCREEN_TEXTURE copy), resolution-independent for 1x & 2x photo captures,
// and cleanly hidden when rendering transparent character-only PNGs.
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.0;
uniform vec3 vignette_color : source_color = vec3(0.02, 0.02, 0.04);

void fragment() {
    vec2 centered = (UV - vec2(0.5)) * 2.0;
    // Slight aspect-softened ellipse so corners darken gracefully on both 16:9 and portrait crops
    float dist = length(centered * vec2(0.88, 0.96));
    float inner = mix(0.95, 0.36, vignette_strength);
    float outer = mix(1.55, 1.22, vignette_strength);
    float edge = smoothstep(inner, outer, dist);
    float alpha = clamp(edge * vignette_strength * 0.88, 0.0, 0.92);
    COLOR = vec4(vignette_color, alpha);
}
