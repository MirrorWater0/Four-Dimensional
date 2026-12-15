shader_type spatial;
render_mode unshaded,cull_disabled,fog_disabled;
uniform sampler2D reflected_world : filter_linear,repeat_disable;
uniform vec3 body=vec3(.027,.047,.103);uniform float reflectance=.68;
uniform float motion_strength = 0.0;
varying vec3 wp;
#include "res://asset/Environment/AstralSanctum/Realtime/Grain.gdshaderinc"

void vertex(){wp=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;}
void fragment(){vec2 pos=wp.xz;float n=fbm(vec3(pos*.66,1.1));vec2 ripple=vec2(noise3(vec3(pos*2.3,1.2)),noise3(vec3(pos*3.2,3.2)))-.5;
// Move only the reflection sample; the court and character positions stay fixed.
vec2 wave=sin(vec2(dot(pos,vec2(.72,1.35))-TIME*.78,dot(pos,vec2(-.93,.59))+TIME*.59));
// Fade unresolved ripple frequencies near the horizon rather than jittering reflected silhouettes.
float span = max(length(dFdx(pos)), length(dFdy(pos)));
ripple *= 1.0 - smoothstep(0.35, 1.25, span * 3.2);
ripple += wave * (motion_strength * 0.48) * (1.0 - smoothstep(0.4, 2.0, span));
vec2 uv=vec2(SCREEN_UV.x,1.-SCREEN_UV.y)+ripple*vec2(.0027,.0043);vec2 px=1./vec2(textureSize(reflected_world,0));uv=clamp(uv,px,vec2(1.)-px);
// Polished pools reflect cleanly; dry, worn areas spread and lose some reflection.
float wear = smoothstep(.34,.68,n);
px *= mix(.7,2.7,wear);
vec3 refl=texture(reflected_world,uv).rgb*.52;
refl+=.12*(texture(reflected_world,uv+vec2(px.x,0)).rgb+texture(reflected_world,uv-vec2(px.x,0)).rgb+texture(reflected_world,uv+vec2(0,px.y)).rgb+texture(reflected_world,uv-vec2(0,px.y)).rgb);
float f=pow(1.-clamp(abs(dot(normalize(VIEW),normalize(NORMAL))),0.,1.),3.);ALBEDO=body*(.66+.84*n)+refl*mix(.24,reflectance,f)*mix(1.,.76,wear)*vec3(.60,.69,.84);}
