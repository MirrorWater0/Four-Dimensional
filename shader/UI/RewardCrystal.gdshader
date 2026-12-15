shader_type spatial;
render_mode unshaded, cull_disabled;

uniform bool filament = false;
uniform bool pane = false;
uniform bool inlay = false;
uniform bool starter = false;
uniform vec4 crystal_color : source_color = vec4(0.85);
uniform float phase = 0.0;

void fragment() {
    vec3 n = normalize(NORMAL);
    float facet = abs(dot(n, normalize(vec3(-0.54, 0.74, 0.41))));
    float rim = 1.0 - abs(dot(n, VIEW));
    // The UVs follow each fold, so light travels around a loop and across its bevels.
    float u = UV.x;
    float du = max(fwidth(u), 0.004);
    float edge_distance = min(min(u, 1.0 - u), abs(u - 0.5));
    float edge = 1.0 - smoothstep(0.0, du * 1.35, edge_distance);
    float beam = fract(UV.y - TIME * 0.14 + phase * 0.17);
    float sweep = exp(-abs(beam - 0.5) * 25.0);
    float score = (1.0 - smoothstep(0.01, 0.09 + fwidth(UV.y)*19.0, abs(fract(UV.y * 19.0) - 0.5)))
        * smoothstep(0.74, 0.78, u) * (1.0 - smoothstep(0.90, 0.94, u));

    vec3 pearl = vec3(0.91, 0.95, 0.98);
    vec3 smoke = mix(vec3(0.12, 0.17, 0.24), crystal_color.rgb, 0.23);
    vec3 glass = mix(smoke, pearl, smoothstep(0.18, 0.89, facet));
    glass = mix(glass, crystal_color.rgb, 0.30 * rim + 0.25 * sweep);
    float engraving = clamp(edge * 0.83 + score * 0.56 + sweep * 0.40, 0.0, 1.0);
    ALBEDO = filament ? mix(crystal_color.rgb * 0.68, pearl, 0.27 + sweep * 0.67)
                      : mix(glass, pearl, engraving);
    ALPHA = filament ? 0.69 + 0.31 * sweep
                     : clamp(0.20 + 0.44 * facet + 0.13 * rim + 0.48 * engraving, 0.0, 0.98);
    if (pane) {
        float diagonal = UV.y + UV.x * 0.23;
        float glaze = smoothstep(0.18, 0.55, diagonal) * (1.0 - smoothstep(0.55, 0.67, diagonal));
        ALBEDO = mix(vec3(0.045, 0.072, 0.115), crystal_color.rgb, 0.10 + 0.21 * glaze);
        ALPHA = 0.36 + 0.12 * glaze;
    } else if (inlay) {
        ALBEDO = mix(crystal_color.rgb, pearl, 0.32 + 0.55 * facet + 0.12 * sweep);
        ALPHA = 0.96;
    }
    if (starter) {
        // A reflected softbox follows the turn of the object, as on the title-screen crystal.
        vec3 reflection = reflect(-VIEW, n);
        float band = abs(VERTEX.x + .42 * VERTEX.y + reflection.x * 1.3 + .72 * sin(TIME * .47 + phase));
        float broad = 1.0 - smoothstep(.06, .68, band);
        float glint = 1.0 - smoothstep(.0, .09, abs(band - .24));
        vec3 tint = mix(crystal_color.rgb, pearl, .17);
        if (pane) {
            ALBEDO = vec3(.012, .02, .036) + tint * (.055 + .16 * broad + .068 * glint);
            ALPHA = .66 + .18 * broad;
        } else if (filament || inlay) {
            vec3 radiance = crystal_color.rgb * crystal_color.rgb;
            if (inlay) {
                float breath = .5 + .5 * sin(TIME * 1.35 + phase + VERTEX.y * 2.5);
                // Keep the facets tinted and let only the moving highlight reach full white.
                ALBEDO = mix(tint, pearl, .12 + .24 * facet) * (.69 + .24 * facet);
                ALBEDO += radiance * (.62 + .53 * breath + .52 * glint);
            } else {
                ALBEDO = mix(tint, pearl, .12 + .32 * facet + .42 * glint) + radiance * 1.85 * sweep;
            }
            ALPHA = inlay ? 1.0 : 0.83 + 0.17 * glint;
        } else {
            vec3 crystal = tint * (.075 + .54 * facet * facet + .21 * rim + .18 * broad);
            ALBEDO = mix(crystal, pearl, clamp(engraving * .53 + glint * .49 + rim * rim * .32, 0., 1.));
            ALBEDO += crystal_color.rgb * (2.1 * sweep * edge);
            ALPHA = clamp(.38 + .46 * facet + .36 * engraving + .24 * glint, .40, .98);
        }
    }
}
