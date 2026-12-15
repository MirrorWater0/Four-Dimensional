shader_type canvas_item;

uniform vec2 size = vec2(1920.0, 1080.0);
// Camera pose in the fixed sky frame. Lens: principal point and focal length in pixels.
instance uniform vec4 sky_rotation = vec4(0.0, 0.0, 0.0, 1.0);
instance uniform vec3 sky_lens = vec3(975.0, 510.0, 1560.0);
uniform float sky_saturation : hint_range(0.0, 1.0) = 0.70;
uniform float star_speed = 0.55;
uniform float star_density = 0.93;
uniform float star_size = 1.25;
uniform sampler2D noise_tex : repeat_enable, filter_linear_mipmap;

vec2 hash22(vec2 p) {
    p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
    return fract(sin(p) * 43758.5453123);
}

// Keep stars within their cells so each layer needs only a single sample.
float star_layer(vec2 pixel, float cell_size, float density, float radius, float speed) {
    vec2 cell = pixel / cell_size;
    vec2 seed = hash22(floor(cell));
    vec2 offset = fract(seed * vec2(37.3, 83.7));
    vec2 delta = (fract(cell) - mix(vec2(.19), vec2(.81), offset)) * cell_size;
    float d = length(delta) / (star_size * radius);
    float intensity = smoothstep(1.0 - density, 1.0, seed.x);
    float twinkle = .68 + .32 * sin(TIME * speed + seed.y * 6.283);
    return (1.0 - smoothstep(.0, 1.55, d) + .17 * exp(-d * .67)) * intensity * twinkle;
}

// Soft streams of light, with finer filaments that follow each bend.
float ribbon(float along, float distance_to_band, float t) {
    vec2 uv = vec2(along * .77 - t, distance_to_band * 3.0);
    float warp = texture(noise_tex, uv + vec2(.11, .27)).r - .5;
    float d = distance_to_band + warp * .029;
    float threads = texture(noise_tex, vec2(uv.x, d * 19.0 + t * .35)).r;
    float core = exp(-abs(d) * 75.0);
    float haze = exp(-abs(d) * 9.0);
    return haze * .46 + (core * .30 + exp(-abs(d) * 24.0) * .57) * (.25 + threads * .95);
}

vec3 sky_direction(vec3 v) {
    vec3 q = sky_rotation.xyz;
    return v + 2.0 * cross(q, cross(q, v) + sky_rotation.w * v);
}

// Far intersection with a shell centered on the map, in units of the shell radius.
vec3 shell_direction(vec3 ray, float orbit_ratio) {
    float z = orbit_ratio * ray.z;
    float travel = sqrt(1.0 - orbit_ratio * orbit_ratio + z * z) - z;
    return sky_direction(ray * travel + vec3(0.0, 0.0, orbit_ratio));
}

// Blend world planes so stars do not jump at a longitude seam or stretch at a pole.
float star_field(vec3 direction, float scale, float cell, float density, float radius, float speed) {
    vec3 w = smoothstep(vec3(.44), vec3(.91), abs(direction));
    vec3 p = direction * scale;
    vec3 stars = vec3(
        star_layer(p.yz + sign(p.x) * vec2(71, 214), cell, density, radius, speed),
        star_layer(p.zx + sign(p.y) * vec2(36, 95), cell, density, radius, speed),
        star_layer(p.xy + sign(p.z) * vec2(132, 18), cell, density, radius, speed));
    return dot(w, stars) * inversesqrt(dot(w, w));
}

void fragment() {
    vec2 screen = UV * size - sky_lens.xy;
    vec3 ray = normalize(vec3(screen, -sky_lens.z));
    vec3 mist = shell_direction(ray, .71);
    vec3 far_sky = sky_direction(ray);
    float t = TIME * .005;
    vec2 p = mist.xy * .84;
    float field = texture(noise_tex, p * .75 + mist.z * vec2(.23, .41) + vec2(t, -.5 * t)).r;
    vec3 sky = vec3(.018, .036, .066) + vec3(.029, .053, .093) * field;

    // Curved bands on the inner shell. Vary their latitude on the far hemisphere.
    vec2 q = vec2(p.x - p.y, p.x + p.y) * .707107;
    float upper = -.29 - .13 * smoothstep(-.21, .18, q.x) + .40 * smoothstep(.13, .83, q.x);
    float lower = .39 - .25 * smoothstep(-.07, .65, -q.x) - .10 * smoothstep(.09, .38, q.x);
    q.y += .18 * (1.0 + mist.z) * q.x;
    float cyan = ribbon(q.x, q.y - upper, t) * exp(-9.0 * (q.x - .145) * (q.x - .145));
    float violet = ribbon(-q.x, q.y - lower, -t + .34) * exp(-5.2 * (q.x + .11) * (q.x + .11));
    sky += vec3(.048, .31, .40) * cyan + vec3(.156, .12, .34) * violet;
    float luma = dot(sky, vec3(.2126, .7152, .0722));
    sky = mix(vec3(luma), sky, sky_saturation);

    float dust = star_field(mist, 912.0, 17.0, 1.0 - star_density, .67, star_speed);
    float stars = star_field(far_sky, 1560.0, 51.0, (1.0 - star_density) * 4.0, 1.04, star_speed * 1.6);
    sky += vec3(.80, .90, 1.0) * (dust * .57 + stars * .88);
    sky *= 1.0 - .81 * smoothstep(.43, .73, abs(screen.x) / size.y);
    COLOR = vec4(sky, 1.0);
}
