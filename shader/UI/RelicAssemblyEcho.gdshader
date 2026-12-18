shader_type canvas_item;
render_mode unshaded, blend_add;

uniform float strength = 0.0;
varying vec4 sprite_tint;

// Leave room for the halo even on icons whose silhouette touches the texture edge.
void vertex() {
    VERTEX *= 1.12;
    UV = (UV - 0.5) * 1.12 + 0.5;
    sprite_tint = COLOR;
}

// Keep the built-in canvas sampler inside fragment() for Godot's shader compiler.
float masked_alpha(vec2 uv, float alpha) {
    return any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0))) ? 0.0 : alpha;
}

void fragment() {
    vec4 icon = texture(TEXTURE, clamp(UV, vec2(0.0), vec2(1.0)));
    float body = masked_alpha(UV, icon.a);
    vec2 d = vec2(0.032, 0.0);
    float halo = 0.25 * (
        masked_alpha(UV + d, texture(TEXTURE, UV + d).a)
        + masked_alpha(UV - d, texture(TEXTURE, UV - d).a)
        + masked_alpha(UV + d.yx, texture(TEXTURE, UV + d.yx).a)
        + masked_alpha(UV - d.yx, texture(TEXTURE, UV - d.yx).a));
    float rim = abs(body - halo);
    vec3 ink = icon.rgb;
    vec3 light = mix(ink, vec3(0.85, 0.94, 1.0), 0.64);
    COLOR = vec4(light, strength * (0.17 * body + 0.26 * halo + 0.65 * rim)) * sprite_tint;
}
