shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, shadows_disabled, fog_disabled;

uniform vec3 shaft_radiance = vec3(0.65, 0.76, 1.0);
uniform float shaft_density = 0.21;
varying float axial_position;

void vertex() {
	// Turn the scattering plane toward this camera around the parent light's fixed axis.
	vec3 center = (MODEL_MATRIX * vec4(0.0, VERTEX.y, 0.0, 1.0)).xyz;
	vec3 along = normalize(MODEL_MATRIX[1].xyz);
	vec3 view_side = cross(along, CAMERA_POSITION_WORLD - center);
	vec3 side = dot(view_side, view_side) > 0.00001 ? normalize(view_side) : normalize(MODEL_MATRIX[0].xyz);
	axial_position = 0.5 - VERTEX.y; // The scene uses an authored 1 × 1 quad.
	float width = VERTEX.x * length(MODEL_MATRIX[0].xyz) * mix(0.09, 1.0, axial_position);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(center + side * width, 1.0);
}

void fragment() {
	float radius = abs(UV.x * 2.0 - 1.0);
	float cross_section = 1.0 - smoothstep(0.08, 1.0, radius);
	float entrance = smoothstep(0.02, 0.24, axial_position);
	float exit_fade = 1.0 - smoothstep(0.74, 1.0, axial_position);
	ALPHA = cross_section * cross_section * entrance * exit_fade * shaft_density;
	ALBEDO = shaft_radiance;
}
