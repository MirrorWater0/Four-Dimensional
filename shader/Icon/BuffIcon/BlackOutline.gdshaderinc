// Procedural icons supply buff_icon_sample(); texture icons sample their original art.
#ifdef BUFF_SHARED_ART
uniform float buff_outline_px : hint_range(0.0, 3.0) = 0.0;
#else
uniform float buff_outline_px : hint_range(0.0, 3.0) = 1.5;
#endif

#ifdef BUFF_TEXTURE_ART
#define SAMPLE_ICON(at_uv) buff_texture_sample(TEXTURE, at_uv)
#else
#define SAMPLE_ICON(at_uv) buff_icon_sample(at_uv)
#endif

void fragment() {
    vec2 uv = UV;
#ifdef BUFF_TEXTURE_ART
    // Undo the stretch from the padded quad without shrinking the original image.
    uv += (2.0 * UV - 1.0) * pad_local * fwidth(UV) / max(fwidth(original_position), vec2(0.00001));
#endif
    vec4 art = SAMPLE_ICON(uv);
    if (buff_outline_px > 0.0) {
        vec2 dx = dFdx(uv) * buff_outline_px;
        vec2 dy = dFdy(uv) * buff_outline_px;
        vec2 diagonal_a = (dx + dy) * 0.707107;
        vec2 diagonal_b = (dx - dy) * 0.707107;
        float nearby = max(SAMPLE_ICON(uv + dx).a, SAMPLE_ICON(uv - dx).a);
        nearby = max(nearby, max(SAMPLE_ICON(uv + dy).a, SAMPLE_ICON(uv - dy).a));
        nearby = max(nearby, max(SAMPLE_ICON(uv + diagonal_a).a, SAMPLE_ICON(uv - diagonal_a).a));
        nearby = max(nearby, max(SAMPLE_ICON(uv + diagonal_b).a, SAMPLE_ICON(uv - diagonal_b).a));
        // Follow the solid silhouette, not the faint outer glow or uniform translucent fills.
        float ink = smoothstep(0.08, 0.65, nearby) * smoothstep(0.0, 0.35, nearby - art.a);
        float alpha = art.a + (1.0 - art.a) * ink;
        art.rgb *= art.a / max(alpha, 0.00001);
        art.a = alpha;
    }
#ifdef BUFF_TEXTURE_ART
    COLOR = icon_tint * art;
#else
#ifdef BUFF_UNMODULATED_ART
    COLOR = art;
#else
    COLOR *= art;
#endif
#endif
}
