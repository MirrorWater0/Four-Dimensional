shader_type canvas_item;
render_mode unshaded;

uniform vec4 accent : source_color = vec4(0.596, 0.898, 0.929, 1.0);
uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform float drift = 1.0;
uniform float zoom = 0.0;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

// Each cell carries one small, faceted shard; neighbouring rows drift at different speeds.
float shards(vec2 p, float t, vec2 cells, float radius) {
    p *= cells;
    p.y += t;
    p.x += sin(p.y * 0.6 + t * 0.3) * 0.28;
    vec2 id = floor(p);
    vec3 h = fract(vec3(id.xyx) * vec3(0.1031, 0.1030, 0.0973));
    h += dot(h, h.yzx + 33.33);
    vec2 seed = fract((h.xx + h.yz) * h.zy);
    vec2 q = fract(p) - mix(vec2(0.18), vec2(0.82), seed);
    q.x += q.y * (seed.y - 0.5) * 0.85;
    float pulse = 0.55 + 0.45 * sin(t * 3.0 + seed.x * 25.0);
    float d = abs(q.x) + abs(q.y) * 0.46;
    float r = radius * (0.45 + 0.9 * seed.y);
    float facet = 1.0 - smoothstep(r * 0.45, r + 0.008, d);
    float light = 1.0 - smoothstep(0.0, r * 3.5, length(q));
    return (facet + light * light * 0.65) * pulse;
}

void fragment() {
    vec2 p = SCREEN_UV * vec2(1.89, 1.0);
    float t = TIME;
    vec2 motion = vec2(sin(t * 0.54), cos(t * 0.42)) * 0.009;
    float lens = 1.045 + 0.018 * sin(t * 0.59) + zoom;
    vec2 uv = (UV - 0.5) / lens + 0.5 + motion;
    vec4 art = texture(TEXTURE, uv) * tint;

    float diagonal = p.x + (1.0 - p.y) * 0.34;
    float edge = mix(-0.18, 1.54, reveal) - diagonal;
    float band = 1.0 - smoothstep(0.0, 0.125, abs(edge));
    float line = 1.0 - smoothstep(0.001, 0.006, abs(edge));
    float spark = shards(p, t * drift * 0.54, vec2(7.0, 6.0), 0.021);
    spark += shards(p, t * drift * 0.33, vec2(12.0, 10.0), 0.016) * 0.7;
    float gleam = 1.0 - smoothstep(0.0, 0.095, abs(diagonal - mod(t * 0.46, 3.4) + 0.15));
    art.rgb += accent.rgb * (0.36 * band + 0.76 * line + 0.84 * spark + 0.025 * gleam);
    art.a *= smoothstep(-0.14, 0.03, edge) * (1.0 - smoothstep(0.39, 0.495, SCREEN_UV.x));
    COLOR = art;
}
