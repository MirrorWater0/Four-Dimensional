shader_type canvas_item;
render_mode unshaded;

// Local design pixels, shared by both 48 x 48 transparent drawing surfaces.
uniform bool is_core = false;
uniform float reveal : hint_range(0.0, 1.0) = 0.0;
// Panel ownership, independent of the transient hover / press poses.
uniform float engaged : hint_range(0.0, 1.0) = 0.0;
uniform float pressure : hint_range(0.0, 1.0) = 0.0;
uniform float strike : hint_range(0.0, 1.0) = 0.0;
varying vec4 inherited_tint;
void vertex() { inherited_tint = COLOR; }

vec2 turn(vec2 p, float a) {
    float c = cos(a), s = sin(a);
    return vec2(c*p.x-s*p.y, s*p.x+c*p.y);
}
float segment(vec2 p, vec2 a, vec2 b) {
    vec2 d = b-a;
    return length(p-a-d*clamp(dot(p-a,d)/dot(d,d),0.0,1.0));
}
float ink(float d, float half_width, float aa) {
    return 1.0-smoothstep(half_width-aa,half_width+aa,d);
}
// Accumulate premultiplied layers, convert back for canvas_item blend_mix at the end.
vec4 over(vec4 under, vec3 hue, float alpha) {
    return vec4(hue*alpha,alpha) + under*(1.0-alpha);
}
vec4 lens(vec2 p, float aa) {
    float open = reveal;
    float flash = sin(PI*strike);
    vec2 shell = turn(p, -open*0.36+engaged*PI/6.0);
    float dist = 100.0;
    // Three articulated pieces. Their silhouette is one hexagon at rest.
    for (int i=0; i<3; i++) {
        vec2 q = turn(shell, -TAU*float(i)/3.0) - vec2(0.0,-3.1*open);
        vec2 left=vec2(-10.0,-5.77), tip=vec2(0.0,-11.55), right=vec2(10.0,-5.77);
        // Each hexagonal petal bends into a separate arc of the active astrolabe.
        float radius = 13.0 + open;
        float flank = mix(PI/3.0, PI*0.265, engaged);
        vec2 prev = mix(left, turn(vec2(0.0,-radius),-flank),engaged);
        for (int j=1; j<=6; j++) {
            float t=float(j)/6.0;
            vec2 hinge = t<0.5 ? mix(left,tip,2.0*t) : mix(tip,right,2.0*t-1.0);
            vec2 next_point = mix(hinge,turn(vec2(0.0,-radius),mix(-flank,flank,t)),engaged);
            dist=min(dist,segment(q,prev,next_point));
            prev=next_point;
        }
        vec2 stem = mix(tip, vec2(0.0,-radius), engaged);
        dist = min(dist,segment(q,stem,stem+vec2(0.0,mix(3.55,1.9,engaged))));
    }
    vec4 result = over(vec4(0.0),mix(vec3(0.70,0.80,0.84),vec3(0.75,0.94,0.98),open),ink(dist,0.76,aa));
    vec2 core = turn(p, open*PI*0.27);
    // Pull in the diagonal shoulders of the jewel to cut a four-pointed star.
    vec2 wedge=abs(core);
    vec2 folded=vec2(max(wedge.x,wedge.y),min(wedge.x,wedge.y));
    float diamond=segment(folded,vec2(mix(6.2,8.0,engaged),0.0),vec2(mix(3.1,1.85,engaged)));
    result = over(result,mix(vec3(0.74,0.88,0.91),vec3(1.0,0.83,0.58),engaged),ink(abs(diamond),0.68,aa));
    float seed = (abs(core.x)+abs(core.y)-2.4)*0.7071;
    result = over(result,vec3(0.76,0.91,0.94),1.0-smoothstep(-aa,aa,seed));
    // Long horizontal lens ray, shorter vertical spike; the intersection stays white-hot.
    float light = clamp(engaged*0.42+reveal*0.78+pressure*0.32+flash,0.0,1.0);
    float reach = 7.0+open*9.0+flash*6.0;
    vec2 a = abs(p);
    float ray = exp(-a.y*1.85)*pow(max(0.0,1.0-a.x/reach),1.3)
              + exp(-a.x*2.0)*pow(max(0.0,1.0-a.y/(reach*0.76)),1.4);
    float halo = exp(-dot(p,p)/(14.0+flash*17.0));
    vec3 accent = mix(vec3(0.44,0.86,0.99),vec3(1.0,0.79,0.48),max(engaged,max(pressure,flash)));
    result = over(result,accent,light*(0.36*halo+0.23*exp(-length(p)*0.16)));
    result = over(result,mix(accent,vec3(1.0),0.72),clamp(ray*light*1.65,0.0,1.0));
    return result;
}
vec4 deck(vec2 p, float aa) {
    vec4 result = vec4(0.0);
    float flash = sin(PI*strike);
    for (int i=0;i<3;i++) {
        float k = float(i);
        float fan = smoothstep(0.075*(2.0-k),0.78+0.10*(2.0-k),reveal);
        vec2 pivot = vec2(-3.6+k*2.5,5.0+k*0.7);
        vec2 stacked_pivot = pivot + vec2((k-1.0)*2.9*fan,-2.7*fan*k*0.5);
        // In the open register the covers stand apart, with the centre leaf raised.
        float side = k-1.0;
        vec2 register_pivot = vec2(side*(12.1+fan), 2.2+abs(side)*3.8);
        float angle = mix(-0.24+0.12*k+side*0.42*fan,side*(0.10+0.12*fan),engaged);
        vec2 q = turn(p-mix(stacked_pivot,register_pivot,engaged),-angle)+vec2(0.0,5.1);
        vec2 box = abs(q)-mix(vec2(5.8,8.3),vec2(4.55,7.4+1.5*(1.0-abs(side))),engaged);
        float sdf = length(max(box,vec2(0.0)))+min(max(box.x,box.y),0.0)-0.95;
        result = over(result,vec3(0.12,0.16,0.19),1.0-smoothstep(-aa,aa,sdf));
        float edge = ink(abs(sdf),0.69,aa);
        vec3 paper = mix(vec3(0.56,0.67,0.71),vec3(0.82,0.90,0.92),k*0.5);
        paper = mix(paper,vec3(1.0,0.89,0.70),pressure*0.55);
        result = over(result,mix(paper,vec3(0.98,0.82,0.60),engaged*(1.0-abs(side))),edge);
        float index_mark = i==1 ? (abs(q.x)+abs(q.y)-2.8)*0.7071 : segment(q,vec2(-2.3,2.0),vec2(2.3,2.0));
        result = over(result,vec3(0.93,0.83,0.66),engaged*ink(abs(index_mark),0.58,aa));
        if (i==2) {
            float facet = (abs(q.x)+0.82*abs(q.y)-3.1)*0.77;
            result = over(result,vec3(0.72,0.87,0.91),(1.0-engaged)*ink(abs(facet),0.62,aa));
            // A single moving reflection on entry, then one warm edge glint on release.
            float sweep = exp(-pow(abs(q.x+0.62*q.y-mix(-16.0,16.0,reveal))*0.40,2.0))*sin(PI*reveal);
            float glint = exp(-pow(abs(q.y-mix(-11.0,11.0,strike))*0.30,2.0))*flash;
            result = over(result,vec3(1.0,0.88,0.67),clamp((sweep+glint)*(0.18+0.82*edge)*(1.0-smoothstep(0.1,1.8,sdf)),0.0,1.0));
        }
    }
    return result;
}
void fragment() {
    // Move only the artwork. The hit area never follows the hover or tap.
    float tap = sin(PI * strike);
    float lift = reveal * (1.0 - pressure);
    float size = 1.0 + 0.055 * lift - 0.115 * pressure + 0.05 * tap;
    vec2 p = ((UV - 0.5) * 48.0 + vec2(0.0, 1.6 * lift + tap)) / size;
    float aa = clamp(fwidth(p.x)*0.55,0.28,1.25);
    vec4 paint;
    if (is_core) { paint = lens(p,aa); } else { paint = deck(p,aa); }
    float focus = max(engaged, lift);
    float halo = exp(-dot(p, p) * 0.006) * (0.15 * focus + 0.18 * tap);
    vec3 glow = mix(vec3(0.55, 0.87, 1.0), vec3(1.0, 0.76, 0.42), max(tap, engaged));
    paint.rgb *= 1.0 + 0.22 * lift;
    paint = over(vec4(glow * halo, halo), paint.rgb / max(paint.a, 0.0001), paint.a);
    COLOR = vec4(paint.rgb/max(paint.a,0.0001),paint.a)*inherited_tint;
}
