shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec3 body = vec3(0.54, 0.58, 0.64);
uniform float polish = 0.35;
uniform sampler2D stone_relief : filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 stone_position;
varying vec3 stone_normal;

void vertex() {
    stone_position = VERTEX;
    stone_normal = NORMAL;
}

vec3 sample_stone(vec3 position, vec3 normal) {
    vec3 uvw = position / 3.2;
    vec3 weight = pow(abs(normalize(normal)), vec3(6.0));
    weight /= weight.x + weight.y + weight.z;
    return texture(stone_relief, uvw.zy).rgb * weight.x
        + texture(stone_relief, uvw.xz).rgb * weight.y
        + texture(stone_relief, uvw.xy).rgb * weight.z;
}

vec3 relief_normal(vec3 position, vec3 normal, float height) {
    vec3 dx = dFdx(position);
    vec3 dy = dFdy(position);
    vec3 pu = cross(dy, normal);
    vec3 pv = cross(normal, dx);
    float det = dot(dx, pu);
    vec3 slope = dFdx(height) * pu + dFdy(height) * pv;
    return normalize(max(abs(det), 1e-10) * normal - 0.027 * sign(det) * slope);
}

void fragment() {
    vec3 relief = sample_stone(stone_position, stone_normal);
    ALBEDO = body;
    NORMAL = relief_normal(VERTEX, normalize(NORMAL), relief.r);
    AO = clamp(COLOR.r, 0.16, 1.0);
    AO_LIGHT_AFFECT = 0.48;
    METALLIC = 0.0;
    SPECULAR = 0.39;
    ROUGHNESS = polish + 0.14 * relief.b;
}
