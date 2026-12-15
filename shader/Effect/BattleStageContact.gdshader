shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

#include "res://shader/Effect/BattleStageIndicator.gdshaderinc"

uniform float strength = 1.0;
uniform float selected = 0.0;
// Phase, span, outer phase offset, outer span.
uniform vec4 arcs = vec4(0.0, 2.25, 3.1415927, 2.25);
uniform vec2 outer_scale = vec2(1.18, 1.375);
// Inner alpha, outer alpha, line width, glow width.
uniform vec4 ring_style = vec4(0.0, 0.0, 2.0, 4.0);
uniform vec4 edge_tint : source_color = vec4(0.4, 0.63, 1.0, 1.0);

float stage_line(vec2 polar, float phase, float span, float width) {
	float radius = length(polar);
	float distance_px = abs(radius - STAGE_RING_RADIUS) / max(fwidth(radius), 0.001);
	float angle = atan(polar.y, polar.x + 0.00001);
	float core = 1.0 - smoothstep(max(width * 0.5 - 0.45, 0.0), width * 0.5 + 0.55, distance_px);
	float glow = 0.18 * (1.0 - smoothstep(0.0, max(0.01, width * 0.5 + ring_style.w * 0.7), distance_px));
	return max(core, glow) * stage_arc(angle, phase, span, 0.055);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float umbra = 0.52 * (1.0 - smoothstep(0.02, 0.37, r));
	float softness = 0.36 * (1.0 - smoothstep(0.13, 0.87, r));
	float width = max(1.3, ring_style.z) + selected * 0.6;
	float inner = stage_line(p, arcs.x, arcs.y, width) * ring_style.x;
	float outer = stage_line(p / stage_outer_scale(outer_scale), arcs.x + arcs.z, arcs.w, width * 0.8) * ring_style.y;
	float ring_alpha = clamp(max(inner, outer) * mix(1.0, 1.45, selected), 0.0, 1.0);
	float shadow_alpha = (umbra + softness) * (1.0 - ring_alpha);
	vec3 ring_color = mix(edge_tint.rgb * 1.15, edge_tint.rgb * 2.0 + vec3(0.08), selected);
	ALBEDO = (vec3(0.003, 0.006, 0.017) * shadow_alpha + ring_color * ring_alpha)
		/ max(shadow_alpha + ring_alpha, 0.0001);
	ALPHA = (shadow_alpha + ring_alpha) * strength;
}
