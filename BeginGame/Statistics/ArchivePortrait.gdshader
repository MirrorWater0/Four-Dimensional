shader_type canvas_item;
render_mode unshaded;

uniform vec4 accent : source_color;
uniform vec2 focus = vec2(0.5);
uniform float strip_width = 240.0;
uniform float phase = 0.0;
uniform float reveal : hint_range(0.0, 1.0) = 0.0;
uniform float emphasis : hint_range(0.0, 1.0) = 0.0;
uniform bool illustration = false;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

void fragment() {
    // The 56 px overhang lets neighbouring portraits share a diagonal edge.
    vec2 pixel = (UV - 0.5) * vec2(strip_width + 56.0, 200.0);
    float cut = pixel.x + pixel.y * 0.28 + strip_width * 0.5;
    float edge = reveal * (strip_width + 18.0) - cut;
    float mask = smoothstep(0.0, 1.5, cut) * smoothstep(0.0, 1.5, strip_width - cut);
    float t = TIME * 0.95 + phase;
    vec2 drift = vec2(sin(t) * 3.0, cos(t * 0.8) * 3.5);
    float height = illustration ? 570.0 : 545.0 + 42.0 * emphasis + 85.0 * (1.0 - reveal);
    vec2 size = vec2(TEXTURE_PIXEL_SIZE.y / TEXTURE_PIXEL_SIZE.x, 1.0) * height;
    vec2 uv = focus + (pixel + drift + vec2(0.0, 12.0)) / size;
    vec4 art = texture(TEXTURE, uv);
    float light = 1.0 - smoothstep(0.0, 0.84, length(UV - vec2(0.50, 0.32)));
    vec3 paper = mix(vec3(0.16, 0.175, 0.19), accent.rgb, 0.025 + light * 0.27);
    vec3 color = mix(paper, art.rgb, art.a);
    if (!illustration) {
        float caption = smoothstep(0.72, 0.88, UV.y) * (1.0 - smoothstep(0.08, 0.40, abs(UV.x - 0.5)));
        color *= 1.0 - 0.70 * caption;
    }
    float shine = abs(cut / strip_width - mod(TIME * 0.58 - phase * 0.24, 3.6) + 0.25);
    color += accent.rgb * (0.11 * (1.0 - art.a) * (1.0 - smoothstep(0.0, 0.20, shine))
        + 0.82 * (1.0 - smoothstep(0.0, 16.0, abs(edge)))
        + 0.36 * (1.0 - smoothstep(0.6, 2.2, cut)));
    COLOR = vec4(color, mask * smoothstep(0.0, 4.0, edge)) * tint;
}
