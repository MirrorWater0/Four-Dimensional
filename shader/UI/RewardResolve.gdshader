shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

varying vec4 modulation;

void vertex() {
    modulation = COLOR;
}

void fragment() {
    // Integrate the screen pixel, even when the card is moving between texels.
    vec2 d = fwidth(UV) * 0.25;
    vec4 sample_sum = texture(TEXTURE, UV + d) + texture(TEXTURE, UV - d)
                    + texture(TEXTURE, UV + vec2(d.x, -d.y))
                    + texture(TEXTURE, UV + vec2(-d.x, d.y));
    // The transparent viewport has already composited RGB over black.
    COLOR = sample_sum * 0.25 * vec4(modulation.rgb, 1.0) * modulation.a;
}
