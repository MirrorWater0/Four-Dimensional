shader_type canvas_item;
render_mode unshaded;

uniform vec4 shield_color : source_color = vec4(0.22, 0.95, 0.65, 1.0);
uniform vec4 rim_color : source_color = vec4(0.78, 1.0, 0.94, 1.0);
uniform vec2 canvas_size = vec2(300.0, 400.0);
uniform float presence : hint_range(0.0, 1.0) = 1.0;
uniform bool front_layer = true;
uniform float phase = 0.0;
uniform float panel_arc : hint_range(0.4, 1.8) = 1.08;
uniform float panel_height : hint_range(0.1, 0.7) = 0.46;
uniform float panel_thickness : hint_range(0.0, 12.0, 0.25) = 7.0;
uniform float impact_progress : hint_range(0.0, 1.0) = 1.0;
uniform vec2 impact_direction = vec2(1.0, 0.0);

float line(float d, float width) {
    return 1.0 - smoothstep(width, width + max(fwidth(d), 0.65), abs(d));
}

float hex_border(vec2 p) {
    vec2 cell = vec2(1.0, 1.7320508);
    vec2 a = mod(p, cell) - cell * 0.5;
    vec2 b = mod(p - cell * 0.5, cell) - cell * 0.5;
    vec2 q = abs(dot(a, a) < dot(b, b) ? a : b);
    return abs(max(dot(q, vec2(0.5, 0.8660254)), q.x) - 0.5);
}

// Use the same angular span and bevel coordinates on both faces of the glass.
vec3 panel_position(vec2 p, vec2 radius, float arc_scale) {
    float x = clamp(p.x / radius.x, -0.9999, 0.9999);
    float depth = sqrt(1.0 - x * x) * (front_layer ? 1.0 : -1.0);
    float sector = TAU / 3.0;
    float angle = mod(atan(depth, x) - phase - 0.4 + sector * 0.5, sector) - sector * 0.5;
    return vec3(angle * arc_scale, p.y - depth * radius.y, depth);
}

float panel_distance(vec2 q, float bevel) {
    return max(max(q.x, q.y), (q.x + q.y + bevel) * 0.7071068);
}

void fragment() {
    float unfold = smoothstep(0.0, 1.0, presence);
    vec2 p = (UV - vec2(0.5, 0.58)) * canvas_size;
    vec2 radius = canvas_size * vec2(0.42, 0.085) * mix(0.88, 1.0, unfold);
    float orbit_x = p.x / radius.x;
    float side_mask = 1.0 - smoothstep(0.982, 1.0, abs(orbit_x));
    vec3 outer = panel_position(p, radius, radius.x);
    vec2 panel = outer.xy;
    float depth = outer.z;
    vec2 half_size = 0.5 * vec2(panel_arc * radius.x, panel_height * canvas_size.y);
    vec2 q = abs(panel) - half_size;
    float bevel = min(11.0, half_size.y * 0.16);
    float d = panel_distance(q, bevel);
    float aa = max(fwidth(d), 0.65);
    float inside = 1.0 - smoothstep(-aa, aa, d);

    // The exposed cross section widens as the panel turns edge-on.
    vec2 inner_radius = radius * (1.0 - panel_thickness / radius.x);
    vec2 inner_panel = panel_position(p, inner_radius, radius.x).xy;
    float inner_d = panel_distance(abs(inner_panel) - half_size, bevel);
    float inner_aa = max(fwidth(inner_d), 0.65);
    float tangent = abs(p.x) - inner_radius.x;
    float inner_mask = 1.0 - smoothstep(-1.0, 1.0, tangent);
    float inner_face = (1.0 - smoothstep(-inner_aa, inner_aa, inner_d)) * inner_mask;
    float wall = abs(inside - inner_face);
    float lip = line(inner_d, 0.32) * inner_mask + line(tangent, 0.35) * inner_face;
    float top_light = smoothstep(0.65, 0.98, -panel.y / half_size.y);

    // Keep the glass clear over the artwork and concentrate the light on the bevels.
    float corner = smoothstep(-46.0, -14.0, q.x + q.y);
    float glint = 1.0 - smoothstep(0.0, 0.32, abs(orbit_x + panel.y * 0.002 - 0.36));
    float rim = line(d, 0.72 + 0.58 * corner);
    float trim = lip * smoothstep(0.0, 3.0, panel_thickness);
    float glow = exp(-abs(d) * 0.24);
    float grid = line(hex_border(panel / 23.0) * 23.0, 0.38) * inside;
    float alpha = inside * (0.021 + 0.023 * glint) + grid * (0.023 + 0.05 * glow);
    alpha += rim * (0.47 + 0.31 * corner + 0.16 * glint) + trim * 0.28;
    alpha += wall * (0.48 + 0.14 * top_light);
    alpha += glow * (0.085 + 0.09 * corner + 0.075 * glint);
    float highlight = rim * (0.29 + 0.46 * corner + 0.25 * glint) + trim * 0.35;
    highlight += wall * top_light * 0.38;
    alpha *= 0.77 + depth * 0.23;

    if (impact_progress < 1.0) {
        // At +/-30 degrees one of the two passes covers the incoming side even at a gap.
        vec2 contact = vec2(0.8660254 * radius.x, 0.65 * half_size.y) * impact_direction;
        float dist = length(vec2(p.x, panel.y) - contact);
        float t = impact_progress;
        float wave = dist - 1.65 * radius.x * t * (2.0 - t);
        float band = exp(-abs(wave) * 0.042);
        float flash = exp(-dist * 0.029 - t * 5.5);
        float pulse = inside * (flash + 0.28 * line(wave, 1.1) + band * 0.09);
        pulse += band * (grid * 0.65 + glow * 0.42 + wall * 0.45);
        pulse *= 1.0 - smoothstep(0.08, 0.95, t);
        alpha += pulse;
        highlight += pulse * 1.25;
    }
    vec3 glass = shield_color.rgb * mix(vec3(1.0), vec3(0.32, 0.58, 0.79), wall * (1.0 - top_light));
    vec3 color = mix(glass, rim_color.rgb, clamp(highlight, 0.0, 1.0));
    COLOR *= vec4(color, min(alpha, 0.96) * unfold * side_mask * shield_color.a);
}
