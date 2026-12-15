shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled, shadows_disabled;

uniform sampler2D cycles_plate : source_color, filter_linear, repeat_disable;
uniform sampler2D reflected_world : filter_linear, repeat_disable;
uniform float reflection_strength : hint_range(0.0, 1.0) = 1.0;
uniform bool baked_city_lighting = false;
instance uniform bool reflects_live = false;
instance uniform bool sky_vault = false;
varying vec3 stage_position;
varying vec3 stage_normal;

void vertex() {
	stage_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	stage_normal = MODEL_NORMAL_MATRIX * NORMAL;
}

vec3 grade_legacy_plate(vec3 color, vec3 position, vec3 normal, vec3 camera) {
	// Low amber light enters through the west arcade, then gives way to blue night.
	// Use world directions so the sky, masonry and paving share the same source.
	vec3 ray = normalize(position - camera);
	vec3 sunset = normalize(vec3(-0.48, 0.17, -1.0));
	float angle = max(0.0, dot(ray, sunset));
	float west = pow(angle, 12.0);
	vec3 n = normalize(normal);
	float facing = max(dot(n, normalize(vec3(-0.82, 0.55, 0.28))), 0.0);
	color *= mix(vec3(0.85, 0.88, 0.99), vec3(1.19, 1.03, 0.88), facing * (0.53 + 0.47 * west));
	if (sky_vault) {
		float cloud = dot(color, vec3(0.21, 0.72, 0.07));
		float mist = 0.12 + 0.88 * smoothstep(0.0015, 0.085, cloud);
		color += west * mist * (vec3(0.29, 0.13, 0.09) + pow(angle, 78.0) * vec3(0.38, 0.22, 0.115));
	}
	if (reflects_live) {
		// A broad wash crosses the tiles below the broken west arcade.
		float aisle = position.x + 0.48 * position.z + 6.5;
		float wash = 1.0 - smoothstep(0.8, 6.8, abs(aisle));
		color *= mix(vec3(1.0), vec3(1.23, 1.105, 0.97), wash);
	}
	return color;
}

void fragment() {
	vec2 image_size = vec2(textureSize(cycles_plate, 0));
	float crop_y = (image_size.x * VIEWPORT_SIZE.y) / (image_size.y * VIEWPORT_SIZE.x);
	vec2 uv = vec2(SCREEN_UV.x, 0.5 + (SCREEN_UV.y - 0.5) * crop_y);
	ALBEDO = texture(cycles_plate, uv).rgb;
	if (!baked_city_lighting) {
		ALBEDO = grade_legacy_plate(ALBEDO, stage_position, stage_normal, CAMERA_POSITION_WORLD);
	}
	if (reflects_live) {
		// The reflected camera flips vertically. Filter the whole RGBA sample so
		// the clear background and translucent edges remain premultiplied.
		vec2 mirror_uv = vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y);
		vec2 blur = vec2(5.0, 3.0) / VIEWPORT_SIZE;
		vec2 dx = vec2(blur.x, 0.0);
		vec2 dy = vec2(0.0, blur.y);
		vec4 reflection = 0.36 * texture(reflected_world, mirror_uv);
		reflection += 0.16 * (texture(reflected_world, mirror_uv + dx) + texture(reflected_world, mirror_uv - dx)
			+ texture(reflected_world, mirror_uv + dy) + texture(reflected_world, mirror_uv - dy));
		float grazing = 1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
		float weight = reflection_strength * mix(0.08, 0.34, grazing * grazing * grazing);
		ALBEDO = ALBEDO * (1.0 - weight * reflection.a) + min(reflection.rgb, vec3(1.8)) * weight;
	}
}
