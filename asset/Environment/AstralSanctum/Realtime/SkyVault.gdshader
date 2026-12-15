shader_type spatial;
render_mode unshaded, cull_front, fog_disabled, shadows_disabled;

uniform sampler2D cloud_atlas : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float motion_strength = 0.0;
instance uniform float sky_brightness : hint_range(0.0, 3.0, 0.05) = 1.0;
varying vec3 dome_direction;

void vertex() {
	dome_direction = normalize(VERTEX);
}

void fragment() {
	// The visible vault has its own exposure. Court radiance provides the environment lighting.
	vec3 sky = max(texture(cloud_atlas, UV).rgb, vec3(0.0));
	vec3 d = normalize(dome_direction);
	float az = atan(d.x, d.z);
	float t = TIME * 0.17 * motion_strength;
	float winding = 0.18 + 0.075 * sin(az * 3.0 + t) + 0.043 * sin(az * 7.0 - t * 0.8);
	float h = d.y - winding;
	float veil = exp(-abs(h) * 20.0) * smoothstep(-0.035, 0.030, h);
	float threads = 0.36 + 0.64 * pow(0.5 + 0.5 * sin(az * 51.0 + sin(az * 9.0 + t) * 4.5 + h * 6.0), 2.0);
	float sweep = smoothstep(-0.25, 0.86, sin(az * 2.0 + 1.1 + sin(t) * 0.45));
	vec3 airglow = mix(vec3(0.025, 0.092, 0.13), vec3(0.085, 0.036, 0.16), smoothstep(-0.02, 0.13, h));
	// A luminous horizon behind the sanctuary, not a screen-space white veil.
	float horizon = exp(-abs(d.y - 0.025) * 9.1);
	float nave = pow(max(dot(d, normalize(vec3(-0.07, 0.05, -1.0))), 0.0), 18.0);
	vec3 silver = vec3(0.014, 0.025, 0.057);
	vec3 pearl = vec3(0.049, 0.048, 0.081);
	vec3 twilight = mix(silver, pearl, nave) * horizon;
	ALBEDO = (sky + twilight + veil * threads * sweep * airglow) * sky_brightness;
}
