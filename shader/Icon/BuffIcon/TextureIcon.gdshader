shader_type canvas_item;

#define BUFF_TEXTURE_ART
const float pad_local = 3.0;
varying vec2 original_position;
varying vec4 icon_tint;

void vertex() {
    icon_tint = COLOR;
    original_position = VERTEX;
    VERTEX += (2.0 * UV - 1.0) * pad_local;
}

vec4 buff_texture_sample(sampler2D art_texture, vec2 uv) {
    vec4 art = texture(art_texture, clamp(uv, vec2(0.0), vec2(1.0)));
    if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) {
        art.a = 0.0;
    }
    return art;
}

#include "res://shader/Icon/BuffIcon/BlackOutline.gdshaderinc"
