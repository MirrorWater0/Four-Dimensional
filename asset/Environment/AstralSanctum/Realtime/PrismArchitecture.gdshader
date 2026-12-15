shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// Solid optical approximation: retain opaque depth (including from below the mirror).
// The sky radiance map contains a Cycles capture of this court. COLOR.r stores baked cavity visibility.
#include "res://asset/Environment/AstralSanctum/Realtime/Grain.gdshaderinc"
uniform vec3 body_tint = vec3(0.026, 0.095, 0.15);
uniform vec3 edge_tint = vec3(0.14, 0.63, 0.83);
uniform vec3 inclusion_tint = vec3(0.30, 0.14, 0.56);
uniform vec3 absorption_coeff = vec3(1.05, 0.42, 0.19);
uniform float optical_depth : hint_range(0.1, 2.0) = 0.9;
uniform float lustre : hint_range(0.0, 1.0) = 0.55;
varying vec3 local_pos;
varying vec3 world_pos;

void vertex() {
    local_pos = VERTEX;
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Soft, widely spaced planes instead of a fine wireframe; average away subpixel seams.
float cleavage(vec3 p, vec3 axis, float pitch, float phase) {
    float slice = dot(p, axis) / pitch + phase;
    float width = max(fwidth(slice), 0.001);
    float gap = abs(fract(slice + 0.5) - 0.5);
    return (1.0 - smoothstep(0.016, 0.046 + width, gap)) * (0.046 / (0.046 + width));
}

void fragment() {
    vec3 v = normalize(VIEW);
    vec3 n = normalize(NORMAL);
    n = faceforward(n, -v, n);
    vec3 vn = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
    vec3 ray = normalize((INV_VIEW_MATRIX * vec4(-v, 0.0)).xyz);
    vec3 transmitted = refract(ray, vn, 1.0 / 1.51);
    // Polish and fractured mineral share a slab, but not the same specular lobe.
    vec3 strata = world_pos * vec3(0.81, 0.46, 0.92);
    float coarse = noise3(strata + vec3(2.8, 1.7, 0.3));
    float frost = smoothstep(0.38, 0.71, coarse);
    float detail = noise3(world_pos * 8.7);
    float footprint = max(length(dFdx(world_pos)), length(dFdy(world_pos)));
    float resolved = 1.0 - smoothstep(0.035, 0.14, footprint);
    float ao = clamp(COLOR.r, 0.16, 1.0);
    float grazing = 1.0 - clamp(dot(n, v), 0.0, 1.0);
    vec3 inner = world_pos + transmitted * optical_depth * (0.7 + coarse * 0.55);
    float lamella = cleavage(inner, vec3(0.72, 0.34, -0.60), 2.35, 0.16 + coarse * 0.13);
    float crosscut = cleavage(inner, vec3(-0.44, 0.73, 0.53), 3.85, 0.57);
    float vein = max(lamella, crosscut * 0.67) * smoothstep(0.23, 0.73, coarse);
    float flow = 0.5 + 0.5 * sin(local_pos.y * 0.70 - TIME * 0.44 + local_pos.x * 0.23);
    vec3 spectrum = mix(edge_tint, inclusion_tint, coarse);
    vec3 absorption = exp(-optical_depth * absorption_coeff * (0.65 + grazing * 0.70));
    ALBEDO = body_tint * absorption * (0.53 + 0.52 * frost + vein * 0.18);
    METALLIC = 0.025;
    SPECULAR = 0.51;
    ROUGHNESS = mix(mix(0.22, 0.09, lustre), 0.39, frost) + resolved * (detail - 0.5) * 0.08;
    AO = ao;
    AO_LIGHT_AFFECT = 0.32;
    // The glint now comes from illumination, not a painted outline around every face.
    // Internal veins retain a little light without filling the mortar joints and recesses.
    EMISSION = (body_tint * absorption * 0.058 + spectrum * lustre * vein * (0.034 + 0.048 * flow)) * ao;
}
