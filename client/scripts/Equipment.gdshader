shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, skip_vertex_transform;

// All instanced parts stay in their rest pose on the CPU. Each pose is three
// basis columns with a translation packed into w. No scale on animated bones.
uniform vec4 pose[30];
uniform vec4 running; // belt distance, wheel angle, tangent length, turn radius
uniform float mirror=1.;
uniform sampler2D grain : repeat_enable, filter_linear_mipmap;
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
        if (joint>=1 && joint<=10) {
            int i=(joint-1)*3;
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
    float chips = field(p*3.91+vec3(.29,.37,.11),w);
    float grit = field(p*17.0,w);
    float n = broad*.83+chips*.29-.06;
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
        dye = dye*.6+horizon*(.22+.39*fresnel);
        EMISSION = horizon*(.09+.28*fresnel)+vec3(.085*edge);
        relief=0.;
    } else if (finish>1.5) {
        rough=.89;
        metal=.0;
        dye *= .81+grit*.38;
        dye += vec3(.048,.042,.033)*edge;
    } else if (finish>.5) {
        rough=.34+.28*chips;
        metal=.59;
        dye *= .77+grit*.59;
        dye += horizon*(.09+.14*fresnel)+edge*vec3(.123);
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
            float weave=sin(course)*sin(course*.53+rest.y*191.)*(1.-smoothstep(.68,2.4,fwidth(course)));
            dye*=.82+.33*grit+.054*weave;
            relief+=.12*weave;
            dye+=vec3(.043,.041,.036)*fresnel;
            rough=.914;
            metal=0.;
        } else {
            float rub = edge*(.12+.64*smoothstep(.37,.73,grit))+.18*smoothstep(.75,.87,chips);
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
    // Screen-space surface gradient projected into the tangent plane.
    vec3 dx=dFdx(VERTEX);
    vec3 dy=dFdy(VERTEX);
    vec3 a=cross(dy,NORMAL);
    vec3 b=cross(NORMAL,dx);
    float det=dot(dx,a);
    vec3 slope=(a*dFdx(relief)+b*dFdy(relief))*sign(det)/max(abs(det),1e-8);
    NORMAL=normalize(NORMAL-clamp(slope*(fabric?.0021:.0046),vec3(-.18),vec3(.18)));
    ALBEDO=clamp(dye,vec3(0.),vec3(1.));
    ROUGHNESS=clamp(rough,.12,.98);
    METALLIC=metal;
    SPECULAR=.38;
}
