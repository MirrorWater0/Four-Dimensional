shader_type canvas_item;
render_mode unshaded;

uniform float center = 0.5;
uniform float emphasis = 0.0;
uniform float reveal = 1.0;
uniform vec4 tint : source_color = vec4(0.84, 0.91, 0.97, 1.0);

// One continuous filament in stage space. A travelling highlight settles at the focused column.
void fragment() {
    float x = UV.x;
    float t = TIME * 0.24;
    float dx = x - center;
    float near_focus = exp(-dx * dx * 57.0) * emphasis;
    float phase = x * TAU - t;
    float path = 0.51 + 0.16 * sin(phase) + 0.12 * sin(x * 3.8 + t * 0.71) + near_focus * 0.17;
    float y = UV.y - path;
    float split = 0.085 * sin(phase + 1.4) + 0.042 * sin(2.7 * phase + t);
    float pixel = max(fwidth(y), 0.001);
    float primary = 1.0 - smoothstep(0.0, pixel * 1.22, abs(y));
    float echo = 1.0 - smoothstep(0.0, pixel, abs(y - split));
    float head = fract(TIME * 0.067) * 1.26 - 0.13;
    float trail = exp(-abs(head - x) * 34.0) * (1.0 - emphasis);
    float light = 0.18 + 0.58 * near_focus + 0.6 * trail;
    float silk = exp(-abs(y) * 28.0) * (0.027 + 0.075 * near_focus);
    float alpha = primary * light + echo * (0.06 + near_focus * 0.12) + silk;
    alpha *= smoothstep(0.0, 0.14, min(x, 1.0 - x));
    alpha *= 1.0 - smoothstep(reveal * 0.62 - 0.11, reveal * 0.62, abs(x - 0.5));
    COLOR *= vec4(mix(vec3(0.82, 0.90, 0.94), tint.rgb, near_focus), alpha);
}
