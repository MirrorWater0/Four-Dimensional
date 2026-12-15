shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 tint : source_color;
uniform float phase;
varying vec3 local;

mat2 turn(float angle) {
    float c = cos(angle), s = sin(angle);
    return mat2(vec2(c, s), vec2(-s, c));
}

void vertex() {
    local = VERTEX;
    mat2 yaw = turn(TIME * (TAU / 6.0));
    mat2 pitch = turn(.29);
    VERTEX.xz = yaw * VERTEX.xz;
    NORMAL.xz = yaw * NORMAL.xz;
    VERTEX.yz = pitch * VERTEX.yz;
    NORMAL.yz = pitch * NORMAL.yz;
}

void fragment() {
    vec3 n = normalize(NORMAL);
    vec3 tone = tint.rgb;
    vec3 ice = vec3(.74, .88, 1.0);
    float key = max(dot(n, normalize(vec3(-.52, .73, .46))), 0.0);
    float rim = pow(1.0 - abs(n.z), 3.0);
    float spec = pow(max(dot(n, normalize(vec3(-.40, .33, .85))), 0.0), 24.0);
    // Two studio strip lights break up long metal sides as the device turns.
    vec3 ref = reflect(vec3(0.0, 0.0, -1.0), n);
    float stripe = abs(ref.x + .34 * ref.y + .12 * local.y);
    float strip = 1.0 - smoothstep(.03, .24, abs(stripe - .68));
    float top = smoothstep(-1.5, 1.5, local.y);
    float pulse = .5 + .5 * sin(2.94 * TIME + phase);
    int finish = int(round(UV.x));
    vec3 col;
    if (finish == 1) { // Translucent-looking, saturated facets, opaque in the icon mask.
        col = tone * (.50 + .55 * key + .45 * top + .19 * pulse);
        col += mix(tone, ice, .36) * (.28 * strip + .64 * spec + .55 * rim);
    } else if (finish == 2) {
        col = mix(ice, tone, .065) * (.20 + .56 * key + .15 * top + .45 * strip + .6 * spec);
    } else if (finish == 3) {
        col = vec3(.014, .022, .04) * (.55 + key) + ice * (.068 * strip + .13 * spec);
    } else if (finish == 4) {
        col = mix(vec3(1.0), tone, .28 - .12 * pulse);
    } else {
        col = tone * (.085 + .58 * key + .14 * top) + ice * (.075 * strip + .37 * spec);
    }
    ALBEDO = col + mix(ice, tone, .48) * (.22 * rim);
}
