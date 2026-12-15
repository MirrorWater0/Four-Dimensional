shader_type canvas_item;
render_mode unshaded;

uniform bool relic = false;

float hash21(vec2 p) {
    vec3 h = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    h += dot(h, h.yzx + 33.33);
    return fract((h.x + h.y) * h.z);
}

float dust(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(cell), hash21(cell + vec2(1, 0)), f.x),
               mix(hash21(cell + vec2(0, 1)), hash21(cell + vec2(1)), f.x), f.y);
}

float cloud(vec2 p) {
    mat2 rotate = mat2(vec2(0.82, 0.57), vec2(-0.57, 0.82));
    float value = 0.0;
    float amplitude = 0.53;
    for (int i = 0; i < 4; i++) {
        value += amplitude * dust(p);
        p = rotate * p * 2.12 + vec2(14.6, 8.3);
        amplitude *= 0.48;
    }
    return value;
}

vec3 stars(vec2 p, float density, float chance, vec2 radii, float seed) {
    vec2 cell = floor(p * density);
    vec2 offset = vec2(hash21(cell + seed), hash21(cell.yx - seed)) * 0.76 + 0.12;
    float roll = hash21(cell + vec2(61.9, seed));
    vec2 delta = fract(p * density) - offset;
    float pixel = max(fwidth(p.y) * density, 0.008);
    float distance_px = length(delta) / pixel;
    float visibility = smoothstep(1.0 - chance, 1.0 - chance * 0.60, roll);
    float radius = mix(radii.x, radii.y, pow(hash21(cell - seed * 2.8), 2.5));
    float core = exp(-distance_px * distance_px / (radius * radius));
    float halo = exp(-distance_px * 1.45 / radius) * radius * 0.11;
    vec3 hue = mix(vec3(0.66, 0.79, 1.0), vec3(1.0, 0.86, 0.67), hash21(cell + 3.7));
    return hue * (core + halo) * visibility;
}

void fragment() {
    vec2 uv = UV;
    vec2 p = (uv - 0.5) * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0);
    vec2 drift = vec2(sin(TIME * 0.008), cos(TIME * 0.013)) * 0.045;
    vec2 field = p * 3.7 + drift + (relic ? vec2(5.4, 1.8) : vec2(-1.1, 4.2));
    float warp = dust(field * 0.72);
    float mist = cloud(field + warp * 1.7);
    float axis = p.y + p.x * 0.39 - 0.10 + (warp - 0.5) * 0.44;
    float band = exp(-axis * axis * 14.0);
    float cloud_light = band * smoothstep(0.23, 0.82, mist);
    vec3 gas = relic ? vec3(0.19, 0.14, 0.27) : vec3(0.085, 0.205, 0.235);
    vec3 color = vec3(0.014, 0.021, 0.037) + gas * cloud_light;
    color += vec3(0.08, 0.10, 0.12) * smoothstep(0.52, 0.83, mist) * band;
    // Stable islands along the nebula leave open sky between groups.
    float islands = smoothstep(0.36, 0.71, dust(p * 6.3 + (relic ? 13.1 : 7.4)));
    float cluster = band * islands;
    color += stars(p + drift * 0.032, 46.0, 0.008 + 0.21 * cluster,
                   vec2(0.55, 1.20), 11.2) * (0.30 + 0.24 * cluster);
    color += stars(p + drift * 0.09, 15.0, 0.038, vec2(1.05, 2.25), 36.8) * 0.73;
    COLOR *= vec4(color, 1.0);
}
