shader_type canvas_item;
render_mode unshaded;

uniform vec4 fill_color : source_color = vec4(0.64, 0.89, 1.0, 1.0);
uniform vec4 gold : source_color = vec4(1.0, 0.86, 0.61, 1.0);

void fragment() {
    vec2 p = abs((UV - 0.5) * vec2(56.0, 48.0));
    float d = p.x + p.y * 0.78;
    float aa = max(0.6, fwidth(d) * 0.5);
    float border = 1.0 - smoothstep(0.55 - aa, 0.55 + aa, abs(d - 8.0));
    float panel = 1.0 - smoothstep(8.0 - aa, 8.0 + aa, d);
    float gem = 1.0 - smoothstep(4.0 - aa, 4.0 + aa, d);
    float ticks = (1.0 - smoothstep(0.0, 1.25, p.y)) * smoothstep(9.0, 11.0, p.x) * (1.0 - smoothstep(12.0, 25.0, p.x));
    float glow = exp(-dot(p, p) * 0.009) * (0.48 + 0.08 * sin(TIME * 4.0));
    vec3 color = mix(fill_color.rgb, vec3(0.045, 0.09, 0.16), panel);
    color = mix(color, gold.rgb, max(border, ticks));
    color = mix(color, mix(fill_color.rgb, vec3(1.0), 0.5), gem);
    COLOR = vec4(color, max(max(glow, panel), max(border, ticks)) * COLOR.a);
}
