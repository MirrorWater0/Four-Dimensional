shader_type canvas_item;
render_mode unshaded;

uniform vec4 ivory : source_color = vec4(1.0, 0.976, 0.91, 1.0);
uniform vec4 gold : source_color = vec4(0.949, 0.839, 0.6, 1.0);
uniform vec4 bronze : source_color = vec4(0.725, 0.545, 0.318, 1.0);
uniform vec4 ink : source_color = vec4(0.188, 0.165, 0.196, 1.0);
uniform vec4 fill_color : source_color = vec4(0.74, 0.92, 1.0, 1.0);
uniform vec4 fracture_color : source_color = vec4(0.82, 0.22, 0.25, 1.0);
uniform bool target_tip = false;
uniform float open_amount = 0.0;
uniform float blocked_amount = 0.0;
uniform float press_amount = 0.0;
uniform float burst_amount = 0.0;
uniform vec2 shard_center = vec2(-0.7, 32.6);

varying vec2 local_point;

void vertex() {
    // The Control's origin stays at the hotspot, including when it rotates.
    if (!target_tip) {
        VERTEX -= vec2(24.0, 4.0);
    }
    local_point = VERTEX;
}

float coverage(float edge) {
    float aa = max(0.35, fwidth(edge) * 0.5);
    return smoothstep(-aa, aa, edge);
}

void fragment() {
    // Arrow geometry ends at the right edge of its rect, not at its center.
    vec2 p = target_tip ? vec2((UV.y - 0.5) * 24.0, (1.0 - UV.x) * 27.0) : local_point;
    p /= 1.0 - 0.08 * press_amount + 0.035 * burst_amount;
    float opening = target_tip ? 1.0 : open_amount * (1.0 - press_amount);
    float energy = min(opening, 1.0);
    vec3 light = mix(fill_color.rgb, fracture_color.rgb, blocked_amount);
    float split = opening * 1.45 + burst_amount * 1.2;
    float side = step(0.0, p.x);
    float shoulder = mix(18.0, 15.5, side);
    float spread = smoothstep(0.0, shoulder, p.y);
    float x = abs(p.x) - spread * split;
    float width = mix(8.8, 7.0, side);
    float front = (p.y * width / shoulder - x) * 0.9;
    float back = (26.0 - p.y - x * (26.0 - shoulder) / width) * 0.68;
    float rim = min(front, back);
    float seam = x + 2.0 * (1.0 - smoothstep(2.0, 12.0, p.y));
    float body = min(rim, seam);

    // A diagonal pavilion and a narrow bevel catch light on opposite faces.
    float cut = coverage(p.y - 12.0 - (shoulder - 12.0) * x / width);
    vec3 upper = mix(ivory.rgb, gold.rgb, side);
    vec3 lower = mix(gold.rgb, bronze.rgb, side);
    vec3 face = mix(upper, lower, cut);
    face = mix(face, mix(ivory.rgb, light, 0.72), energy * (target_tip ? 0.8 : 0.24));
    face = mix(face, vec3(dot(face, vec3(0.3, 0.59, 0.11))) * 0.68, blocked_amount);
    face = mix(face, ivory.rgb, 0.48 * coverage(2.0 - front) + 0.28 * burst_amount);
    vec3 rgb = mix(ink.rgb, face, coverage(body - 1.2));
    float alpha = coverage(body);

    float crack = abs(p.x + blocked_amount * (1.3 - abs(p.y - 14.0) * 0.32));
    float core = coverage(0.85 - crack) * coverage(rim - 1.1) * smoothstep(4.0, 12.0, p.y);
    core *= max(energy, blocked_amount);
    rgb = mix(rgb, light, core);
    alpha = max(alpha, core);

    if (!target_tip) {
        vec2 q = local_point - shard_center - vec2(0.0, 0.65 * sin(TIME * 2.4));
        float shard = (1.0 - abs(q.x) / 3.4 - abs(q.y) / 5.2) * 2.85;
        vec3 tint = mix(gold.rgb, light, max(energy, blocked_amount));
        vec3 facet = mix(tint, ivory.rgb, 0.63 * coverage(-q.x - 0.3 * q.y));
        rgb = mix(rgb, mix(ink.rgb, facet, coverage(shard - 1.0)), coverage(shard));
        alpha = max(alpha, coverage(shard));
    }
    COLOR = vec4(rgb, alpha);
}
