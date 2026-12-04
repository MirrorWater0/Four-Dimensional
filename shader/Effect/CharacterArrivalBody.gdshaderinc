// Both illustration and Spine receive the same touchdown clock as the beam.
uniform float arrival_phase : hint_range(0.0, 1.0) = 1.0;
uniform vec4 arrival_ink : source_color = vec4(0.52, 0.78, 1.0, 1.0);

vec4 arrival_body(vec4 body, float height, float phase) {
    if (phase >= 0.63) { return body; }

    // Ride the last body-height of the incoming bolt, then resolve from white to ink to detail.
    float flight = clamp(phase / 0.32, 0.0, 1.0);
    float head = 5.0 * (1.0 - flight * flight);
    float reveal = smoothstep(-0.035, 0.04, clamp(height, 0.0, 1.0) - head + 0.045);
    vec3 hot = mix(arrival_ink.rgb, vec3(1.0, 0.99, 0.96), 0.89);
    vec3 afterglow = mix(hot, arrival_ink.rgb, smoothstep(0.34, 0.49, phase));
    return vec4(mix(afterglow, body.rgb, smoothstep(0.35, 0.63, phase)), body.a * reveal);
}
