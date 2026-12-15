shader_type canvas_item;
render_mode unshaded;

uniform float animation_speed : hint_range(0.0, 2.0) = 1.0;
uniform float phase_offset = 0.0;
uniform vec4 line_color : source_color = vec4(0.87, 0.93, 1.0, 1.0);
uniform vec4 star_color : source_color = vec4(1.0, 0.84, 0.57, 1.0);
uniform float core_radius : hint_range(0.42, 0.6) = 0.535;
uniform float orbit_radius : hint_range(0.75, 0.92) = 0.9;
uniform float orbit_tilt : hint_range(0.35, 0.60) = 0.46;
uniform float line_width : hint_range(0.001, 0.015) = 0.006;
uniform float orbit_opacity : hint_range(0.0, 1.0) = 0.58;
uniform float rotation_speed = 1.4;
uniform float precession_speed = 0.48;
uniform float energy_activity = 1.0;
uniform float energy = 4.0;
uniform float previous_energy = 4.0;
uniform float change_pulse : hint_range(-1.0, 1.0) = 0.0;

float stroke(float d, float width, float aa) {
    // Integrate both edges: a subpixel line should fade, not snap to full opacity.
    float filter_radius = aa * 0.82;
    vec2 edges = smoothstep(vec2(-filter_radius), vec2(filter_radius), vec2(d + width, d - width));
    return edges.x - edges.y;
}

// Fold the polar angle into one sector. The cost stays constant at high energy.
float constellation(float r, float angle, float radius, float points, float aa) {
    if (points < 0.5) return 0.0;
    float step_angle = TAU / min(points, 24.0);
    float sector = mod(angle + 0.5 * step_angle, step_angle) - 0.5 * step_angle;
    vec2 v = r * vec2(cos(sector), sin(sector));
    float diamond = abs(v.x - radius) * 0.66 + abs(v.y);
    float tip = stroke(diamond, 0.039, aa * 1.2);
    float gap = smoothstep(0.05, 0.08, diamond);
    // Each primary arc swells between the fine ends at its two vertices.
    float arch = 0.5 - 0.5 * cos(TAU * sector / step_angle);
    float arc_width = line_width * mix(1.05, 1.95, arch);
    float arc = stroke(r - radius, arc_width, aa) * gap;
    float edge = 0.0;
    if (points >= 3.0 && points <= 8.0) {
        float half_step = step_angle * 0.5;
        float d = r * cos(half_step - abs(sector)) - radius * cos(half_step);
        edge = stroke(d, line_width * 0.86, aa) * gap * smoothstep(0.24, 0.29, r);
    }
    return max(tip, max(arc * 0.82, edge * 0.50));
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float aa = max(length(dFdx(p)), length(dFdy(p)));
    float r = length(p);
    float angle = atan(p.x, -p.y + 0.00001);
    float t = TIME * animation_speed + phase_offset;
    float remaining = abs(change_pulse);
    float progress = 1.0 - remaining;
    float gain = step(0.0, change_pulse);
    float burst = sin(progress * PI);
    float turn = angle - 0.18 * t;
    float radius = core_radius + change_pulse * remaining * 0.15;
    float ink = constellation(r, turn, radius, energy, aa) * smoothstep(0.0, 0.34, progress);
    if (remaining > 0.0) {
        // Spent vertices disperse; gained vertices converge from the outer track.
        float wave = core_radius + 0.34 * mix(progress, remaining, gain);
        float echo = constellation(r, turn, core_radius + (wave - core_radius) * (1.0 - gain), previous_energy, aa);
        ink = max(ink, echo * remaining * remaining);
        ink = max(ink, stroke(r - wave, line_width, aa) * burst * 0.72);
    }

    // Broken counter-rotating scale, with a longer division every quarter turn.
    float tick_angle = angle + t * 0.12;
    float ticks = abs(fract(tick_angle * 32.0 / TAU + 0.5) - 0.5) * TAU / 32.0;
    float major = step(0.95, cos(4.0 * tick_angle));
    float marks = stroke(ticks * r, line_width * mix(0.80, 1.55, major), aa)
        * stroke(r - core_radius - 0.092, 0.017 + major * 0.022, aa);
    ink = max(ink, marks * (0.44 + 0.42 * major));
    ink = max(ink, stroke(r - core_radius, line_width, aa) * 0.32 * (1.0 - energy_activity));

    // A single inclined orbit passes behind the dial and in front of its lower rim.
    float tilt = -0.53 + 0.23 * sin(t * precession_speed);
    vec2 axis = vec2(cos(tilt), sin(tilt));
    vec2 q = vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
    vec2 radii = orbit_radius * vec2(1.0, orbit_tilt + 0.07 * cos(t * precession_speed));
    vec2 e = q / radii;
    float d = (dot(e, e) - 1.0) / max(2.0 * length(e / radii), 0.001);
    float phase = t * rotation_speed;
    float trail = mod(phase - atan(e.y, e.x + 0.00001), TAU);
    float tail = 1.0 - smoothstep(0.0, 1.38, trail);
    float front = smoothstep(-0.85, 0.85, e.y);
    float visibility = mix(smoothstep(core_radius - 0.02, core_radius + 0.05, r), smoothstep(0.29, 0.36, r), front);
    float orbit_width = line_width * (mix(0.82, 1.65, front) + 0.78 * tail);
    float orbit = stroke(d, orbit_width, aa) * visibility;
    vec2 star = abs(q - radii * vec2(cos(phase), sin(phase)));
    float rays = min(star.x, star.y) + 0.22 * max(star.x, star.y);
    float flare = max(stroke(length(star), 0.026, aa), stroke(rays, 0.020, aa));
    float glint = max(flare, 0.38 * exp(-length(star) * 22.0)) * visibility;
    float gold = max(glint, orbit * tail);
    ink = max(ink, orbit * orbit_opacity);
    float active = mix(0.32, 1.0, max(energy_activity, remaining));
    vec3 pulse_color = mix(star_color.rgb, vec3(0.53, 0.94, 1.0), gain);
    vec3 silver = mix(line_color.rgb, pulse_color, burst * 0.85);
    vec3 color = mix(silver, star_color.rgb, smoothstep(0.0, 0.5, gold));
    COLOR = vec4(color, max(ink, gold) * active * line_color.a);
}
