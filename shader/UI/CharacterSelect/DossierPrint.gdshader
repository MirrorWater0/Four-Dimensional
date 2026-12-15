shader_type canvas_item;
render_mode unshaded;

uniform vec4 accent : source_color = vec4(0.76, 0.84, 1.0, 1.0);
uniform vec2 drift = vec2(0.0);
uniform float reveal : hint_range(0.0, 1.0) = 1.0;

// Backlight and a pair of very thin light paths live entirely behind the portrait.
void fragment() {
    vec2 p = (UV - vec2(0.5, 0.46)) * vec2(1.50, 1.0) + drift * 0.022;
    float t = TIME * 0.34;
    float field = exp(-dot(p, p) * 5.5) * (0.44 + 0.04 * sin(t));
    float veil = exp(-abs(p.x + 0.24 * p.y - 0.08 * sin(t)) * 4.0);
    float pulse = sin(reveal * PI);
    float glow = 0.0;
    float glint = 0.0;
    for (int i = 0; i < 3; i++) {
        float layer = float(i);
        float line = 0.05 + 0.15 * sin(4.9 * p.x + 0.42 * sin(t + layer) + layer * 0.66)
            - 0.55 * p.x + layer * 0.044 + pulse * (layer - 1.0) * 0.036;
        float d = abs(p.y - line);
        float core = 1.0 - smoothstep(0.0, max(fwidth(d), 0.0014) * 1.35, d);
        float light = pow(max(0.0, cos(6.1 * p.x - t * 1.65 + layer * 2.1)), 12.0);
        glow += (0.075 + light * 0.22) * exp(-d * 44.0) + core * (0.28 - layer * 0.085);
        glint += light * (0.56 * core + 0.34 * exp(-d * 190.0));
    }
    float fade = smoothstep(0.0, 0.24, min(UV.x, 1.0 - UV.x))
        * smoothstep(0.0, 0.18, min(UV.y, 1.0 - UV.y));
    float strength = field + veil * (0.09 + 0.16 * pulse) + glow + glint;
    fade *= 1.0 - smoothstep(0.26, 0.37, abs(UV.x - 0.5));
    vec3 tint = mix(accent.rgb, vec3(1.0), clamp(glint + glow * 0.75, 0.0, 1.0));
    COLOR *= vec4(tint, clamp(strength * fade, 0.0, 1.0));
}
