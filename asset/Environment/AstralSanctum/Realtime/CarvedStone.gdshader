shader_type spatial;
render_mode cull_disabled;
uniform vec3 pigment=vec3(.1,.15,.22);
uniform float metallicity=.3;uniform float polish=.35;
varying vec3 wp;
#include "res://asset/Environment/AstralSanctum/Realtime/Grain.gdshaderinc"

void vertex(){wp=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;}
void fragment() {
    float layer = fbm(wp * vec3(1.4, 0.69, 1.4));
    float pixel_span = max(length(dFdx(wp)), length(dFdy(wp)));
    // When a pixel covers a noise cell, average the flecks instead of turning them into flashing specular dots.
    float subpixel = smoothstep(0.30, 1.1, pixel_span * 22.0);
    float grain = noise3(wp * 22.0);
    float speck = mix(grain, 0.5, subpixel);
    float band = max(fwidth(layer), 0.002);
    float thread = (1.0 - smoothstep(0.002, 0.033 + 0.5 * band, abs(layer - 0.534)))
        * (0.033 / (0.033 + 0.5 * band));
    vec3 dx = dFdx(VERTEX), dy = dFdy(VERTEX), n = normalize(NORMAL);
    vec3 sx = cross(dy, n), sy = cross(n, dx);
    float det = dot(dx, sx);
    vec2 slope = 0.015 * (vec2(dFdx(layer), dFdy(layer))
        + 0.19 * (1.0 - subpixel) * vec2(dFdx(grain), dFdy(grain)));
    NORMAL = normalize((abs(det) + 0.0000001) * n - sign(det) * (slope.x * sx + slope.y * sy));
    ALBEDO = pigment * (0.60 + 0.8 * layer + 0.14 * speck) + vec3(0.036, 0.047, 0.067) * thread;
    // Unbaked meshes have the default white vertex color.
    AO = clamp(COLOR.r, 0.16, 1.0);
    AO_LIGHT_AFFECT = 0.26;
    METALLIC = metallicity;
    ROUGHNESS = clamp(polish + 0.13 * (layer - 0.5) + 0.08 * (speck - 0.5) + 0.10 * subpixel, 0.07, 0.9);
}
