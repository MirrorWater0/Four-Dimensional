shader_type canvas_item;
render_mode unshaded;

uniform vec2 panel_size = vec2(216.0, 80.0);
uniform vec4 line_color : source_color = vec4(0.82, 0.94, 0.93, 1.0);
uniform float line_width : hint_range(0.5, 3.0) = 1.0;
uniform float corner_cut : hint_range(4.0, 24.0) = 16.0;
uniform float hover_amount : hint_range(0.0, 1.0) = 0.0;
uniform float press_amount : hint_range(0.0, 1.0) = 0.0;
uniform float disabled_amount : hint_range(0.0, 1.0) = 0.0;

float segment(vec2 p, vec2 a, vec2 b) {
    vec2 v = b - a;
    return length(p - a - v * clamp(dot(p - a, v) / max(dot(v, v), 0.001), 0.0, 1.0));
}

void fragment() {
    vec2 size = max(panel_size, vec2(1.0));
    vec2 p = (UV - 0.5) * size;
    vec2 u = abs(p);
    vec2 edge = size * 0.5 - vec2(9.0 + press_amount * 3.0, 12.0);
    // Open ends keep the horizontal axis aligned with the round and intent markers.
    float reach = mix(edge.x * 0.55, 0.0, hover_amount);
    float rule = segment(u, vec2(reach, edge.y), vec2(edge.x - corner_cut, edge.y));
    float bracket = segment(u, vec2(edge.x - corner_cut, edge.y), vec2(edge.x, 0.0));
    float aa = max(fwidth(p.x), 0.65);
    float lines = 1.0 - smoothstep(0.0, line_width * aa, min(rule, bracket));
    float node = 1.0 - smoothstep(1.6, 1.6 + aa, length(u - vec2(edge.x, 0.0)));
    float fade = 1.0 - 0.68 * disabled_amount;
    float mask = (1.0 - smoothstep(0.0, 1.0, u.y - edge.y)) * (1.0 - smoothstep(0.0, edge.x, u.x));
    float ink = max(node, lines * (0.62 + hover_amount * 0.38));
    COLOR = vec4(line_color.rgb, fade * line_color.a * max(ink, mask * (0.03 + hover_amount * 0.09)));
}
