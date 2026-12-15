shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

#include "res://shader/Effect/BattleStageIndicator.gdshaderinc"

uniform vec4 arcs = vec4(0.0, 2.25, 3.1415927, 2.25);
uniform vec2 outer_scale = vec2(1.18, 1.375);
// Opacity, glow, height falloff, angular edge feather.
uniform vec4 wall_style = vec4(0.52, 0.42, 1.4, 0.012);
uniform vec4 wall_tint : source_color = vec4(0.4, 0.63, 1.0, 1.0);
uniform float screen_amount = 0.0;
uniform float rise = 0.0;
varying vec2 radial;

void vertex() {
	radial = VERTEX.xz;
	VERTEX.xz *= STAGE_RING_RADIUS * mix(vec2(1.0), stage_outer_scale(outer_scale), UV.x);
	VERTEX.y *= max(0.001, rise * (2.0 - rise));
}

void fragment() {
	float angle = atan(radial.y, radial.x + 0.00001);
	float phase = arcs.x + arcs.z * UV.x;
	float span = mix(arcs.y, arcs.w, UV.x);
	float mask = stage_arc(angle, phase, span, max(0.05, wall_style.w * TAU));
	if (mask <= 0.001) { discard; }
	float h = UV.y;
	float fade = pow(max(1.0 - h, 0.0), max(wall_style.z, 0.1));
	float filaments = 0.78 + 0.22 * sin(angle * 76.0 + h * 4.0);
	float rim = 1.0 - smoothstep(0.0, 0.055, h);
	ALBEDO = (wall_tint.rgb + vec3(0.025, 0.035, 0.05)) * (0.85 + wall_style.y + rim * 0.35);
	ALPHA = mask * (fade * filaments * 0.66 + rim * 0.34) * mix(1.0, 0.65, UV.x)
		* wall_style.x * wall_tint.a * screen_amount;
}
