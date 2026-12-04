shader_type canvas_item;
// Silver print with two clipped corners and a softly disappearing lower edge.
uniform float original_color : hint_range(0.0, 1.0) = 0.82;
varying vec4 tint;
void vertex() { tint = COLOR; }
void fragment() {
    vec4 ink = texture(TEXTURE, UV);
    float light = dot(ink.rgb, vec3(0.299, 0.587, 0.114));
    float cut = smoothstep(0.088, 0.098, UV.x + UV.y) * smoothstep(0.088, 0.098, 2.0 - UV.x - UV.y);
    vec3 paper = mix(vec3(0.12), vec3(0.94, 0.95, 0.96), light);
    COLOR = vec4(mix(paper, ink.rgb, original_color), ink.a * cut * (1.0 - smoothstep(0.77, 1.0, UV.y))) * tint;
}
