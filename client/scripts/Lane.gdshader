shader_type spatial;
render_mode cull_disabled, diffuse_lambert;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform float span=1.;
varying vec3 ground;
void vertex() { ground=VERTEX/span; }
void fragment() {
    vec2 uv=ground.xz;
    float dirt=texture(grain,uv*.39).r;
    float stone=texture(grain,uv*2.59).r;
    float dust=texture(grain,uv*6.17).r;
    float depth=smoothstep(.91,4.21,-dot(uv,vec2(.39,.88)));
    float shoulder=smoothstep(.37,.86,abs(uv.y+.31*(dirt-.49)));
    vec3 base=COLOR.rgb*(.682+.316*stone+.229*dust+.081*dirt);
    base=mix(base,base*vec3(1.21,1.136,1.02),smoothstep(.56,.75,stone)*shoulder);
    base*=.94+.16*dirt;
    vec2 ripple=vec2(dFdx(stone),dFdy(stone));
    NORMAL=normalize(NORMAL-vec3(ripple,0.)*.54);
    ROUGHNESS=.96;
    SPECULAR=.13;
    ALBEDO=base*.645*(1.-depth);
    EMISSION=mix(base*.318,COLOR.rgb,depth);
}
