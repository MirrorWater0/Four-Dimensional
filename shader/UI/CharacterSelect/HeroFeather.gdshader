shader_type canvas_item;
render_mode unshaded;

uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform sampler2D previous_plate : source_color, filter_linear_mipmap, repeat_disable;
uniform vec2 drift = vec2(0.0);
uniform bool miniature = false;
uniform vec2 face_center = vec2(0.5, 0.26);

// Fragment COLOR already includes the untransformed texture. Carry only the node tint.
varying vec4 tint;
void vertex() {
    tint = COLOR;
}

// Blend transparent hair and cloth in premultiplied space during the wipe.
vec4 portrait(vec4 art, vec2 uv) {
    art.a *= 1.0 - smoothstep(0.84, 0.992, uv.y);
    art.a *= smoothstep(0.065, 0.21, uv.x) * smoothstep(0.125, 0.19, 1.0 - uv.x);
    return vec4(art.rgb * art.a, art.a);
}

void fragment() {
    if (miniature) {
        vec2 face = face_center + (UV - 0.5) * vec2(0.335, 0.50);
        vec4 icon = texture(TEXTURE, face);
        icon.a *= 1.0 - smoothstep(0.78, 1.0, UV.y);
        icon.a *= smoothstep(0.01, 0.19, min(UV.x, 1.0 - UV.x));
        COLOR = tint * icon;
    } else {
        vec2 pivot = vec2(0.5, 0.32);
        vec2 offset = drift * vec2(0.009, 0.006);
        vec2 uv = (UV - pivot) * (1.0 - 0.032 * (1.0 - reveal)) + pivot - offset;
        uv.x -= 0.024 * (1.0 - reveal);
        vec4 art = portrait(texture(TEXTURE, uv), uv);
        if (reveal < 1.0) {
            vec2 old_uv = UV - offset + vec2(reveal * 0.025, 0.0);
            vec4 old = portrait(texture(previous_plate, old_uv), old_uv);
            float edge = reveal * 1.64 - 0.38 - UV.x + 0.22 * (UV.y - 0.5);
            art = mix(old, art, smoothstep(-0.19, 0.19, edge));
            art.rgb += art.a * vec3(0.12, 0.15, 0.17) * exp(-24.0 * abs(edge));
        }
        COLOR = tint * vec4(art.rgb / max(art.a, 0.001), art.a);
    }
}
