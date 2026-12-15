shader_type canvas_item;
render_mode unshaded, blend_add;
#include "res://shader/Effect/CharacterArrivalTiming.gdshaderinc"

uniform float phase : hint_range(0.0, 1.0) = 0.0;
uniform vec4 ink : source_color = vec4(0.52, 0.78, 1.0, 1.0);
uniform float facing = 1.0;
uniform vec2 vertical_span = vec2(5.0, 0.06);
uniform bool impact_layer = false;
uniform float slot_seed = 0.0;

float stroke(float d, float half_width) {
    return 1.0 - smoothstep(half_width, half_width + max(fwidth(d), 0.002), abs(d));
}

float hash_cell(float n) {
    return fract(sin(n * 71.13 + 9.91) * 43758.5453);
}

vec2 delivery_beam(vec2 p, float t) {
    // A pointed bolt with a luminous wake, not a column that simply fades in.
    float wake = p.y - arrival_head(t);
    float age = max(0.0, t - ARRIVAL_HIT);
    float launch = smoothstep(-0.03, 0.035, wake) * exp(-max(wake, 0.0) * 1.25)
        * (1.0 - smoothstep(0.0, 0.075, age));
    float x = abs(p.x);
    float bolt_width = mix(0.035, 0.29, smoothstep(0.0, 0.48, wake));
    float bolt = launch * (exp(-x / bolt_width) + 0.65 * stroke(x, 0.018));
    float flare = exp(-abs(wake) * 32.0 - x * 3.6) * (1.0 - smoothstep(0.0, 0.065, age));

    // The return stroke climbs from the contact point, blooms, then pinches shut.
    float climb = (1.0 - smoothstep(age * 22.0, age * 22.0 + 0.18, p.y))
        * smoothstep(0.0, 0.026, age) * (1.0 - smoothstep(0.08, 0.43, age))
        * exp(-max(p.y, 0.0) * 0.93);
    float radius = (0.06 + 0.56 * (1.0 - smoothstep(0.045, 0.37, age)))
        * (0.62 + 0.38 * exp(-max(p.y, 0.0) * 2.6));
    float core = 1.0 - smoothstep(radius * 0.28, radius, x);
    float sheath = exp(-x / (radius + 0.08));
    float rail = stroke(x - radius * (1.18 + 0.08 * sin(p.y * 8.0 - age * 48.0)), 0.012);
    float ground = smoothstep(-0.052, 0.012, p.y);
    return ground * vec2(bolt * 1.3 + flare + climb * (core * 0.52 + sheath * 0.55 + rail * 0.66),
        bolt + flare + climb * core * 0.55);
}

vec2 ground_burst(vec2 p, float t) {
    vec2 floor_p = vec2(p.x, p.y * 4.9);
    float dist = length(floor_p);
    if (t < ARRIVAL_HIT) {
        float focus = smoothstep(0.0, ARRIVAL_HIT, t);
        float edge = dist - mix(0.5, 0.04, focus);
        float marker = stroke(edge, 0.008) + 0.28 * exp(-abs(edge) * 19.0);
        float lock = smoothstep(0.0, 0.075, t) * (1.0 - smoothstep(0.27, ARRIVAL_HIT, t));
        return vec2(marker * lock * 0.76, focus * 0.36);
    }
    float age = t - ARRIVAL_HIT;
    float travel = 1.0 - exp(-age * 7.0);
    float blast = smoothstep(0.0, 0.016, age) * (1.0 - smoothstep(0.18, 0.66, age));
    float edge = dist - (0.06 + 0.89 * travel);
    float pressure = stroke(edge, mix(0.046, 0.008, travel)) + 0.48 * exp(-abs(edge) * 23.0);
    float echo = stroke(dist - (0.04 + 0.73 * travel * travel), 0.009);
    float near_side = 1.0 - smoothstep(-0.04, 0.055, p.y);
    float ring = (pressure + echo * 0.48) * mix(0.32, 1.0, near_side);
    float flash = (1.0 - smoothstep(0.025, 0.15, age)) * exp(-abs(p.y) * 45.0 - abs(p.x) * 3.2);

    // One tapered lance per angular sector; its tail detaches and breaks into an ember.
    vec2 air = vec2(p.x * facing, p.y * 1.52);
    float angle = atan(max(air.y, 0.0001), air.x);
    float sector = PI / 13.0;
    float cell = floor(angle / sector);
    float seed = hash_cell(cell + slot_seed * 13.0);
    float heading = (cell + mix(0.2, 0.8, seed)) * sector;
    vec2 dir = vec2(cos(heading), sin(heading));
    float along = dot(air, dir);
    float across = abs(dot(air, vec2(-dir.y, dir.x)));
    float tip = mix(0.52, 0.94, seed) * travel;
    float tail = tip * smoothstep(0.025, 0.24, age);
    float u = clamp((along - tail) / max(tip - tail, 0.001), 0.0, 1.0);
    float lance = stroke(across, mix(0.019, 0.002, u)) * smoothstep(tail - 0.012, tail + 0.008, along)
        * (1.0 - smoothstep(tip - 0.01, tip + 0.01, along)) * (1.0 - smoothstep(0.15, 0.24, age));
    float shard = abs(along - tip) * 24.0 + across * 68.0;
    float ember = (1.0 - smoothstep(0.45, 1.2, shard)) + 0.55 * exp(-shard);
    float ejecta = (lance + ember) * smoothstep(0.002, 0.028, p.y)
        * mix(0.18, 1.0, smoothstep(0.06, 0.35, abs(p.x)))
        * (1.0 - smoothstep(0.20 + seed * 0.16, 0.61, age));
    return blast * vec2(ring + flash * 1.65 + ejecta, flash + ring * 0.48 + ejecta * 0.76);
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
        * smoothstep(0.0, 0.025, p.y + vertical_span.y);
    COLOR = vec4(mix(ink.rgb, vec3(1.0, 0.99, 0.96), clamp(light.y, 0.0, 1.0)),
        COLOR.a * bounds * clamp(light.x, 0.0, 1.0));
}
