shader_type spatial;
render_mode cull_disabled, diffuse_lambert;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform float span=1.;
uniform vec3 left_boot=vec3(-.214,0.,-.141);
uniform vec3 right_boot=vec3(.214,0.,.233);
uniform vec2 offset;
varying vec3 ground;
float imprint(vec3 foot) {
    vec2 d=(ground.xz-foot.xz)*vec2(8.,4.6);
    return (1.-smoothstep(.23,1.38,length(d)))*(1.-smoothstep(.018,.159,foot.y));
}
void vertex() { ground=VERTEX/span; }
void fragment() {
    vec2 uv=ground.xz;
    float dirt=texture(grain,uv*.39).r;
    vec2 grain_uv=uv+offset/span;
    float detail=texture(grain,grain_uv*2.59).r;
    float stone=mix(detail,texture(grain,uv*2.59).r,smoothstep(.53,1.52,length(uv)));
    float dust=texture(grain,grain_uv*6.17).r;
    float depth=smoothstep(.91,4.21,-dot(uv,vec2(.39,.88)));
    float shoulder=smoothstep(.37,.86,abs(uv.y+.31*(dirt-.49)));
    vec3 base=COLOR.rgb*(.682+.316*stone+.229*dust+.081*dirt);
    base=mix(base,base*vec3(1.21,1.136,1.02),smoothstep(.56,.75,stone)*shoulder);
    base*=.94+.16*dirt;
    if (span>1.5) {
        float rail=1.-smoothstep(.051,.174,abs(abs(uv.y)-.45));
        base*=1.-.447*rail*(1.-smoothstep(.71,1.04,abs(uv.x)));
    } else {
        base*=1.-.57*max(imprint(left_boot),imprint(right_boot));
    }
    vec2 ripple=vec2(dFdx(stone),dFdy(stone));
    NORMAL=normalize(NORMAL-vec3(ripple,0.)*.54);
    ROUGHNESS=.96;
    SPECULAR=.13;
    ALBEDO=base*.645*(1.-depth);
    EMISSION=mix(base*.318,COLOR.rgb,depth);
}
