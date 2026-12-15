shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D rock_field : filter_linear_mipmap, repeat_enable;
instance uniform bool cinematic_light = false;
instance uniform bool cel_shaded = false;
varying vec3 stone_pos;
varying vec3 stone_normal;
varying vec3 world_normal;
varying vec3 world_point;

void vertex() {
	stone_pos = VERTEX;
	stone_normal = NORMAL;
	world_normal = MODEL_NORMAL_MATRIX * NORMAL;
	world_point = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// Sample in stone space so the grain turns with the fragment and filters with distance.
	vec3 w = pow(abs(normalize(stone_normal)), vec3(4.0));
	w /= max(dot(w, vec3(1.0)), 0.0001);
	vec3 p = stone_pos * 1.8 + vec3(0.23, 0.51, 0.13);
	vec3 mineral = texture(rock_field, p.xy).rgb * w.z
		+ texture(rock_field, p.xz).rgb * w.y + texture(rock_field, p.yz).rgb * w.x;
	float cavity = COLOR.g;
	float body = 0.048 + 0.090 * COLOR.r + 0.05 * mineral.r;
	float fresh = smoothstep(0.50, 0.85, cavity) * (0.7 + 0.3 * mineral.g);
	ALBEDO = mix(vec3(0.59, 0.67, 0.74), vec3(0.88, 0.89, 0.86), fresh)
		* body * mix(0.48, 1.0, cavity);
	// Diffuse sky and altar bounce for the moving rocks in the prelit court.
	vec3 n = normalize(world_normal);
	float sky = 0.13 + 0.26 * (0.5 + 0.5 * n.y);
	vec3 altar = vec3(0.0, 9.4, -30.3) - world_point;
	float bounce = max(dot(n, normalize(altar)), 0.0) / (1.0 + 0.015 * dot(altar, altar));
	EMISSION = ALBEDO * (vec3(0.78, 0.87, 1.0) * sky + bounce * vec3(0.24, 0.18, 0.31));
	if (cinematic_light) {
		// The Cycles plate already contains fog, but the moving fragments are drawn separately.
		float haze = smoothstep(14.0, 74.0, distance(world_point, CAMERA_POSITION_WORLD));
		float west = 1.0 - smoothstep(-17.0, 0.0, world_point.x);
		vec3 air = mix(vec3(0.037, 0.061, 0.122), vec3(0.104, 0.124, 0.170), west);
		ALBEDO *= 1.0 - 0.62 * haze;
		EMISSION += air * haze + bounce * vec3(0.076, 0.046, 0.155);
	}
	AO = mix(0.54, 1.0, cavity);
	AO_LIGHT_AFFECT = 0.32;
	ROUGHNESS = 0.78 + 0.19 * mineral.b;
	SPECULAR = 0.19;
	if (cel_shaded) {
		float key = dot(n, normalize(vec3(-0.77, 0.56, -0.30)));
		vec3 shade = mix(vec3(0.005, 0.007, 0.012), vec3(0.022, 0.029, 0.042), smoothstep(-0.10, 0.02, key));
		shade = mix(shade, vec3(0.127, 0.139, 0.16), smoothstep(0.68, 0.76, key));
		float edge = smoothstep(0.02, 0.25, abs(dot(normalize(NORMAL), normalize(VIEW))));
		shade = mix(vec3(0.003, 0.004, 0.007), shade, edge);
		float far_fog = smoothstep(22.0, 72.0, distance(world_point, CAMERA_POSITION_WORLD));
		EMISSION = mix(shade, vec3(0.053, 0.068, 0.098), far_fog * 0.74) + bounce * vec3(0.055, 0.062, 0.092);
		ALBEDO = vec3(0.0);
		SPECULAR = 0.0;
	}
}
