shader_type canvas_item;
render_mode unshaded, blend_mix;

// 0..6 match LevelType; 7 is the concealed encounter, never the rolled type.
uniform int symbol : hint_range(0, 7) = 7;
uniform int previous_symbol : hint_range(0, 7) = 7;
uniform float change : hint_range(0.0, 1.0) = 1.0;
uniform vec4 ring_color : source_color = vec4(0.76, 0.83, 0.87, 1.0);
uniform float available : hint_range(0.0, 1.0) = 0.0;
uniform float hover : hint_range(0.0, 1.0) = 0.0;
uniform float completed : hint_range(0.0, 1.0) = 0.0;
uniform float glint_phase = 0.0;
uniform bool echo_only = false;
uniform bool legend = false;

float seg(vec2 p, vec2 a, vec2 b) {
    vec2 v = b-a;
    return length(p-a-v*clamp(dot(p-a,v)/dot(v,v),0.0,1.0));
}
float chevron(vec2 p) { return seg(vec2(abs(p.x),p.y), vec2(0,-5), vec2(11,4)); }
float glyph(vec2 p, int id, float pen) {
    vec2 q = vec2(abs(p.x),p.y);
    float d;
    if (id == 7) { // Open hook with a separate round point. No emoji/font dependency.
        vec2 h = p-vec2(0,-6);
        d = h.x < 0.0 && h.y > 0.0 ? min(length(h-vec2(-8,0)),length(h-vec2(0,8))) : abs(length(h)-8.0);
        d = min(d,seg(p,vec2(0,2),vec2(0,6)))-pen*1.20;
        return min(d,length(p-vec2(0,12))-pen*1.40);
    } else if (id == 0) { // Battle: a single drawn blade, guard and grip.
        vec2 s = vec2((p.x+p.y)*0.7071,(p.y-p.x)*0.7071);
        vec2 k = vec2(abs(s.x),s.y);
        d = min(seg(k,vec2(0,-16),vec2(3.2,-9)),seg(k,vec2(3.2,-9),vec2(3.2,5)));
        d = min(d,seg(s,vec2(-7,6),vec2(7,6)));
        d = min(d,seg(s,vec2(0,6),vec2(0,14)));
    } else if (id == 1) { // Event: concave four-point star.
        q = abs(p);
        d = min(seg(q,vec2(0,15),vec2(3.6,4.4)),seg(q,vec2(3.6,4.4),vec2(13,0)));
    } else if (id == 2) { // Shop: roof, scalloped valance and open doorway.
        d = min(seg(q,vec2(0,-11),vec2(9,-11)),seg(q,vec2(9,-11),vec2(13,-2)));
        vec2 arch = vec2(mod(p.x+13.0,8.667)-4.3335,p.y+2.0);
        if (q.x <= 13.0 && p.y >= -2.0) d = min(d,abs(length(arch)-4.3335));
        d = min(d,seg(q,vec2(10,2),vec2(10,12)));
        d = min(d,seg(q,vec2(5,12),vec2(10,12)));
    } else if (id == 3) { // Elite: stacked officer's chevrons.
        d = min(chevron(p+vec2(0,5)),chevron(p-vec2(0,4)));
    } else if (id == 4) { // Boss: three-point crown and separate base.
        d = min(seg(q,vec2(0,-13),vec2(6,-3)),seg(q,vec2(6,-3),vec2(14,-9)));
        d = min(d,seg(q,vec2(14,-9),vec2(10,7)));
        d = min(d,seg(q,vec2(0,7),vec2(10,7)));
        d = min(d,seg(p,vec2(-8,12),vec2(8,12)));
    } else if (id == 5) { // Rest: crescent, with a sheltered star.
        d = max(length(p-vec2(-1,0))-13.0, 12.0-length(p-vec2(5,-5)));
        return min(d, (abs(p.x-9.0)+abs(p.y+9.0)-3.4)*0.7071);
    } else { // Treasure: cut gem with an unbroken facet line.
        d = min(seg(q,vec2(0,-10),vec2(8,-10)),seg(q,vec2(8,-10),vec2(14,-3)));
        d = min(d,seg(q,vec2(14,-3),vec2(0,13)));
        d = min(d,seg(q,vec2(0,-3),vec2(14,-3)));
    }
    return d-pen;
}
float coverage(float d,float aa) { return 1.0-smoothstep(-aa,aa,d); }

void fragment() {
    vec2 p = (UV-0.5)*(legend ? 34.0 : 48.0);
    float px = max(fwidth(p.x), fwidth(p.y));
    float aa = max(0.5*px,0.12);
    float revealed = (!legend && !echo_only && symbol != 7) ? 1.0 : available;
    float pen = max(1.05+0.25*revealed+0.25*hover,0.58*px);
    vec2 body = p/((symbol == 7 && !legend ? 0.68 : 1.0)+0.085*hover);
    float mark = coverage(glyph(body,symbol,pen),aa);
    if (change < 1.0 && symbol != previous_symbol) {
        float wipe = 1.0-smoothstep(-2.0,2.0,body.x+0.45*body.y-mix(-24.0,24.0,change));
        mark = mix(coverage(glyph(body,previous_symbol,pen),aa),mark,wipe);
    }
    vec3 ink = mix(ring_color.rgb, vec3(0.89,0.94,0.96),legend ? 0.12 : 0.43+0.16*hover);
    float backing = 0.0;
    float alpha = mark;
    if (!legend && !echo_only) {
        // Composite with the glyph so the nearer icon covers rear strokes without toggling visibility.
        backing = symbol == 7 ? 1.0-smoothstep(9.0,13.0,length(p)) : 1.0-smoothstep(15.0,21.5,length(p));
        float reach = mix(22.5,18.6,hover);
        vec2 k = abs(p);
        float bracket = min(seg(k,vec2(reach-4.2,reach-5.0),vec2(reach,reach-5.0)),seg(k,vec2(reach,reach-5.0),vec2(reach,reach-9.0)));
        alpha = max(alpha, coverage(bracket-0.68,aa)*hover*0.86);
        // An available stop has a short footline. On completion it gives way to a check.
        float foot = coverage(seg(p,vec2(-3,17.8),vec2(3,17.8))-0.8,aa);
        alpha = max(alpha,foot*available*(1.0-completed));
        vec2 c = p-vec2(13,15);
        float checkmark = min(seg(c,vec2(-4,0),vec2(-1,3)),seg(c,vec2(-1,3),vec2(5,-3)));
        float draw_on = 1.0-smoothstep(-aa,aa,c.x-mix(-6.5,7.0,completed));
        float tick = coverage(checkmark-1.08,aa)*draw_on*smoothstep(0.0,0.24,completed);
        alpha = max(alpha,tick);
        backing = max(backing,coverage(length(c)-6.2,aa)*completed);
        ink *= mix(0.96,1.0,max(revealed,hover));
        if (completed > 0.0) {
            float phase = fract(TIME / 5.0 + glint_phase);
            float sweep = 1.0-smoothstep(0.0,5.0,abs(p.x+0.38*p.y-mix(-26.0,26.0,phase*5.0)));
            float pulse = sin(completed*3.14159);
            ink = mix(ink, vec3(0.60,0.97,1.0), tick*0.94);
            ink += vec3(0.28,0.54,0.62)*(sweep*0.55*completed + pulse);
        }
    }
    float total = alpha + backing*(1.0-alpha);
    vec3 rgb = (ink*alpha + vec3(0.028,0.075,0.165)*backing*(1.0-alpha))/max(total,0.0001);
    COLOR *= vec4(rgb,total*ring_color.a);
}
