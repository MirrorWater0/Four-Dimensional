shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 radiance = vec3(2.0, 1.0, 5.0);
uniform float light_level = 1.0;
uniform float motion_strength = 0.0;
uniform bool float_dust = false;
varying float world_height;

void vertex() {
	vec3 position_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_height = position_world.y;
	if (float_dust) {
		// Give the existing dust geometry a gentle drift, without a second particle system.
		float phase = TIME * 0.65 + position_world.y * 0.72;
		VERTEX += motion_strength * vec3(0.34 * sin(phase), 0.45 * cos(phase * 0.79), 0.17 * cos(phase));
	}
}

void fragment() {
	float breath = sin(TIME * 0.79) * 0.09;
	float travelling_light = (pow(0.5 + 0.5 * sin(TIME * 2.15 - world_height * 1.46), 3.0) - 0.31) * 0.85;
	ALBEDO = radiance * light_level * (1.0 + motion_strength * (breath + travelling_light));
}
