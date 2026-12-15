shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

uniform vec4 ink : source_color = vec4(0.047, 0.014, 0.102, 1.0);
uniform vec4 violet : source_color = vec4(0.62, 0.20, 1.0, 1.0);
uniform vec4 spark : source_color = vec4(0.95, 0.82, 1.0, 1.0);
uniform float progress : hint_range(0.0, 1.0) = 0.22;
uniform float variation = 0.0;

float hash(vec2 cell) {
    vec3 v = fract(cell.xyx * vec3(0.1031, 0.1030, 0.0973));
    v += dot(v, v.yzx + 33.33);
    return fract((v.x + v.y) * v.z);
}

float noise2d(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x),
        mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), f.x), f.y) - 0.5;
}

// Sample only the shard facing this pixel. Each fan leaves empty space on either side.
vec3 spray(float a, float r, float t, float direction, float spread, float strength) {
    float angle = mod(a - direction + PI, TAU) - PI;
    if (abs(angle) > spread) {
        return vec3(0.0);
    }
    float count = 3.0 + floor(4.0 * hash(vec2(variation, direction)));
    float lane = (angle / spread * 0.5 + 0.5) * count;
    vec2 id = vec2(floor(lane) + direction, variation);
    float speed = hash(id + 2.0);
    float weight = hash(id + 4.0);
    float age = clamp((t - 0.09 * (1.0 - speed)) * (1.27 - 0.3 * weight), 0.0, 1.0);
    float travel = 1.0 - pow(1.0 - age, 4.0);
    float head = 0.13 + travel * strength * (0.46 + 0.39 * speed);
    float span = (0.13 + 0.43 * weight) * (1.0 - age) * strength;
    float x = (head - r) / max(span, 0.001);
    float y = (fract(lane) - 0.20 - 0.60 * hash(id + 9.0)) * 2.0 * spread / count * r;
    float width = (0.017 + 0.044 * weight) * (1.0 - age) * strength;
    float edge = abs(y) - width * min(4.5 * x, 1.0 - x);
    float shard = 1.0 - smoothstep(-0.003, 0.007, edge);
    float tip = exp(-abs(y) * 73.0 - abs(head - r) * 40.0);
    float chip = length(vec2(y + 0.024, (r - head * 0.77) * 0.48));
    float glint = 1.0 - smoothstep(0.005, 0.019, chip);
    float fade = smoothstep(0.12, 0.28, r) * (1.0 - smoothstep(0.48, 1.0, age));
    return vec3(shard, shard * step(0.0, y) + glint, tip) * fade;
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float t = progress;
    float r = length(p);
    float a = atan(p.y, p.x + 0.00001);
    float reach = 0.76 - 0.43 * pow(1.0 - min(t * 4.0, 1.0), 3.0);
    float flash = 1.0 - smoothstep(0.07, 0.29, t);
    float fade = 1.0 - smoothstep(0.26, 0.64, t);

    // Advect the same torn silhouette out from the impact instead of re-rolling it each frame.
    vec2 q = p / reach;
    float d = length(q);
    float tear = noise2d(q * 6.0 + vec2(variation, t * 2.5)) * 0.32
        + noise2d(q * 15.0 - t) * 0.15 + noise2d(q * 36.0) * 0.065;
    float twist = a + d * 0.34 - t * 0.28 + tear * 0.38;
    vec2 dir = vec2(cos(twist), sin(twist));
    float lances = noise2d(dir * 3.4 + variation) * 0.58
        + pow(max(dir.x, 0.0), 12.0) * 0.36;
    float front = d + tear - 0.39 - lances;
    float hollow = 1.65 * pow(t, 1.34) - d - tear * 1.25 - 0.07;
    float edge = max(front, hollow);
    float body = (1.0 - smoothstep(-0.012, 0.008, edge)) * fade;
    float rim = exp(-abs(edge) * 21.0) * fade;
    float veins = abs(d + tear * 1.42 - lances * 0.68 - 0.12 - 0.27 * t);
    float fissure = exp(-veins * 39.0) * body;
    float core = (1.0 - smoothstep(0.075, 0.19, d + tear - 0.50 * lances)) * flash;

    // The narrow crossing flash outlives the white center for a few frames.
    vec2 axis = abs(p);
    float flare = exp(-axis.x * 3.8 - axis.y * 74.0)
        + exp(-axis.y * 6.0 - axis.x * 51.0);
    float focus = exp(-r * 9.0) * flash;
    float glow = exp(-abs(front) * 6.0) * fade * smoothstep(-0.03, 0.04, front);
    vec3 shards = spray(a, r, t, 0.0, 0.59, 1.0)
        + spray(a, r, t, 2.1 + hash(vec2(variation, 1.0)), 0.46, 0.87)
        + spray(a, r, t, -1.2 - hash(vec2(variation, 2.0)), 0.38, 0.77);

    // Premultiplied ink blocks bright backgrounds; the light still adds over dark ones.
    float opacity = min(1.0, body + shards.x + glow * 0.6);
    vec3 light = violet.rgb * (rim * 1.52 + glow * 0.89 + fissure + focus + shards.x * 0.95)
        + spark.rgb * (core + 1.26 * fissure + pow(rim, 3.0) * 0.67
            + flare * flash * 4.0 + shards.y * 0.88 + shards.z * 1.65);
    COLOR = vec4(ink.rgb * opacity + light, opacity) * (1.0 - smoothstep(0.90, 1.0, r));
}
