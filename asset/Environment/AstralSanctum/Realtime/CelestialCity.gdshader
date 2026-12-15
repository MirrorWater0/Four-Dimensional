shader_type spatial;
render_mode unshaded, fog_disabled;

// Fixed-camera scenery uses the same display-space lighting design as the Cycles plate.
uniform bool armillary = false;
uniform sampler2D stone_relief : filter_linear_mipmap, repeat_enable;
varying vec3 world_position;
varying vec3 world_normal;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = MODEL_NORMAL_MATRIX * NORMAL;
}

void fragment() {
	vec3 n = normalize(world_normal);
	vec3 key = normalize(vec3(-0.82, 0.55, 0.28));
	float sun = max(dot(n, key), 0.0);
	vec3 pigment = pow(COLOR.rgb, vec3(2.2));
	vec3 lit = pigment * (vec3(0.20, 0.29, 0.50) + sun * vec3(1.00, 0.66, 0.36));
	if (armillary) {
		vec3 view_dir = normalize(CAMERA_POSITION_WORLD - world_position);
		float glint = pow(max(dot(n, normalize(key + view_dir)), 0.0), 12.0);
		ALBEDO = lit * 0.67 + pigment * (0.10 + glint * 1.35);
	} else {
		float far_bank = smoothstep(69.0, 91.0, -world_position.z);
		float low_mist = 1.0 - smoothstep(2.0, 20.0, world_position.y);
		float west = 1.0 - smoothstep(-55.0, 15.0, world_position.x);
		vec3 haze = mix(vec3(0.042, 0.065, 0.111), vec3(0.122, 0.103, 0.129), west);
		vec2 planar = vec2(dot(world_position.xz, vec2(0.84, 0.55)), world_position.y);
		float stone = texture(stone_relief, planar * 0.35).r;
		lit *= 0.80 + stone * 0.42;
		float lantern = smoothstep(0.94, 0.99, COLOR.r);
		ALBEDO = mix(lit + lantern * vec3(0.30, 0.17, 0.072), haze,
			0.40 + far_bank * 0.25 + low_mist * 0.27);
	}
}

