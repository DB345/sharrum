shader_type spatial;
render_mode diffuse_burley;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform bool night;
uniform int weather;
uniform float seconds;
uniform float lights;
varying vec2 sea;
void vertex() { sea=(MODEL_MATRIX*vec4(VERTEX,1.)).xz; }
void fragment() {
    vec2 uv=sea*vec2(.44,1.73);
    float swell=texture(grain,uv*.34+seconds*vec2(.017,-.027)).r;
    float crosswind=texture(grain,uv*.81+seconds*vec2(-.026,.046)+swell*.084).r;
    float crests=texture(grain,uv*1.61-seconds*vec2(.041,.067)+crosswind*.091).r;
    float slope=swell*.42+crosswind*.41+crests*.17;
    float depth=smoothstep(2.21,4.96,sea.y);
    float reach=sea.y-2.21;
    float shore=smoothstep(.0,.37,reach+crosswind*.067);
    float spec=pow(clamp(slope*1.39-.032,0.,1.),9.);
    vec3 water=mix(vec3(.113,.355,.372),vec3(.073,.209,.302),depth);
    if (weather==1) water*=vec3(.87,.925,1.);
    if (weather==2) water=mix(water,vec3(.245,.378,.467),.54);
    // Broken foam at pilings and calm contact shadows around moored hulls.
    float rail=min(abs(sea.x-1.41),abs(sea.x-4.269));
    float hull=length(max(vec2(rail-.75,abs(sea.y-3.131)-.14),vec2(0.)));
    float foam=(1.-smoothstep(.033,.183,abs(hull-.119)+.16*(crosswind-.47)))*smoothstep(.397,.674,crests);
    water*=.68+.32*smoothstep(.041,.32,hull);
    water+=vec3(.143,.174,.178)*foam;
    ALBEDO=water*(.45+.55*shore)*(.39+1.06*slope);
    ROUGHNESS=.32+.24*crosswind;
    SPECULAR=.16;
    NORMAL=normalize(NORMAL+vec3(dFdx(slope)*1.7,dFdy(slope)*3.,0.));
    float lamps=abs(fract((sea.x+9.+(slope-.5)*(.72+reach*.52)+.29*(crests-.5))/2.064+.5)-.5);
    float trail=(1.-smoothstep(.006,.067+max(.0,reach)*.021,lamps))*exp(-max(.0,reach)*.76);
    EMISSION=night ? vec3(.94,.504,.164)*lights*trail*(.21+spec*1.48)*(.16+1.5*crests)+vec3(.011,.034,.061)*slope
                   : vec3(.64,.793,.81)*(.104*slope+.44*spec)*shore;
}
