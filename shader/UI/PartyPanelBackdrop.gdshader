shader_type canvas_item;
render_mode unshaded;

// Distances are in design pixels. Fade the drafting marks before the reading area.
float hairline(float distance_px, float aa) {
    return 1.0 - smoothstep(0.0, aa, abs(distance_px));
}

float diamond(vec2 p, float size, float aa) {
    return hairline((abs(p.x) + abs(p.y) - size) * 0.7071, aa);
}

vec3 dial(vec2 p, float radius, float angle, float aa) {
    float d = length(p) - radius;
    vec2 marker = p - radius * vec2(sin(angle), cos(angle));
    float light = 1.0 - smoothstep(0.0, 150.0, length(marker));
    float lines = hairline(d, aa) * (0.15 + 0.24 * light);
    lines += hairline(d - 15.0, aa) * 0.065 + hairline(d + 94.0, aa) * 0.085;

    // Short, evenly spaced ticks along a small section of the inner rim.
    float arc = (atan(p.x, p.y) - angle) * radius;
    float tick = hairline(mod(arc + 6.0, 12.0) - 6.0, aa);
    lines += tick * (1.0 - smoothstep(2.0, 2.0 + aa, abs(d + 9.0))) * light * 0.22;
    float wash = 0.055 * (1.0 - smoothstep(0.0, 180.0, abs(d + 94.0)));
    float accent = diamond(marker, 8.0, aa) * 0.5 + diamond(marker, 2.0, aa) * 0.35;
    return vec3(0.54, 0.79, 0.87) * (lines + wash) + vec3(1.0, 0.83, 0.57) * accent;
}

void fragment() {
    vec2 p = UV * vec2(1920.0, 1080.0);
    float aa = max(1.0, fwidth(p.x));
    float drift = 0.075 * sin(TIME * 0.22);
    float left = 1.0 - smoothstep(330.0, 810.0, p.x);
    float right = smoothstep(1280.0, 1900.0, p.x);
    vec3 marks = vec3(0.0);
    if (left > 0.0) {
        marks += left * dial(vec2(p.x + 108.0, 1210.0 - p.y), 592.0, 0.58 + drift, aa);
    }
    if (right > 0.0) {
        marks += right * dial(vec2(2100.0 - p.x, p.y + 200.0), 630.0, 0.57 - drift, aa);
    }
    // Keep the texture's alpha and the host's entrance/exit modulation intact.
    COLOR.rgb += marks;
}
