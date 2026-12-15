shader_type spatial;
render_mode unshaded;

uniform vec4 accent : source_color;
varying float relief;
varying vec2 loop_phase;

void vertex() {
    relief = VERTEX.z;
    // Interpolate a direction so the flowing light crosses the UV wrap without a flash.
    loop_phase = vec2(cos(TAU * UV.y), sin(TAU * UV.y));
}

void fragment() {
    // Reflect a broad moving panel and a narrow strip along the folded metal.
    vec3 n = normalize(NORMAL);
    vec3 r = reflect(-VIEW, n);
    float panel = dot(r, vec3(-0.53, 0.82, 0.21)) + 0.17 * sin(TIME * 0.55);
    float strip = dot(r, vec3(0.87, 0.34, -0.35)) + 0.12 * cos(TIME * 0.43);
    float rim = 1.0 - max(dot(n, VIEW), 0.0);
    float bevel = smoothstep(0.86, 0.96, abs(2.0 * UV.x - 1.0));
    float light = smoothstep(-0.52, 0.78, panel);
    vec3 silver = mix(vec3(0.025, 0.045, 0.066), vec3(0.45, 0.59, 0.65), light * light);
    silver += accent.rgb * (0.16 * rim + 0.12 * (1.0 - smoothstep(0.0, 0.55, abs(panel + 0.76))));
    float shine = 1.0 - smoothstep(0.0, 0.31, abs(strip - 0.32));
    silver += vec3(0.26) * shine * smoothstep(-0.8, 0.5, panel);
    silver += vec3(0.13) * (1.0 - smoothstep(0.0, 0.13, abs(panel - 0.66)));
    silver += bevel * (0.23 + 0.28 * light) + 0.14 * rim * rim;
    // Keep the underpasses in shadow as the sculpture tilts.
    float depth = mix(0.44, 1.0, smoothstep(-0.28, 0.17, relief));
    float t = TIME * 0.64;
    float wave = dot(loop_phase, vec2(cos(t), sin(t)));
    float pulse = smoothstep(0.48, 1.0, wave) + 0.55 * smoothstep(0.72, 1.0, -wave);
    float distance_to_inlay = abs(UV.x - 0.24);
    float aa = max(fwidth(UV.x), 0.002);
    float core = 1.0 - smoothstep(0.018 - aa, 0.028 + aa, distance_to_inlay);
    float spill = exp(-distance_to_inlay * 12.0);
    vec3 cyan = accent.rgb * vec3(0.42, 1.08, 1.32);
    vec3 emission = cyan * (core * 3.4 + spill * 0.52) * (0.24 + pulse);
    ALBEDO = (silver + emission) * depth;
}
