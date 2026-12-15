shader_type canvas_item;
render_mode unshaded;

uniform vec4 accent : source_color = vec4(0.64, 0.85, 0.9, 1.0);
uniform float bearing = 0.0;

float stroke(float distance_px, float aa) {
    return 1.0 - smoothstep(0.0, aa, abs(distance_px));
}

// Fold the four compass points onto the same two segments.
float compass(vec2 p, float span) {
    vec2 q = abs(p);
    q = vec2(max(q.x, q.y), min(q.x, q.y));
    vec2 end = vec2(span, 0.0);
    vec2 edge = vec2(span * 0.17) - end;
    return length(q - end - edge * clamp(dot(q - end, edge) / dot(edge, edge), 0.0, 1.0));
}

void fragment() {
    vec2 p = (UV - 0.5) * vec2(680.0, 360.0);
    float aa = max(1.1, fwidth(p.x));
    float phase = TIME * 0.17 + bearing * TAU;
    float r = length(p);
    float angle = atan(p.y, p.x + 0.0001);
    float sweep = smoothstep(0.45, 1.0, cos(angle * 2.0 - phase));
    float ticks = abs(fract((angle - phase * 0.08) * (96.0 / TAU) + 0.5) - 0.5);
    float ink = stroke(r - 122.0, aa) * (0.12 + 0.29 * sweep);
    ink += stroke(ticks * (TAU * 115.0 / 96.0), aa) * (1.0 - smoothstep(1.6, 3.0, abs(r - 115.0))) * (0.12 + 0.42 * sweep);
    ink += stroke(r - 90.0, aa) * 0.22 * smoothstep(0.1, 0.6, abs(sin(2.0 * angle)));

    // Project one inclined flight path, keeping the center open for the star.
    vec2 q = mat2(vec2(0.966, 0.259), vec2(-0.259, 0.966)) * p;
    vec2 radii = vec2(293.0, 53.0);
    float orbit = length(q / radii);
    float orbit_aa = max(0.001, fwidth(orbit));
    vec2 marker = q - radii * vec2(cos(phase), sin(phase));
    float trail = 1.0 - smoothstep(0.0, 115.0, length(marker));
    ink += stroke(orbit - 1.0, orbit_aa) * (0.24 + trail * 0.43);
    ink += stroke(p.y, aa) * smoothstep(140.0, 196.0, abs(p.x)) * (1.0 - smoothstep(215.0, 326.0, abs(p.x))) * 0.2;
    ink += stroke(compass(vec2(abs(p.x) - 228.0, p.y), 7.0), aa) * 0.48;

    float pulse = 0.5 + 0.5 * sin(TIME * 1.45 + bearing * TAU);
    float star = compass(p, 72.0 + 3.0 * pulse);
    ink += stroke(star, aa * 1.35) * (0.66 + 0.15 * pulse) + 0.12 * exp(-star * 0.21);
    ink += stroke(compass(q, 37.0), aa) * 0.36;
    float gold = stroke((abs(marker.x) + abs(marker.y) - 7.0) * 0.7071, aa * 1.3);
    gold += 1.0 - smoothstep(0.0, aa, compass(p, 19.0));
    gold += 0.8 * (1.0 - smoothstep(3.0, 3.0 + aa, abs(p.x) + abs(p.y)));
    COLOR *= vec4(mix(accent.rgb, vec3(1.0, 0.84, 0.57), clamp(gold, 0.0, 1.0)), min(ink + gold, 1.0));
}
