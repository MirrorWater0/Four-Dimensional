shader_type canvas_item;

// Reveal the central slice of the wide selection art without stretching the face.
varying vec4 tint;
void vertex() { tint = COLOR; }

void fragment() {
    vec2 uv = vec2((UV.x - 0.5) * (640.0 / (782.0 * 1.5)) + 0.5, UV.y);
    uv.y += 0.0028 * sin(TIME * 1.35) * (1.0 - uv.y);
    vec4 ink = texture(TEXTURE, uv);
    float mask = smoothstep(0.0, 0.31, UV.x + 0.06 * (0.46 - UV.y)) * (1.0 - smoothstep(0.71, 1.0, UV.x));
    mask *= 1.0 - smoothstep(0.52, 1.0, UV.y);
    float light = dot(ink.rgb, vec3(0.299, 0.587, 0.114));
    COLOR = vec4(mix(vec3(light), ink.rgb, 0.83), ink.a * mask) * tint;
}
