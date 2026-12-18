shader_type canvas_item;
render_mode unshaded;

// A moving terminator glow, night lights and orbital tracks over the title photograph.
float orbit(vec2 p, vec2 a, vec2 b, float phase, float width) {
    vec2 d = b - a;
    float t = clamp(dot(p-a,d)/dot(d,d),0.,1.);
    vec2 q = a+t*d;
    float lift = 0.085 * 4.0 * t * (1.0-t);
    q.y -= lift;
    float k = fract(TIME*0.043 + phase);
    float gap = k - t;
    float fade = smoothstep(0.,0.1,t)*(1.-smoothstep(0.9,1.,t));
    float track = 1.0-smoothstep(0.,width,length(p-q));
    return track * fade * (0.18 + 0.82 * exp(-abs(gap)*25.0));
}

void fragment() {
    vec2 p = UV;
    vec3 bg = texture(TEXTURE,p).rgb;
    float width = max(fwidth(p.y),0.00055);
    float pulse = 0.5+0.5*sin(TIME*0.68);
    float dawn = exp(-length((p-vec2(0.899,0.133))*vec2(1.78,1.))*5.);
    bg += vec3(1.,0.56,0.21)*dawn*(0.04+0.14*pulse);
    float glow = smoothstep(0.28,0.66,bg.r-bg.b)*smoothstep(0.25,0.6,p.y);
    bg += vec3(0.13,0.072,0.028)*glow*sin(TIME*1.23+p.x*52.+p.y*31.);
    float links = orbit(p,vec2(0.48,0.54),vec2(0.74,0.64),0.17,width*1.6)
        + orbit(p,vec2(0.59,0.72),vec2(0.86,0.46),0.63,width*1.6);
    bg += links*vec3(1.,0.81,0.48);
    COLOR = vec4(bg * (0.45+0.55*smoothstep(0.06,0.55,p.x)),1.);
}
