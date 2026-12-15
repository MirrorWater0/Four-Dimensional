shader_type canvas_item;
render_mode unshaded;

uniform float unfold : hint_range(0.0, 1.0) = 1.0;
uniform vec4 accent : source_color = vec4(0.53, 0.90, 0.83, 1.0);

void fragment() {
    // Map the tilted ellipse into a circle so each facet spans one angular sector.
    vec2 p = UV * 2.0 - 1.0;
    p.y = (p.y + p.x * mix(-0.58, 0.39, unfold)) / mix(0.22, 0.51, unfold);
    p /= mix(0.58, 0.92, unfold);
    float angle = atan(p.y, p.x + 0.00001);
    float turn = fract(angle / TAU + 0.5);
    float sector = fract(turn * 16.0 - unfold * 2.10 - TIME * 0.16);
    float radius = length(p) * cos((sector - 0.5) * TAU / 16.0);
    float aa = max(fwidth(radius), 0.005);
    float edge = min(abs(radius - 0.77), abs(radius - 0.98));
    float diagonal = abs(radius - mix(0.77, 0.98, sector));
    float wire = 1.0 - smoothstep(0.0, aa * 1.3, min(edge, diagonal));
    float glass = smoothstep(0.77 - aa, 0.77 + aa, radius)
        * (1.0 - smoothstep(0.98 - aa, 0.98 + aa, radius));
    float front = unfold * 1.16;
    float trace = smoothstep(0.0, 0.12, front - turn);
    float glint = 1.0 - smoothstep(0.0, 0.12, abs(front - turn));
    float facet = smoothstep(-aa, aa, radius - mix(0.77, 0.98, sector));
    float light = 0.5 + 0.5 * cos(turn * TAU * 3.0 - unfold * 4.0);
    vec3 tint = mix(accent.rgb * 0.31, mix(accent.rgb, vec3(1.0), 0.48), facet * light);
    float rim = 1.0 - smoothstep(aa, 3.0 * aa, edge);
    float opacity = max(max(glass * (0.28 + light * 0.18), rim * 0.65), wire * 0.9);
    // Let the rear arc slip behind the middle of the illustration.
    float rear = 1.0 - smoothstep(-0.45, 0.15, p.y);
    float overlap = 1.0 - smoothstep(0.28, 0.68, abs(p.x));
    opacity *= 1.0 - rear * overlap;
    COLOR = vec4(mix(tint, vec3(1.0), max(wire, glint * 0.70)), opacity * trace * COLOR.a);
}
