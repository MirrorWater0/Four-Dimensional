float hash31(vec3 p){p=fract(p*.1031);p+=dot(p,p.yzx+33.33);return fract((p.x+p.y)*p.z);}
float noise3(vec3 p){vec3 a=floor(p), f=fract(p);f=f*f*(3.-2.*f);return mix(mix(mix(hash31(a),hash31(a+vec3(1,0,0)),f.x),mix(hash31(a+vec3(0,1,0)),hash31(a+vec3(1,1,0)),f.x),f.y),mix(mix(hash31(a+vec3(0,0,1)),hash31(a+vec3(1,0,1)),f.x),mix(hash31(a+vec3(0,1,1)),hash31(a+vec3(1,1,1)),f.x),f.y),f.z);}
float fbm(vec3 p){float n=0.;float w=.53;for(int i=0;i<4;i++){n+=w*noise3(p);p=p*2.09+vec3(7.3,2.6,5.1);w*=.47;}return n;}
