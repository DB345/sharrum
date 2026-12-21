shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, skip_vertex_transform;

// All instanced parts stay in their rest pose on the CPU. Each pose is three
// basis columns with a translation packed into w. No scale on animated bones.
uniform vec4 pose[33];
uniform vec4 running; // belt distance, wheel angle, tangent length, turn radius
uniform float mirror=1.;
uniform sampler2D grain : repeat_enable, filter_linear_mipmap;
uniform bool compact;
uniform bool fabric;
uniform bool camouflage;
uniform bool loft;
uniform int weather=0;
varying vec3 rest;
varying vec3 axes;
varying vec3 rim_distance;
varying float finish;
varying float altitude;
varying float box_mask;
varying vec3 facing_world;

mat2 turn(float angle) {
    float c=cos(angle), s=sin(angle);
    return mat2(vec2(c,s),vec2(-s,c));
}

void vertex() {
    vec3 local=VERTEX;
    vec3 p=(MODEL_MATRIX*vec4(local,1.)).xyz;
    mat3 m=mat3(MODEL_MATRIX);
    vec3 sizes=vec3(length(m[0]),length(m[1]),length(m[2]));
    vec3 n=normalize(m*(NORMAL/max(sizes*sizes,vec3(0.000000001))));
    p.x*=mirror;
    n.x*=mirror;
    rest=loft?local:p;
    axes=abs(loft?NORMAL:n);
    rim_distance=local;
    box_mask=loft?0.:step(7.5,INSTANCE_CUSTOM.w);
    finish=loft?0.:INSTANCE_CUSTOM.w-8.*box_mask;
    if (!loft) {
        int joint=int(INSTANCE_CUSTOM.z+.5);
        vec2 anchor=INSTANCE_CUSTOM.xy;
        if ((joint>=1 && joint<=10) || joint==13) {
            int i=(joint==13 ? 10 : joint-1)*3;
            vec4 a=pose[i], b=pose[i+1], c=pose[i+2];
            mat3 rot=mat3(a.xyz,b.xyz,c.xyz);
            p=rot*p+vec3(a.w,b.w,c.w);
            n=rot*n;
        } else if (joint==11) {
            mat2 r=turn(running.y);
            p.xy=anchor+r*(p.xy-anchor);
            n.xy=r*n.xy;
        } else if (joint==12) {
            // Constant distance along both straights and circular idlers.
            float side=anchor.y;
            float run=running.z, radius=running.w;
            float d=mod(anchor.x+running.x,2.*run+TAU*radius);
            float a=clamp((d-run)/radius,0.,PI)+clamp((d-2.*run-PI*radius)/radius,0.,PI);
            float x=.5*run-min(d,run)+clamp(d-run-PI*radius,0.,run);
            mat2 r=turn(-a);
            p.xy=vec2(x,.374)+r*(local.xy*sizes.xy-vec2(0.,radius));
            p.z=side*.901+local.z*sizes.z;
            n=vec3(r*NORMAL.xy,NORMAL.z);
        }
    }
    altitude=p.y;
    p.x*=mirror;
    n.x*=mirror;
    facing_world=n;
    VERTEX=(VIEW_MATRIX*vec4(p,1.)).xyz;
    NORMAL=mat3(VIEW_MATRIX)*n;
}
float field(vec3 p, vec3 w) {
    return dot(w,vec3(texture(grain,p.yz).r, texture(grain,p.xz).r, texture(grain,p.xy).r));
}

void fragment() {
    vec3 w = axes*axes;
    w *= w;
    w /= max(.00001, w.x+w.y+w.z);
    vec3 p = rest * (fabric ? .78 : .159);
    float broad = field(p,w);
    // Map pieces are reduced to a few dozen screen pixels. Retain the same
    // triplanar camouflage, average out the subpixel wear and scratches.
    float chips = compact ? .47 : field(p*3.91+vec3(.29,.37,.11),w);
    float grit = compact ? .50 : field(p*17.0,w);
    // Slightly stagger repeat frequencies. The broad dye pattern, scratches
    // and small broken edges travel with the rest surface at different scales.
    float n=broad*.76+chips*.29+.074*grit-.055;
    vec2 uv=abs(axes.y)>.72 ? p.xz : (abs(axes.z)>.69 ? p.xy : p.zy);
    vec2 scratches=vec2(uv.x+.137*uv.y,uv.y-.137*uv.x)*vec2(1.51,33.8);
    float scuff=compact ? 0. : texture(grain,scratches+chips*.023).r;
    float nick=smoothstep(.639,.767,scuff)*smoothstep(.39,.622,grit);
    float top=clamp(normalize(facing_world).y,0.,1.);
    float band = clamp(fwidth(n)*.58,.008,.095);
    float edge = 0.0;
    if (box_mask>.5) {
        vec3 s = .5-abs(rim_distance);
        vec3 line = 1.0-smoothstep(vec3(0.),max(fwidth(rim_distance)*1.1,vec3(.013)),s);
        edge = clamp(max(max(min(line.x,line.y),min(line.x,line.z)),min(line.y,line.z)),0.,1.);
    }
    float dust = (1.0-smoothstep(.04, fabric ? .51 : .99, altitude+.23*(chips-.5)));
    vec3 dye = COLOR.rgb;
    float relief = grit*.66+chips*.34;
    float rough = .58;
    float metal = .09;
    float fresnel = pow(clamp(1.-dot(NORMAL,VIEW),0.,1.),3.);
    vec3 reflection = (INV_VIEW_MATRIX*vec4(reflect(-VIEW,NORMAL),0.)).xyz;
    float sky = smoothstep(-.17,.14,reflection.y);
    vec3 horizon = mix(vec3(.135,.11,.071),vec3(.33,.54,.72),sky);
    horizon += vec3(.42,.41,.36)*exp(-abs(reflection.y-.13)*12.);
    if (finish>2.5) {
        // Laminated optics, with a cool sky above a warm ground reflection.
        rough=.14;
        metal=.21;
        float edge_blue=smoothstep(.54,.96,fresnel);
        dye=dye*vec3(.34,.52,.59)+horizon*(.23+.39*fresnel);
        dye+=vec3(.0,.092,.137)*edge_blue;
        float glint=exp(-abs(reflection.y-.377)*28.);
        EMISSION=vec3(.76,.91,1.)*glint*.41;
        EMISSION += horizon*(.09+.28*fresnel)+vec3(.085*edge);
        relief=0.;
    } else if (finish>1.5) {
        rough=.89;
        metal=.0;
        dye *= .732+grit*.357;
        rough-=nick*.156;
        dye += vec3(.048,.042,.033)*edge;
    } else if (finish>.5) {
        rough=.267+.364*chips-.104*nick;
        metal=.59;
        dye *= .77+grit*.59;
        dye += horizon*(.123+.21*fresnel)+edge*vec3(.153)+vec3(.182,.167,.147)*nick;
    } else {
        if (camouflage) {
            vec3 stain=mix(vec3(.46,.49,.435),vec3(.69,.636,.534),smoothstep(.369-band,.369+band,n));
            stain=mix(stain,vec3(.91,.935,.867),smoothstep(.457-band,.457+band,n));
            stain=mix(stain,vec3(1.034,.999,.886),smoothstep(.563-band,.563+band,n));
            dye*=stain;
        }
        if (fabric) {
            // Band-limited diagonal twill. Fade the weave before it shimmers.
            float course=dot(rest,vec3(181.,-259.,142.));
            float weave=compact ? 0. : sin(course)*sin(course*.53+rest.y*191.)*(1.-smoothstep(.68,2.4,fwidth(course)));
            dye*=.82+.33*grit+.054*weave;
            relief+=.12*weave;
            dye+=vec3(.043,.041,.036)*fresnel;
            rough=.914;
            metal=0.;
        } else {
            float rub = edge*(.097+.66*smoothstep(.37,.73,grit))+.12*smoothstep(.75,.87,chips);
            rub+=nick*(.209+.291*edge);
            relief-=nick*.15;
            // Faded upper faces, grime in the valleys of cast paint.
            dye*=.926+top*.112+.072*chips;
            dye=mix(dye,vec3(.251,.206,.159),.13*(1.-top)*smoothstep(.53,.74,broad));
            dye=mix(dye,vec3(.66,.63,.55),rub*.55);
            rough=.48+.21*chips-rub*.23;
            metal=.106+.41*rub;
            dye*=.881+grit*.225;
            if (!camouflage) dye+=horizon*(.031+.123*fresnel);
        }
    }
    if (finish<2.5 && camouflage) {
        float soil=dust*(.023+.171*grit+.081*chips);
        dye=mix(dye,vec3(.32,.271,.205),soil);
        rough+=soil*.22;
    }
    // Lower hems, tyres and the underside of the hull receive less bounced light.
    if (camouflage) dye*=.61+.39*smoothstep(0.,fabric?.315:.713,altitude);
    if (weather==1) {
        // Dark damp textile, a thin specular film on coated surfaces. No
        // inferred falling rain: the reading measures ground wetness.
        float film=smoothstep(.28,.59,grit*.49+chips*.51+.087*top);
        float textile=(fabric && finish<.5) ? 1. : 0.;
        dye*=1.-(.17+.17*textile)*film;
        rough=mix(rough,.154+.36*textile,.71*film);
        EMISSION+=horizon*(.052+.25*fresnel)*film*(1.-.74*textile);
        relief+=.087*film;
    } else if (weather==2 && finish<2.5) {
        float settled=smoothstep(.685,1.09,top+.65*(chips-.474)+.24*(grit-.46));
        settled*=fabric?.65:.94;
        dye=mix(dye,vec3(.793,.861,.917)*(.91+.15*grit),settled);
        rough=mix(rough,.88,settled);
        metal*=1.-settled;
    }
    // Screen-space surface gradient projected into the tangent plane.
    if (!compact) {
        vec3 dx=dFdx(VERTEX);
        vec3 dy=dFdy(VERTEX);
        vec3 a=cross(dy,NORMAL);
        vec3 b=cross(NORMAL,dx);
        float det=dot(dx,a);
        vec3 slope=(a*dFdx(relief)+b*dFdy(relief))*sign(det)/max(abs(det),1e-8);
        NORMAL=normalize(NORMAL-clamp(slope*(fabric?.0021:.0046),vec3(-.18),vec3(.18)));
    }
    ALBEDO=clamp(dye,vec3(0.),vec3(1.));
    ROUGHNESS=clamp(rough,.12,.98);
    METALLIC=metal;
    SPECULAR=.38;
}
