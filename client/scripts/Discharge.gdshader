shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform float age;
uniform float scale_fx;

void vertex() {
    // Screen-aligned puff, anchored to the animated muzzle in the 3D world.
    vec4 origin=MODELVIEW_MATRIX[3];
    origin.xy+=VERTEX.xy*scale_fx*(.65+age*1.29);
    POSITION=PROJECTION_MATRIX*origin;
}

void fragment() {
    vec2 p=UV-.5;
    float plume=texture(grain,p*.41+vec2(age*.048,age*.11)).r;
    float soot=texture(grain,p*.8+plume*.16).r;
    float d=length(p);
    float glow=smoothstep(.0,.026,age)*(1.-smoothstep(.037,.125,age));
    float flame=(1.-smoothstep(.01,.27,d+.163*(plume-.5)))*glow;
    float smoke=(1.-smoothstep(.06,.397,d+.251*(soot-.41)))*
        smoothstep(.028,.16,age)*(1.-smoothstep(.18,1.02,age));
    ALBEDO=mix(mix(vec3(.319,.293,.248),vec3(.811,.787,.732),plume),
        mix(vec3(1.,.471,.127),vec3(1.,.985,.783),smoothstep(.27,.73,flame)),smoothstep(.0,.18,flame));
    ALPHA=clamp(1.56*flame+smoke*(.138+.52*soot),0.,1.);
}
