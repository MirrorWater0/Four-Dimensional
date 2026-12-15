shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

varying vec4 modulation;

void vertex() {
    modulation = COLOR;
}

void fragment() {
    // Average each sample's visible contribution, preserving the dock's glass opacity.
    vec2 step_uv = fwidth(UV) / 3.0;
    vec4 sum = vec4(0.0);
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            vec4 pixel = texture(TEXTURE, UV + vec2(float(x), float(y)) * step_uv);
            sum += vec4(pixel.rgb * pixel.a, pixel.a);
        }
    }
    COLOR = sum * (modulation.a / 9.0) * vec4(modulation.rgb, 1.0);
}
