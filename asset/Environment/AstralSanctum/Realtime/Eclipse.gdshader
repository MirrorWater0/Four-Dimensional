shader_type spatial;
render_mode unshaded, cull_back, fog_disabled;

#include "res://asset/Environment/AstralSanctum/Realtime/Grain.gdshaderinc"

uniform sampler2D mantle : filter_linear_mipmap_anisotropic, repeat_enable;
instance uniform float mantle_phase = 0.0;
instance uniform bool cel_shaded = false;
varying vec3 sphere_direction;

void vertex() {
	sphere_direction = normalize(VERTEX);
}

void fragment() {
	vec3 direction = normalize(sphere_direction);
	// Domain warp follows the sphere, so the flowing veins meet across the longitude seam.
	float t = mantle_phase;
	float current = fbm(direction * 3.3 + vec3(0.071, -0.093, 0.036) * t);
	float shear = fbm(direction * 5.4 + vec3(-0.11, 0.051, 0.065) * t + vec3(5.3, 1.4, 9.6));
	float latitude = sin(PI * UV.y);
	vec2 advected = vec2(UV.x - 0.017 * t + (current - 0.5) * (0.105 * latitude),
		clamp(UV.y + (shear - 0.5) * (0.075 * latitude), 0.001, 0.999));
	vec3 strata = texture(mantle, advected).rgb;

	float filament = 1.0 - smoothstep(0.018, 0.080, abs(current + 0.20 * shear - 0.633));
	float split = smoothstep(0.39, 0.67, shear);
	float rim = 1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	ALBEDO = pow(max(strata, vec3(0.0)), vec3(1.55)) * 0.83
		+ filament * split * vec3(0.067, 0.033, 0.19)
		+ pow(rim, 3.15) * vec3(0.10, 0.045, 0.30)
		+ pow(rim, 8.0) * vec3(0.81, 0.65, 1.30);
	if (cel_shaded) {
		float value = dot(strata, vec3(0.25, 0.55, 0.20)) + (current - 0.5) * 0.32;
		float aa = max(fwidth(value), 0.018);
		vec3 lake = mix(vec3(0.003, 0.004, 0.008), vec3(0.011, 0.014, 0.024),
			smoothstep(0.22 - aa, 0.22 + aa, value));
		lake += vec3(0.017, 0.022, 0.036) * smoothstep(0.37 - aa, 0.37 + aa, value);
		lake += vec3(0.024, 0.023, 0.043) * filament * split;
		lake += vec3(0.041, 0.056, 0.091) * smoothstep(0.68, 0.75, rim);
		ALBEDO = mix(lake, vec3(0.64, 0.74, 0.94), smoothstep(0.84, 0.94, rim));
	}
}
