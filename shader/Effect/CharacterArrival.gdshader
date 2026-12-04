shader_type canvas_item;
render_mode unshaded, blend_add;

uniform float phase : hint_range(0.0, 1.0) = 0.0;
uniform vec4 ink : source_color = vec4(0.52, 0.78, 1.0, 1.0);
uniform float facing = 1.0;
uniform vec2 vertical_span = vec2(5.0, 0.06);
uniform bool impact_layer = false;

// t = 0.32 is touchdown, also used by the body reveal.
const float HIT = 0.32;

float stroke(float d, float half_width) {
    return 1.0 - smoothstep(half_width, half_width + max(fwidth(d), 0.002), abs(d));
}

float hash_cell(float n) {
    return fract(sin(n * 71.13 + 9.91) * 43758.5453);
}

vec2 delivery_beam(vec2 p, float t) {
    // A pointed bolt with a luminous wake, not a column that simply fades in.
    float flight = clamp(t / HIT, 0.0, 1.0);
    float head = vertical_span.x * (1.0 - flight * flight);
    float wake = p.y - head;
    float launch = smoothstep(-0.025, 0.055, wake) * exp(-max(wake, 0.0) * 0.85)
        * (1.0 - smoothstep(HIT, HIT + 0.07, t));
    float x = abs(p.x);
    float bolt_width = mix(0.025, 0.26, smoothstep(0.0, 0.48, wake));
    float bolt = launch * exp(-x / bolt_width);

    // The return stroke climbs from the contact point, blooms, then pinches shut.
    float age = max(0.0, t - HIT);
    float climb = (1.0 - smoothstep(age * 39.0, age * 39.0 + 0.16, p.y))
        * smoothstep(0.0, 0.022, age) * (1.0 - smoothstep(0.12, 0.52, age));
    float radius = (0.05 + 0.44 * (1.0 - smoothstep(0.045, 0.40, age)))
        * (0.76 + 0.24 * exp(-max(p.y, 0.0) * 2.6));
    float core = 1.0 - smoothstep(radius * 0.28, radius, x);
    float sheath = exp(-x / (radius + 0.08));
    float rail = stroke(x - radius * (1.18 + 0.08 * sin(p.y * 8.0 - age * 48.0)), 0.012);
    float ground = smoothstep(-0.052, 0.012, p.y);
    return ground * vec2(bolt * 1.7 + climb * (core + sheath * 0.7 + rail * 0.48),
        bolt + climb * core);
}

vec2 ground_burst(vec2 p, float t) {
    vec2 floor_p = vec2(p.x, p.y * 4.9);
    float dist = length(floor_p);
    float lock = smoothstep(0.0, 0.08, t) * (1.0 - smoothstep(0.26, HIT, t));
    float marker = stroke(dist - mix(0.37, 0.055, smoothstep(0.04, HIT, t)), 0.009) * lock;
    float age = max(0.0, t - HIT);
    float travel = 1.0 - exp(-age * 7.0);
    float blast = smoothstep(0.0, 0.016, age) * (1.0 - smoothstep(0.18, 0.66, age));
    float edge = dist - (0.06 + 0.89 * travel);
    float pressure = stroke(edge, mix(0.046, 0.008, travel)) + 0.48 * exp(-abs(edge) * 23.0);
    float echo = stroke(dist - (0.04 + 0.73 * travel * travel), 0.012);
    float flash = (1.0 - smoothstep(0.025, 0.15, age)) * exp(-abs(p.y) * 45.0 - abs(p.x) * 3.2);

    // One tapered lance per angular sector; its tail detaches and breaks into an ember.
    vec2 air = vec2(p.x * facing, p.y * 1.52);
    float angle = atan(max(air.y, 0.0001), air.x);
    float sector = PI / 13.0;
    float cell = floor(angle / sector);
    float seed = hash_cell(cell);
    float heading = (cell + mix(0.2, 0.8, seed)) * sector;
    vec2 dir = vec2(cos(heading), sin(heading));
    float along = dot(air, dir);
    float across = abs(dot(air, vec2(-dir.y, dir.x)));
    float tip = mix(0.43, 0.94, seed) * travel;
    float tail = tip * smoothstep(0.035, 0.31, age);
    float u = clamp((along - tail) / max(tip - tail, 0.001), 0.0, 1.0);
    float lance = stroke(across, mix(0.027, 0.002, u)) * smoothstep(tail - 0.012, tail + 0.008, along)
        * (1.0 - smoothstep(tip - 0.01, tip + 0.01, along));
    float ember = exp(-length(vec2((along - tip) * 47.0, across * 105.0)));
    float ejecta = (lance + ember) * smoothstep(0.002, 0.028, p.y)
        * (1.0 - smoothstep(0.20 + seed * 0.16, 0.61, age));
    return vec2(marker * 0.7 + blast * (pressure + echo * 0.53 + flash * 1.8 + ejecta),
        blast * (flash + pressure * 0.58 + ejecta * 0.8));
}

void fragment() {
    vec2 p = vec2(UV.x * 2.0 - 1.0, vertical_span.x - UV.y * (vertical_span.x + vertical_span.y));
    vec2 light;
    if (impact_layer) {
        light = ground_burst(p, phase);
    } else {
        light = delivery_beam(p, phase);
    }
    float bounds = (1.0 - smoothstep(0.94, 1.0, abs(p.x))) * smoothstep(0.0, 0.025, UV.y)
        * (1.0 - smoothstep(0.96, 1.0, UV.y));
    COLOR = vec4(mix(ink.rgb, vec3(1.0, 0.99, 0.96), clamp(light.y, 0.0, 1.0)),
        COLOR.a * bounds * clamp(light.x, 0.0, 1.0));
}
