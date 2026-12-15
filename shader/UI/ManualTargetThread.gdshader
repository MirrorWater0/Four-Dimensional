shader_type canvas_item;
render_mode unshaded;

uniform vec4 fill_color : source_color = vec4(0.64, 0.89, 1.0, 1.0);
uniform vec4 gold : source_color = vec4(1.0, 0.86, 0.61, 1.0);
uniform float path_length = 320.0;
uniform float head_length = 39.0;
uniform float reveal = 1.0;
uniform bool locked = false;

void fragment() {
    // The 40px strip includes the entire soft halo. Only its central thread is opaque.
    float x = UV.x * path_length;
    float y = abs(UV.y - 0.5) * 40.0;
    float shaft = max(path_length - head_length, 1.0);
    float to_head = shaft - x;
    float progress = clamp(x / shaft, 0.0, 1.0);
    float aa = max(0.55, fwidth(UV.y) * 20.0);
    float fade = smoothstep(4.0, 11.0, x) * smoothstep(-0.28 * head_length, 1.0, to_head);
    // Widen along the visible arc, keeping the socket fine even on short casts.
    float width = mix(1.0, locked ? 6.2 : 5.0, progress);
    float core = 1.0 - smoothstep(width - aa, width + aa, y);
    float edge = 1.0 - smoothstep(width + 0.1, width + 1.9, y);
    float halo = exp(-y * y * 0.013) * (locked ? 0.5 : 0.34);

    // Paired hairlines open out near the crystal, then converge at the base of the tip.
    float span = min(shaft, 150.0);
    float wing = sin(3.141593 * clamp(to_head / span, 0.0, 1.0));
    float filigree = (1.0 - smoothstep(0.0, aa + 0.6, abs(y - width - 1.0 - wing * 4.0))) * wing;

    // Positive UV.x runs from card to target. The point leads both swept wings.
    float dx = mod(x - TIME * 160.0 + 48.0, 96.0) - 48.0;
    float envelope = smoothstep(9.0, 24.0, x) * smoothstep(0.0, 16.0, to_head);
    float v = dx + 1.35 * y;
    float reach = width + 4.8;
    float chevron = max(abs(v + 3.0) - 3.0, y - reach);
    float mark = (1.0 - smoothstep(-aa, aa, chevron)) * envelope;
    float rim = (1.0 - smoothstep(0.8 - aa, 0.8 + aa, chevron)) * envelope;
    float wake = smoothstep(-41.0, -6.0, v) * (1.0 - smoothstep(-5.0, 0.0, v));
    wake *= (1.0 - smoothstep(0.0, reach, y)) * envelope;

    vec3 light = fill_color.rgb;
    vec3 color = mix(light, vec3(0.025, 0.08, 0.14), edge * 0.88);
    color = mix(color, light, filigree);
    float ridge = 1.0 - smoothstep(0.0, width, y);
    color = mix(color, mix(light * 0.78, vec3(1.0), 0.68 * ridge), core);
    color = mix(color, gold.rgb, wake * 0.88);
    color = mix(color, vec3(0.12, 0.10, 0.08), rim * 0.85);
    color = mix(color, mix(gold.rgb, vec3(1.0), smoothstep(-3.0, 0.0, v)), mark);
    float alpha = max(max(core, edge * 0.64), max(halo, filigree * 0.9));
    COLOR = vec4(color, max(alpha, rim) * fade * reveal * fill_color.a);
}
