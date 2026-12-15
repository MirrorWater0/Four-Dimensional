shader_type spatial;
render_mode unshaded, cull_back;

// Orthographic specimen camera. The clear aperture is alpha-composited over
// the game; only opaque objects inside this small viewport can be refracted.
uniform sampler2D instrument : hint_screen_texture, repeat_disable, filter_linear;
const float IOR = 1.54;
// Planes come from this mesh's flat faces; different cuts share one optical shader.
uniform vec4 planes[24];
uniform int plane_count;
varying vec3 surface_pos;
varying mat3 to_eye;
varying float stone_scale;
void vertex() {
    surface_pos = VERTEX;
    stone_scale = length(MODELVIEW_MATRIX[0].xyz);
    to_eye = mat3(normalize(MODELVIEW_MATRIX[0].xyz), normalize(MODELVIEW_MATRIX[1].xyz), normalize(MODELVIEW_MATRIX[2].xyz));
}

vec4 exit_face(vec3 p, vec3 ray, vec3 front_normal, out float edge_distance) {
    float t_min=8.0;
    vec3 back=-front_normal;
    edge_distance=8.0;
    for(int i=0;i<plane_count;i++) {
        vec3 n=planes[i].xyz;
        float gap=max(0.,planes[i].w-dot(n,p));
        if(dot(n,front_normal)<.998) edge_distance=min(edge_distance,gap);
        float den=dot(n,ray);
        if(den>.0001) {
            float t=gap/den;
            if(t<t_min) { t_min=t; back=n; }
        }
    }
    return vec4(back,t_min);
}
float panel(vec3 d,vec3 aim,vec3 along,float w,float h) {
    vec3 center=normalize(aim);
    vec3 x=normalize(cross(along,center)), y=cross(center,x);
    vec2 uv=abs(vec2(dot(d,x),dot(d,y))/max(.001,dot(d,center)));
    return (1.-smoothstep(w*.62,w,uv.x))*(1.-smoothstep(h*.72,h,uv.y))*step(.001,dot(d,center));
}
vec3 studio(vec3 d) {
    float strip=panel(d,vec3(-.72,.18,.68),vec3(.18,1.,0.),.14,1.8);
    float window=panel(d,vec3(.73,.41,.5),vec3(-.35,1.,0.),.43,.86);
    float silk=panel(d,vec3(.21,.82,-.55),vec3(1.,.13,0.),.3,1.25);
    float pin=panel(d,vec3(-.58,-.56,-.60),vec3(.6,1.,0.),.09,.95);
    float broad=pow(max(0.,dot(d,normalize(vec3(-.8,.6,.05)))),2.5);
    float ribbon=panel(d,vec3(.64,-.21,-.74),vec3(.12,1.,0.),.16,2.1);
    float gradient=.035+.18*smoothstep(-.45,.9,d.y);
    return vec3(.74,.88,1.)*(gradient+broad*.66)+vec3(.93,.96,1.)*ribbon+vec3(.91,.97,1.)*strip + vec3(.65,.76,.84)*window + vec3(.72,.80,.87)*silk + vec3(.91,.84,.76)*pin;
}
void fragment() {
    vec3 n=normalize(NORMAL), incident=vec3(0.,0.,-1.);
    vec3 bent=transpose(to_eye)*refract(incident,n,1./IOR);
    float edge_distance;
    vec4 hit=exit_face(surface_pos,normalize(bent),transpose(to_eye)*n,edge_distance);
    vec3 rear=normalize(to_eye*hit.xyz), in_ray=normalize(to_eye*bent);
    float f=.046 + .954*pow(1.-clamp(n.z,0.,1.),5.);
    float ca=clamp(dot(rear,in_ray),0.,1.);
    float critical=1.-smoothstep(.0,.10,1.-IOR*IOR*(1.-ca*ca));
    vec3 front=studio(reflect(incident,n));
    vec3 inside=studio(reflect(in_ray,rear));
    // Energy is accumulated premultiplied, then returned as straight alpha.
    vec3 light=front*(.44+.60*f) + inside*(.32+.54*critical);
    float dist=min(hit.w*stone_scale,3.2);
    vec2 displaced=SCREEN_UV + vec2(in_ray.x,-in_ray.y)*dist*vec2(.19,.21);
    vec3 ring=textureLod(instrument,clamp(displaced,vec2(.001),vec2(.999)),0.).rgb;
    light += ring*(1.-f)*.66;
    float edge=pow(1.-clamp(n.z,0.,1.),2.4);
    light+=vec3(.012,.025,.033)*dist*.50+vec3(.32,.41,.46)*edge;
    // A hairline of polished glass catches light at real edges, not across a face.
    float width=max(fwidth(edge_distance),.001);
    float edge_flash=1.-smoothstep(.002,.002+width,edge_distance);
    light+=edge_flash*(.05+.11*max(front.r,inside.r))*vec3(.84,.95,1.);
    float power=max(light.r,max(light.g,light.b));
    float alpha=clamp(.075 + .045*dist+.24*critical+.18*edge+power*.86, .08,.98);
    ALBEDO=light/alpha; ALPHA=alpha;
}
