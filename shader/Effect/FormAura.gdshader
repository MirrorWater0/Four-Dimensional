shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

uniform int form : hint_enum("Demon", "Sanctuary", "Shadow", "Void", "Echo");
// Driven by the owning node so the loop and the trigger flash respect battle pause.
uniform vec2 animation = vec2(0.0, 0.0);

float hash(float x) {
    return fract(sin(x * 91.573) * 12345.67);
}

float line(float d, float width) {
    return 1.0 - smoothstep(width, width + 0.007, abs(d));
}

float diamond(vec2 p, vec2 size) {
    vec2 q = abs(p) / size;
    return 1.0 - smoothstep(0.85, 1.1, q.x + q.y);
}

// Irregular lanes of embers, falling flecks or light motes, without particle nodes.
float drift(vec2 p, float t, float stretch) {
    float lane = floor(p.x * 10.0);
    float seed = hash(lane + 12.0);
    float age = fract(t * (0.22 + seed * 0.23) + seed * 5.0);
    vec2 q = vec2(fract(p.x * 10.0) - 0.5 - 0.21 * sin(t * 2.2 + lane),
        p.y - mix(0.78, -0.86, age));
    float w = 0.07 + seed * 0.10;
    return diamond(q, vec2(w, w * stretch)) * sin(PI * age);
}

// Carve two horns out of a rising flame, leaving hot, ragged seams along the inner edge.
vec4 demon(vec2 p, float t) {
    float h = (0.55 - p.y) / 1.34;
    float flow = h * 12.0 - t * 3.4 + sign(p.x);
    float heat = sin(flow) * 0.024 + sin(flow * 2.31) * 0.013;
    float center = 0.19 + h * 0.39 + 0.24 * sin(h * PI * 1.14);
    float x = abs(p.x) - center - heat * (1.0 - h);
    float taper = sin(PI * clamp(h, 0.0, 1.0));
    float horn = abs(x) - taper * (0.102 + heat);
    float tongue = abs(x + 0.18 * taper + heat) - 0.055 * taper;
    float d = min(horn, tongue + smoothstep(0.64, 0.82, h) * 0.08);
    float mask = smoothstep(0.0, 0.21, h) * (1.0 - smoothstep(0.93, 1.0, h));
    float ember = drift(p, t * 1.9, 0.33);
    float seam = line(d, 0.005) * (0.63 + 0.28 * sin(flow));
    vec3 fire = vec3(1.0, 0.055, 0.016) * (0.8 * exp(-abs(d) * 21.0) + 0.22 * exp(-abs(d) * 6.0))
        + vec3(1.0, 0.48, 0.15) * seam;
    float haze = exp(-abs(x) * 9.0) * smoothstep(0.68, 0.96, h) * (1.0 - smoothstep(0.94, 1.13, h));
    vec3 tips = vec3(0.46, 0.032, 0.01) * haze + vec3(1.0, 0.34, 0.08) * ember;
    return vec4(fire * mask + tips, step(d, 0.0) * mask * 0.89);
}

// Gilded tracery and a breathing, jade lancet window.
vec4 sanctuary(vec2 p, float t) {
    vec2 q = vec2(abs(p.x), p.y + 0.076);
    float arch = length(vec2(q.x + 0.27, min(q.y, 0.0))) - 0.83;
    float inner = length(vec2(abs(q.x - 0.32) + 0.11, min(q.y, 0.0))) - 0.33;
    float panel = 1.0 - smoothstep(0.0, 0.015, arch);
    float light = 0.76 + 0.18 * sin(t * 1.9 + q.y * 4.0);
    float glass = exp(-abs(arch) * 12.0) + 0.37 * panel + 0.48 * exp(-abs(inner) * 25.0);
    float trim = line(arch, 0.004) + 0.6 * line(arch + 0.044, 0.002)
        + 0.6 * line(inner, 0.003) * panel;
    vec2 jewel = q - vec2(0.56, -0.035 + 0.04 * sin(t * 2.0));
    float cross = diamond(jewel, vec2(0.032, 0.17)) + diamond(jewel, vec2(0.10, 0.031));
    cross += diamond(q - vec2(0.0, -0.70), vec2(0.048, 0.13));
    float fade = 1.0 - smoothstep(0.26, 0.82, q.y);
    vec3 mint = vec3(0.07, 0.94, 0.58) * glass * 0.48;
    vec3 gold = vec3(1.0, 0.82, 0.37) * (trim * 0.86 + cross * 1.45);
    return vec4((mint + gold) * fade * light + vec3(0.7, 1.0, 0.66) * drift(p, t, 0.22),
        (0.34 * panel + 0.35 * trim) * fade);
}

// A broken moon and slivers of its dark side falling across the silhouette.
vec4 shadow(vec2 p, float t) {
    vec2 q = p - vec2(-0.045, -0.12 + 0.04 * sin(1.7 * t));
    float moon = max(length(q) - 0.64, 0.61 - length(q - vec2(0.19, -0.16)));
    float a = atan(q.y, q.x + 0.00001);
    float r = length(q);
    float curl = sin(3.0 * a - 1.5 * t + r * 4.0);
    float edge = r - 0.73 - 0.054 * curl;
    float wisp = smoothstep(0.04, 1.0, curl) * exp(-abs(edge) * 58.0);
    float ice = line(moon, 0.004) * (0.55 + 0.42 * sin(a * 4.0 - t * 2.4));
    float cuts = sin(9.0 * a + r * 25.0 - 2.0 * t);
    float fragments = smoothstep(0.42, 0.9, cuts) * line(edge + 0.09, 0.018) * smoothstep(0.0, 0.4, q.y - q.x);
    vec3 blue = vec3(0.14, 0.32, 1.0) * (1.08 * exp(-abs(moon) * 18.0) + 0.73 * wisp);
    float flakes = drift(vec2(p.x + p.y * 0.24, -p.y), t, 0.37);
    return vec4(blue + vec3(0.36, 0.84, 1.0) * (ice + flakes + fragments), 0.94 * step(moon, 0.0));
}

// An off-center eclipse with a tilted accretion stream. Leave the lower half for Echo.
vec4 void_form(vec2 p, float t) {
    vec2 q = p - vec2(0.51 + 0.035 * sin(t * 1.43), -0.48 + 0.045 * cos(t * 1.76));
    float r = length(q);
    float a = atan(q.y, q.x + 0.00001);
    float rim = r - 0.185 - 0.009 * sin(3.0 * a - t * 3.2);
    float stream = sin(2.0 * a + 24.0 * r + t * 3.8);
    float spiral = smoothstep(0.23, 0.99, stream) * exp(-abs(r - 0.24) * 12.0);
    float disk = q.y + 0.36 * q.x + 0.03 * sin(q.x * 14.0 + t * 2.0);
    float lens = exp(-abs(disk) * 53.0 - abs(q.x) * 3.8);
    float dust = sin(8.0 * a + r * 18.0 + t * 3.8);
    float debris = smoothstep(0.85, 1.0, dust) * line(r - 0.30 - 0.04 * stream, 0.013);
    float outside = smoothstep(-0.015, 0.005, rim);
    vec3 purple = vec3(0.49, 0.065, 1.0) * (exp(-abs(rim) * 15.0) + spiral + lens * 1.8);
    float glint = line(rim, 0.004) * (0.67 + 0.31 * sin(a - 3.0 * t));
    return vec4(purple * outside + vec3(0.99, 0.53, 1.0) * (glint + 0.86 * debris),
        0.99 - 0.80 * outside - 0.19 * smoothstep(0.0, 0.23, rim));
}

// Paired resonators send two successive ripples through each side of the body.
vec4 echo_form(vec2 p, float t) {
    vec2 q = vec2(abs(p.x) - 0.46, p.y - 0.16 - 0.042 * sin(2.7 * t));
    float crystal = abs(q.x) * 1.85 + abs(q.y);
    float key = line(crystal - 0.115, 0.008) + diamond(q, vec2(0.029, 0.081));
    float wave = 0.0;
    float glow = 0.0;
    for (int i = 0; i < 2; i++) {
        float age = fract(t * 0.61 + float(i) * 0.5);
        float d = length(vec2(q.x + 0.09, q.y * 0.72)) - (0.18 + age * 0.34);
        float open = smoothstep(0.0, 0.09, q.x) * (1.0 - smoothstep(0.16, 0.43, abs(q.y)));
        float intensity = open * sin(PI * age);
        wave += line(d, 0.005) * intensity;
        wave += diamond(vec2(d, abs(q.y) - 0.21 - 0.05 * age), vec2(0.026, 0.064)) * intensity;
        glow += exp(-abs(d) * 27.0) * intensity;
    }
    vec3 pink = vec3(0.93, 0.18, 0.87) * (glow + exp(-crystal * 6.0));
    vec3 lilac = vec3(0.90, 0.67, 1.0) * (key + wave);
    return vec4(pink + lilac, 0.64 * (wave + line(crystal, 0.118)));
}

void fragment() {
    float t = animation.x;
    float pulse = animation.y;
    float appear = smoothstep(0.0, 0.26, t);
    vec2 p = (UV * 2.0 - 1.0) / (0.83 + 0.17 * appear + 0.055 * pulse);
    vec4 fx;
    if (form == 0) {
        fx = demon(p, t);
    } else if (form == 1) {
        fx = sanctuary(p, t);
    } else if (form == 2) {
        fx = shadow(p, t);
    } else if (form == 3) {
        fx = void_form(p, t);
    } else {
        fx = echo_form(p, t);
    }
    float crop = 1.0 - smoothstep(0.87, 0.99, max(abs(p.x), abs(p.y)));
    fx.rgb *= 0.78 + 0.68 * pulse;
    COLOR = vec4(fx.rgb * COLOR.rgb, min(1.0, fx.a)) * (crop * appear * COLOR.a);
}
