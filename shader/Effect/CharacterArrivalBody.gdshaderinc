#include "res://shader/Effect/CharacterArrivalTiming.gdshaderinc"

uniform float arrival_phase : hint_range(0.0, 1.0) = 1.0;
uniform vec4 arrival_ink : source_color = vec4(0.52, 0.78, 1.0, 1.0);
uniform vec3 arrival_height_axis = vec3(0.0, -0.0004, 0.5);
varying float arrival_height;

vec4 arrival_body(vec4 body) {
    if (arrival_phase >= 0.60) { return body; }

    // Let the luminous edge clear the soles after the beam stops at ground level.
    float age = max(arrival_phase - ARRIVAL_HIT, 0.0);
    float trail = clamp(arrival_height, -0.12, 1.3) - arrival_head(arrival_phase) + age * 5.0;
    float reveal = smoothstep(-0.045, 0.035, trail);
    float edge = 1.0 - smoothstep(0.015, 0.14, abs(trail));
    float tint = (1.0 - smoothstep(0.04, 0.68, trail)) * 0.68;
    vec3 lit = mix(body.rgb, arrival_ink.rgb, tint);
    lit += arrival_ink.rgb * 0.22 * (1.0 - smoothstep(0.0, 0.28, age));
    return vec4(mix(lit, vec3(1.0, 0.99, 0.96), edge), body.a * reveal);
}
