shader_type canvas_item;
render_mode unshaded;
uniform vec2 panel_size = vec2(400.0, 200.0);
// 1.0 is the resting pane, including in the scene editor.
uniform float deploy : hint_range(0.0, 1.0) = 1.0;
uniform vec2 port_uv = vec2(0.0, 0.88);
uniform vec4 accent : source_color = vec4(0.82, 0.91, 0.98, 1.0);
void fragment() {
    vec2 p = UV * panel_size;
    vec2 far_edge = panel_size - p;
    float d = min(min(p.x, far_edge.x), min(p.y, far_edge.y));
    d = min(d, min(far_edge.x + p.y - 11.0, p.x + far_edge.y - 7.0) * 0.707);
    float border = 1.0 - smoothstep(0.6, 1.7, d);
    float x = abs(UV.x - port_uv.x);
    float dy = p.y - port_uv.y * panel_size.y;
    float pin = (1.0 - smoothstep(1.8, 3.1, x * panel_size.x)) * (1.0 - smoothstep(8.0, 12.0, abs(dy)));
    vec3 base = mix(vec3(0.072, 0.092, 0.118), vec3(0.127, 0.154, 0.178), 1.0 - UV.y);
    base += accent.rgb * (0.073 * exp(-3.0 * UV.x - 3.6 * UV.y));
    vec3 rgb = mix(base, accent.rgb, max(0.40 * border, pin));
    float opacity = 0.975;
    if (deploy < 1.0) {
        // Extend a hairline from the node, then open the sheet to both sides of its port.
        float rail = smoothstep(0.18, 0.39, deploy);
        float unfold = smoothstep(0.24, 0.53, deploy - 0.10 * x);
        float reach = dy < 0.0 ? port_uv.y * panel_size.y : (1.0 - port_uv.y) * panel_size.y;
        float lip = mix(1.0, reach + 2.0, unfold) - abs(dy);
        float edge = 1.0 - smoothstep(0.0, 2.4, abs(lip));
        float gleam = 1.0 - smoothstep(0.0, 0.17, abs(x - (deploy - 0.33) * 1.8));
        rgb += accent.rgb * (edge * 0.56 + gleam * (0.06 + border * 0.5)) * (1.0 - smoothstep(0.68, 1.0, deploy));
        opacity *= smoothstep(-0.8, 0.8, lip) * smoothstep(-0.6, 0.6, (rail - x) * panel_size.x);
    }
    COLOR *= vec4(rgb, opacity * smoothstep(-0.6, 0.6, d));
}
