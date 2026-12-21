shader_type spatial;
render_mode cull_disabled, diffuse_lambert;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform float span=1.;
uniform int weather=0;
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
    // Physical travel distance drives the lane, including impressions left
    // in both wheel paths. The shoulder and backdrop do not slide.
    float lane=1.-smoothstep(.54,.99,abs(uv.y));
    float fleck=texture(grain,grain_uv*1.137+vec2(.38,.211)).r;
    float tread=0.;
    if (span>1.5) {
        float r=abs(uv.y)-.45;
        float phase=(grain_uv.x+.49*abs(r))*13.77;
        float bars=1.-smoothstep(.093,.31,abs(fract(phase+.5)-.5));
        tread=(1.-smoothstep(.081,.125,abs(r)))*(.36+.64*bars)*smoothstep(.275,.59,fleck);
    }
    float detail=texture(grain,grain_uv*2.59).r;
    float stone=mix(detail,texture(grain,uv*2.59).r,smoothstep(.53,1.52,length(uv)));
    float dust=texture(grain,grain_uv*6.17).r;
    float depth=smoothstep(.91,4.21,-dot(uv,vec2(.39,.88)));
    float shoulder=smoothstep(.37,.86,abs(uv.y+.31*(dirt-.49)));
    vec3 base=COLOR.rgb*(.682+.316*stone+.229*dust+.081*dirt);
    base=mix(base,base*vec3(1.21,1.136,1.02),smoothstep(.56,.75,stone)*shoulder);
    base*=.92+.16*dirt-.29*tread;
    vec3 mist=COLOR.rgb;
    float puddle=0.;
    if (weather==1) {
        float basin=.56*dirt+.29*fleck+.15*stone+.071*tread;
        puddle=smoothstep(.539,.595,basin)*lane;
        base*=vec3(.564,.59,.66);
        base=mix(base,vec3(.259,.337,.387)*(.81+.42*stone),puddle);
        mist=mix(mist,vec3(.31,.407,.456),.75);
    } else if (weather==2) {
        float edge=smoothstep(.211,.635,abs(uv.y)+.251*(dirt-.4));
        float cover=smoothstep(.294,.628,fleck*.28+dirt*.51+stone*.18+.367*edge-.166*tread);
        base=mix(base*.673,vec3(.768,.829,.882)*(.91+.169*dust),cover);
        mist=mix(mist,vec3(.771,.827,.864),.87);
    }
    if (span>1.5) {
        float rail=1.-smoothstep(.051,.174,abs(abs(uv.y)-.45));
        base*=1.-.447*rail*(1.-smoothstep(.71,1.04,abs(uv.x)));
    } else {
        base*=1.-.57*max(imprint(left_boot),imprint(right_boot));
    }
    vec2 ripple=vec2(dFdx(stone),dFdy(stone));
    NORMAL=normalize(NORMAL-vec3(ripple,0.)*.54);
    ROUGHNESS=.96-.75*puddle;
    SPECULAR=.13+.36*puddle;
    ALBEDO=base*.645*(1.-depth);
    EMISSION=mix(base*(weather==2?.479:.318)+vec3(.089,.117,.139)*puddle,mist,depth);
}
