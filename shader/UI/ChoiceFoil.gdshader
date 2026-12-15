shader_type canvas_item;
render_mode unshaded;

uniform float phase = 0.0;
uniform float focus = 0.0;
uniform float impact = 0.0;
uniform bool starter = false;
uniform vec4 ink : source_color = vec4(0.5);

vec4 starter_light(vec2 xy) {
    vec2 p = xy - vec2(220.0, 206.0);
    float d = length(p);
    float falloff = 1.0 - smoothstep(12.0, 204.0, d);
    float pulse = sin(PI * impact) * (1.0 - smoothstep(0.0, 52.0, abs(d - impact * 190.0)));
    float line = (1.0 - smoothstep(0.0, max(fwidth(p.y), 1.0), abs(p.y - 257.0)))
        * (1.0 - smoothstep(0.0, 16.0, abs(p.x) - 71.0 * focus)) * focus;
    return vec4(ink.rgb, falloff * (.055 + .115 * focus + .22 * pulse) + .8 * line);
}

void fragment() {
    if (starter) {
        COLOR *= starter_light(UV * vec2(440.0, 680.0));
    } else {
        vec2 p = (UV * vec2(440.0, 680.0) - vec2(220.0, 407.0)) / vec2(114.0, 12.0);
        float r = length(p);
        float turn = atan(p.y, p.x + 0.0001);
        float trace = 1.0 - smoothstep(0.0, max(fwidth(r) * 1.2, 0.018), abs(r - 0.85));
        float arc = smoothstep(-0.24, 0.38, cos(turn + phase + TIME * 0.29));
        float pulse = exp(-12.0 * abs(r - impact * 1.44)) * sin(PI * impact);
        float shade = exp(-3.8 * r * r) * (0.06 + 0.16 * focus);
        float alpha = shade + trace * arc * (0.17 + 0.52 * focus) + pulse * 0.52;
        COLOR *= vec4(mix(vec3(0.68, 0.71, 0.74), ink.rgb, 0.38 + 0.58 * focus), clamp(alpha, 0.0, 1.0));
    }
}
