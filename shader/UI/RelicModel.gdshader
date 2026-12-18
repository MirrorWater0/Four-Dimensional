shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled, depth_draw_never;

uniform float phase = 0.0;
uniform int form = 0;
varying vec3 projected;
varying float clock_angle;

mat2 plane(float a) {
    return mat2(vec2(cos(a),sin(a)),vec2(-sin(a),cos(a)));
}

// Lattice motion tags are packed by tools/art_source/relic_models/build.py.
// Transform both centerlines and prism normals when a component spins.
void animate_cell(inout vec3 p, inout vec3 edge, float tag, float t) {
    int mode = int(round(tag / 16.0));
    float arg = tag - float(mode)*16.0;
    if (mode == 1 || mode == 2) {
        mat2 turn = plane(t*0.5*arg);
        if (mode == 1) {
            p.xz = turn*p.xz;
            edge.xz = turn*edge.xz;
        } else {
            p.xy = turn*p.xy;
            edge.xy = turn*edge.xy;
        }
    } else if (mode == 3) {
        p.y += 0.195*sin(2.0*t-arg);
    } else if (mode == 4) {
        p *= 0.91+0.21*smoothstep(-0.68,0.92,cos(t));
    } else if (mode == 5) {
        p *= 0.89+0.16*pow(0.5+0.5*cos(2.0*t+arg),3.0);
    } else if (mode == 6) {
        float bloom = 0.5+0.5*cos(t);
        p.xz = plane(0.5*t+0.36*p.y)*p.xz;
        p.xz *= 0.73 + 0.28*bloom;
        p.y += 0.29*(1.0-bloom)*length(p.xz);
    } else if (mode == 7) {
        float unfold = 0.5-0.5*cos(t-0.73*abs(arg));
        p.y += arg*0.24*unfold*p.x;
        p.z += 0.19*abs(arg)*(unfold-0.5);
    } else if (mode == 8) {
        p += vec3(0.148,0.246,0.19)*arg*(0.5+0.5*cos(2.0*t));
    } else if (mode == 9) {
        p.z += 0.29*sin(2.0*t-1.14*p.x+0.33*p.y);
    } else if (mode == 10) {
        mat2 orbit = plane(t*(arg-0.5));
        p.xz = orbit*p.xz;
        edge.xz = orbit*edge.xz;
        p.xy = plane(t+arg)*p.xy;
        edge.xy = plane(t+arg)*edge.xy;
    } else if (mode == 11) {
        // Infinite Engine's two pinions turn in opposite directions on offset axles.
        vec2 axle = vec2(arg, 0.0);
        mat2 spin = plane(t*sign(arg));
        p.xy = axle + spin*(p.xy-axle);
        edge.xy = spin*edge.xy;
    }
    p.xz = plane(-0.37)*p.xz;
    edge.xz = plane(-0.37)*edge.xz;
    p.yz = plane(0.39)*p.yz;
    edge.yz = plane(0.39)*edge.yz;
}

void vertex() {
    float t = TIME*(TAU/6.0)+phase;
    clock_angle = t;
    float w = form == 5 ? 0.0 : UV.x;
    float thickness = UV2.y;
    vec3 offset = NORMAL*thickness;
    // Undo the rest projection saved in the GLB. The prism offsets are applied
    // after projection so the cage and its glass share exactly the same points.
    vec3 p = (VERTEX-NORMAL*thickness)*((3.3-w)/2.8);
    bool core = round(UV.y)==2.0 || round(UV.y)==5.0;
    vec4 q = vec4(p,w);
    if (form == 0) {
        if (core) {
            q.xz = plane(t)*q.xz;
            q.x *= 0.85+0.38*cos(2.0*t);
        }
        q.yw = plane(0.58*sin(t))*q.yw;
        q.yz = plane(0.27)*q.yz;
        q.xz = plane(-0.18)*q.xz;
    } else if (form == 1) {
        if (core) {
            q.xyz *= 0.82+0.24*pow(0.5+0.5*cos(3.0*t),3.0);
        } else {
            q.xz = plane(0.40*sin(t)*sign(p.y))*q.xz;
            q.w += 0.38*cos(2.0*t)*sign(abs(p.y)-1.25);
        }
        q.yz = plane(0.39)*q.yz;
        q.xy = plane(-0.39)*q.xy;
        q.xyz *= 1.16;
    } else if (form == 2) {
        if (!core) {
            q.xz = plane(sign(w)*0.47*sin(t))*q.xz;
            q.w = sign(w)*0.52*cos(t);
        }
        q.yz = plane(0.48)*q.yz;
        q.xz = plane(0.56)*q.xz;
        q.xyz *= 1.06;
    } else if (form == 3) {
        // Each rigid cube slides along its space diagonal. Spin around the
        // local Y axis continuously; the viewing tilt stays constant.
        float gap = 0.22*smoothstep(-0.84,0.92,cos(t));
        q.xyz += sign(p)*gap;
        mat2 spin = plane(0.5*t);
        mat2 tilt = plane(0.53);
        q.xz = spin*q.xz;
        q.yz = tilt*q.yz;
        offset.xz = spin*offset.xz;
        offset.yz = tilt*offset.yz;
    } else if (form == 5) {
        vec3 cell = p;
        animate_cell(cell,offset,UV.x,t);
        q.xyz = cell;
    } else {
        if (!core) {
            q.yz *= 0.88+0.21*cos(t*2.0-1.35*p.x);
            q.yz = plane(0.24*sin(2.0*t-p.x))*q.yz;
        }
        q.xz = plane(0.46)*q.xz;
        q.xy = plane(0.18)*q.xy;
        q.xyz *= 1.13;
    }
    projected = q.xyz*(2.8/(3.3-q.w));
    float weight = VIEWPORT_SIZE.x < 160.0 ? 2.95 : 1.0;
    if (form == 4 && round(UV.y) == 4.0) { weight *= 1.6; }
    if (form == 3) { weight *= VIEWPORT_SIZE.x < 160.0 ? 0.77 : 0.84; }
    VERTEX = projected + offset*weight;
}

void fragment() {
    int kind = int(round(UV.y));
    vec3 tint = COLOR.rgb;
    vec3 pearl = vec3(0.94,0.97,1.0);
    float front = smoothstep(-1.52,1.55,projected.z);
    float small = VIEWPORT_SIZE.x < 160.0 ? 1.0 : 0.0;
    if (form == 3) {
        front = smoothstep(-0.65,1.42,projected.z);
    }
    vec3 n = normalize(cross(dFdx(VERTEX),dFdy(VERTEX)));
    if (kind == 6) {
        // Sparse crystal inlays. Keep the empty space visible between the luminous contours.
        float sweep = projected.x - 0.47*projected.y + 1.95*sin(clock_angle);
        float broad = 1.0-smoothstep(0.02,0.31,abs(sweep));
        float glint = 1.0-smoothstep(0.0,0.046,abs(sweep-0.27));
        float sheen = 0.68*broad + 0.46*glint;
        ALBEDO = mix(tint,pearl,0.17+sheen);
        ALPHA = 0.092 + 0.085*front + 0.42*sheen;
    } else if (kind < 3) {
        float grazing = pow(1.0-abs(dot(n,VIEW)),2.0);
        vec3 ref = reflect(-VIEW,n);
        float u = dot(ref,vec3(-0.42,0.8,-0.40))*0.45 + dot(projected,vec3(0.22,0.19,-0.08));
        float broad = 1.0-smoothstep(0.0,0.135,abs(u));
        float narrow = 1.0-smoothstep(0.0,0.034,abs(u-0.025));
        float silver = (0.55*broad+0.45*narrow)*(0.26+0.65*front);
        ALBEDO = mix(tint*0.58,pearl,0.18+0.68*silver);
        ALPHA = (0.043+0.108*grazing+0.036*front+0.29*silver+0.034*small)*(kind==1 ? 0.29 : 1.0);
        if (form == 3) {
            float top = max(0.0, n.y*sign(dot(n,VIEW)));
            ALBEDO = mix(tint*0.36,pearl,0.39*top+0.48*silver);
            ALPHA = (0.035+0.22*front+0.19*silver)*(0.68+0.52*top);
        }
        if (kind == 2) {
            float pulse = 0.5+0.5*cos(clock_angle*2.0);
            ALBEDO = mix(tint,pearl,0.48*silver+0.14*grazing)*(0.74+0.53*pulse);
            ALPHA = 0.35+0.36*silver+0.17*grazing;
        }
    } else {
        float head = fract(clock_angle/PI + phase*0.13)*1.48;
        float trail = head-UV2.x;
        float spark = smoothstep(0.0,0.06,trail)*(1.0-smoothstep(0.065,0.48,trail));
        float energy = kind==4 ? spark : 0.17*spark;
        ALBEDO = mix(tint,pearl,clamp(0.16+0.66*front*front+energy,0.0,1.0));
        ALPHA = clamp((0.14+0.69*front+0.093*small)*(kind==4 ? 0.69 : 1.0)+energy,0.0,0.99);
        if (form == 3) {
            ALPHA = 0.064+0.72*front+0.042*small;
        }
    }
}
