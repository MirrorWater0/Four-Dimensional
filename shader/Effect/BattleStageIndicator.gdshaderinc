// Shared polar coordinates: ground arcs and the light screens above them must stay in phase.
const float STAGE_RING_RADIUS = 0.68;

vec2 stage_outer_scale(vec2 scale) {
	return clamp(scale, vec2(0.50), vec2(1.42));
}

float stage_arc(float angle, float start, float span, float feather) {
	if (span <= 0.0) { return 0.0; }
	if (span >= TAU - 0.001) { return 1.0; }
	float arc_angle = mod(angle - start, TAU);
	float edge = min(max(feather, 0.001), span * 0.5);
	return smoothstep(0.0, edge, arc_angle) * (1.0 - smoothstep(span - edge, span, arc_angle));
}
