shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform bool isolated = false;
uniform float light_level = 1.0;
uniform float motion_strength = 0.0;
varying vec3 wp;
// Packed 96-slice, 16-world-unit periodic field; adjacent slices have 1px filter gutters.
// Data sampler (linear bytes, no sRGB conversion or cross-tile mipmapping).
uniform sampler2D cloud_volume : filter_linear, repeat_disable;
vec3 read_cloud_field(vec3 q) {
    vec3 cell = fract(q / 16.0) * 96.0;
    float z0 = floor(cell.z);
    float z1 = mod(z0 + 1.0, 96.0);
    vec2 local_px = cell.xy + vec2(1.5);
    vec2 uv0 = (vec2(mod(z0, 12.0), floor(z0 / 12.0)) * 98.0 + local_px) / vec2(1176.0, 784.0);
    vec2 uv1 = (vec2(mod(z1, 12.0), floor(z1 / 12.0)) * 98.0 + local_px) / vec2(1176.0, 784.0);
    return mix(texture(cloud_volume, uv0).rgb, texture(cloud_volume, uv1).rgb, fract(cell.z));
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 q = wp * vec3(0.34, 0.58, 0.39);
	// Drift the density and lighting together, keeping the cards' edges faded and stable.
	float drift = sin(TIME * 0.22 + wp.z * 0.036);
	q += motion_strength * vec3(1.17 * drift, 0.15 * sin(TIME * 0.29 + wp.z * 0.07), 0.47 * drift);
	vec3 field = read_cloud_field(q);
	float n = field.r;
	float k = field.b;
	float shade = field.g;
	float d = isolated ? (0.90 - length((UV - 0.5) * 2.0) + 0.96 * (n - 0.5)) : (n * 1.65 + 0.10 - (1.0 - UV.y));
	float a = smoothstep(0.035, 0.32, d) * smoothstep(0.0, 0.16, UV.x) * smoothstep(0.0, 0.16, 1.0 - UV.x);
	a *= smoothstep(0.0, 0.15, UV.y) * smoothstep(0.0, 0.18, 1.0 - UV.y);
	if (a < 0.008) {
		discard;
	}
	float distance_bank = smoothstep(11.0, 54.0, -wp.z);
	float axial = (1.0 - smoothstep(1.5, 6.0, abs(wp.x))) * (1.0 - smoothstep(2.0, 13.0, abs(wp.z + 30.8)));
	ALPHA = a * mix(0.43, 0.56, distance_bank) * (isolated ? 0.78 : 1.0);
	vec3 shadow = vec3(0.010, 0.016, 0.035);
	vec3 crest = mix(vec3(0.108, 0.147, 0.24), vec3(0.20, 0.18, 0.30), axial);
	ALBEDO = mix(shadow, crest, shade * shade) * (0.82 + 0.32 * k)
		* mix(1.0, 0.39, distance_bank) * light_level;
}
