shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec3 body = vec3(0.65, 0.60, 0.51);
uniform float floor_brightness : hint_range(0.0, 1.0, 0.01) = 1.0;
uniform bool mortar = false;
// False in editor free view: use the same stone and its native dielectric highlights,
// without trying to sample a reflection rendered for a different camera.
uniform bool use_planar_reflection = false;
uniform sampler2D reflected_world : filter_linear, repeat_disable;
uniform bool use_baked_irradiance = false;
uniform sampler2D court_irradiance : filter_linear_mipmap, repeat_disable;
uniform sampler2D stone_relief : filter_linear_mipmap_anisotropic, repeat_enable;
varying vec2 court_position;

void vertex() {
    court_position = VERTEX.xz;
}

// Variation belongs to the laid slabs, not a pattern across the stone surface.
void fragment() {
    float polish = mortar ? 0.74 : 0.13 + 0.020 * (texture(stone_relief, court_position / 3.2).g - 0.5);
    vec3 stone = body * floor_brightness;
    vec3 bounce = vec3(0.0);
    if (use_baked_irradiance) {
        // Atlas bounds from bake_court_floor.py, with Blender Y converted to Godot -Z.
        vec2 uv = (court_position - vec2(-42.0, -66.0)) / vec2(84.0, 92.0);
        vec2 edge = min(uv, 1.0 - uv);
        float coverage = smoothstep(0.0, 0.11, edge.x) * smoothstep(0.0, 0.075, edge.y);
        // Indirect light stays baked; the projector and its cast shadows are evaluated live.
        bounce = texture(court_irradiance, uv).rgb * stone * coverage * 0.78;
    }
    ALBEDO = stone;
    METALLIC = 0.0;
    SPECULAR = mortar ? 0.11 : mix(0.20, 0.39, floor_brightness);
    ROUGHNESS = polish;
    EMISSION = bounce;
    if (use_planar_reflection && !mortar) {
        float grazing = pow(1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0), 4.0);
        float weight = mix(0.030, 0.29, grazing);
        vec2 px = 1.0 / vec2(textureSize(reflected_world, 0));
        vec2 spread = px * mix(1.5, 4.2, smoothstep(0.21, 0.42, polish));
        vec2 uv = clamp(vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y), spread, vec2(1.0) - spread);
        vec3 reflection = 0.40 * texture(reflected_world, uv).rgb;
        reflection += 0.15 * (texture(reflected_world, uv + spread).rgb + texture(reflected_world, uv - spread).rgb
            + texture(reflected_world, uv + vec2(spread.x, -spread.y)).rgb + texture(reflected_world, uv + vec2(-spread.x, spread.y)).rgb);
        ALBEDO *= 1.0 - weight;
        EMISSION = EMISSION * (1.0 - weight) + min(reflection, vec3(2.4)) * weight * floor_brightness;
    }
}
