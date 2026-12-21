shader_type spatial;
render_mode diffuse_burley;
uniform sampler2D grain : repeat_enable,filter_linear_mipmap;
uniform bool night;
uniform int weather;
uniform float light_level;
varying vec3 coord;
varying vec3 world;
varying float finish;

void vertex() {
    coord=VERTEX;
    world=(MODEL_MATRIX*vec4(VERTEX,1.)).xyz;
    finish=INSTANCE_CUSTOM.w;
}

float groove(float phase,float width) {
    float aa=max(.008,fwidth(phase)*.61);
    return (1.-smoothstep(.0,width+aa,abs(fract(phase+.5)-.5)))*(1.-smoothstep(.33,.74,aa));
}

void fragment() {
    vec3 normal_world=normalize((INV_VIEW_MATRIX*vec4(NORMAL,0.)).xyz);
    bool side=abs(normal_world.x)>.63;
    bool top=abs(normal_world.y)>.75;
    vec2 uv=top ? world.xz : vec2(side?world.z:world.x,world.y);
    vec2 unit=top ? coord.xz : vec2(side?coord.z:coord.x,coord.y);
    float damp=texture(grain,uv*vec2(.46,.128)).r;
    float mottling=texture(grain,uv*1.57).r;
    float fine=texture(grain,uv*4.81).r;
    vec3 tone=COLOR.rgb;
    float rough=.851;
    float relief=fine;
    float foot=1.-smoothstep(.01,.316,world.y);
    float patina=clamp(.29*foot+.28*damp+.37*mottling,0.,1.);
    float framing=1.-smoothstep(.421,.5,max(abs(unit.x),abs(unit.y)));
    if (finish>4.5) {
        // Trees, with darker interiors and sunlit tops.
        tone*=.79+.38*coord.y+.373*mottling;
    } else if (finish>3.5) {
        // Asphalt, pavement and stone quay joints.
        float seam=max(groove(uv.x*2.76,.021),groove(uv.y*2.76,.021));
        tone*=.683+.23*damp+.256*fine+.16*mottling-seam*.246;
        rough=.87-damp*.179;
    } else if (finish>2.5) {
        vec3 reflected=(INV_VIEW_MATRIX*vec4(reflect(-VIEW,NORMAL),0.)).xyz;
        float gleam=pow(1.-clamp(dot(VIEW,NORMAL),0.,1.),2.);
        float sky=smoothstep(.06,.85,world.y*.48+reflected.y*.34+(.47-damp)*.33);
        float mullion=groove(uv.x*8.,.055);
        // The reflected skyline shifts with the orbit, while window frames
        // and blinds stay registered to the facade.
        float bay=floor(uv.x*8.);
        float shade=fract(sin(dot(vec2(bay,floor(uv.y*5.61)),vec2(4.74,19.93)))*132.37);
        float skyline=texture(grain,vec2(uv.x*.146+reflected.x*.092,reflected.z*.083)).r;
        float clear=smoothstep(skyline-.015,skyline+.015,world.y*.44+reflected.y*.38);
        sky*=.42+.58*clear;
        vec3 light=mix(vec3(.063,.094,.107),vec3(.33,.52,.674),sky);
        tone=mix(tone,light,.596+.2*gleam)*(.72+.27*framing-.31*mullion+.167*shade);
        tone*=1.-.24*groove(uv.y*5.61,.083);
        EMISSION=light*(night?.042:.174)*framing;
        rough=.184;
        METALLIC=.23;
        relief=0.;
    } else if (finish>1.5) {
        // Clay and slate overlap courses, offset every other row.
        float rows=world.y*32.;
        float groove_y=groove(rows,.128);
        float groove_x=groove(world.z*19.+.5*floor(rows),.053);
        tone*=.79+.37*damp+.112*fine-.231*groove_y-.158*groove_x;
        relief+=.49*groove_y;
        rough=.74;
    } else if (finish>.5) {
        // Rain streaks, weathered plinth and sheltered eaves.
        float coursing=uv.y*21.;
        float mortar=max(groove(coursing,.036),groove(uv.x*8.+floor(coursing)*.5,.04));
        float stain=texture(grain,uv*vec2(1.84,.091)).r;
        tone*=1.012-.237*patina+.158*(stain-.5)+.128*(fine-.5)-.113*mortar;
        tone*=.84+.16*smoothstep(.0,.127,.5-coord.y);
        relief+=.28*mortar;
    } else {
        tone*=.882+.214*mottling;
    }
    float upward=max(normal_world.y,0.);
    if (weather==1) {
        float slick=smoothstep(.31,.635,.69*mottling+.31*fine);
        float wet=min(1.,.21+.48*upward+.32*slick);
        tone*=1.-wet*.26;
        rough=mix(rough,.136,wet*.81);
        float roadway=finish>3.5 && finish<4.5 && top ? 1. : 0.;
        float street=abs(fract((world.x+8.+(fine-.5)*.21)/1.92+.5)-.5);
        float pool=(1.-smoothstep(.012,.141,street))*exp(-abs(world.z-1.28)*2.1);
        vec3 reflected_light=night ? vec3(.871,.568,.24)*pool*light_level : vec3(.21,.318,.39);
        EMISSION+=reflected_light*roadway*(.175+.52*slick);
    } else if (weather==2) {
        float shoulder=finish>3.5 && finish<4.5 ? .48 : 1.;
        float cover=smoothstep(.364,.824,upward+(mottling-.5)*.35+.113*(fine-.5))*shoulder;
        if (finish>4.5) cover*=.65;
        tone=mix(tone,vec3(.836,.892,.949)*(.946+.085*fine),cover);
        rough=mix(rough,.881,cover);
    }
    // Aerial perspective and close-set street occlusion.
    float haze=smoothstep(1.,9.,-world.z-.27*world.x);
    tone*=1.-.243*foot;
    if (night) tone*=.77;
    ALBEDO=tone*(1.-.46*haze);
    EMISSION+=haze*(night?vec3(.037,.069,.124):vec3(.253,.329,.352));
    NORMAL=normalize(NORMAL-vec3(dFdx(relief),dFdy(relief),0.)*.39);
    ROUGHNESS=rough;
    SPECULAR=.34;
}
