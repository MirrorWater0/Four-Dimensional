shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, depth_prepass_alpha;

uniform sampler2D art : filter_linear, repeat_disable;
uniform float inverse_stage_exposure = 1.0;
varying float world_height;

void vertex() {
    world_height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
    vec4 ink = texture(art, UV);
    if (ink.a < 0.008 || world_height < -0.025) {
        discard;
    }
    // Recover straight linear RGB from the transparent HDR capture. Cancel only the
    // stage's exposure gain; keep the artwork's own modulation and hit effects.
    ALBEDO = max(ink.rgb / ink.a, vec3(0.0)) * inverse_stage_exposure;
    ALPHA = ink.a;
}
