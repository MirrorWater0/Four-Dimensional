shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, shadows_disabled, fog_disabled;

uniform vec3 radiance = vec3(0.5, 0.14, 1.3);
uniform bool column = false;
uniform float light_level = 1.0;
uniform float motion_strength = 0.0;
varying float world_height;

void vertex() {
	world_height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float breath = sin(TIME * 0.79);
	float radius = (column ? abs(p.x) : length(p)) * (1.0 - motion_strength * 0.08 * breath);
	float envelope = pow(max(1.0 - radius, 0.0), column ? 4.5 : 3.4);
	float wave = sin(TIME * 2.15 - world_height * 1.46);
	ALPHA = envelope;
	ALBEDO = radiance * light_level * (1.0 + motion_strength * (breath * 0.14 + (column ? 0.34 : 0.0) * wave));
}
