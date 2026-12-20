shader_type canvas_item;
uniform sampler2D bathymetry : filter_linear_mipmap, repeat_enable;
uniform sampler2D paper : filter_linear_mipmap, repeat_enable;
uniform sampler2D shore : filter_linear_mipmap, repeat_disable;
uniform vec2 extent;
uniform bool weather;
uniform int quality = 2;
// Integer numbers of repeats in X keep both sides of longitude 180 in phase.
vec2 atlas_uv(vec2 p, float span) {
    return vec2(p.x * round(extent.x / span) / extent.x, p.y / span);
}
uniform bool night;
uniform float night_dim = 0.14;
varying vec2 position;
uniform bool live_sun;
uniform vec3 sun = vec3(1.0, 0.0, 0.0);
uniform float miller_top = 2.0;

// 0 in daylight .. 1 at night. With live_sun, from the sun's direction and this point's latitude and longitude
// (inverting the Miller projection), through a soft twilight band.
float darkness(vec2 p) {
    if (!night) return 0.0;
    if (!live_sun) return 1.0;
    float lon = radians(p.x / extent.x * 360.0 - 180.0);
    float m = miller_top - p.y / (extent.x / 6.28318530718);
    float lat = (atan(exp(m / 1.25)) - 0.785398163) / 0.4;
    vec3 n = vec3(cos(lat) * cos(lon), cos(lat) * sin(lon), sin(lat));
    return 1.0 - smoothstep(-0.12, 0.08, dot(n, sun));
}

void vertex() {
    position = VERTEX;
}


// Shared map-space coordinates keep the same cloud and its shadow on both sides of the shore.
vec3 atmosphere(vec3 rgb, vec2 pos) {
    vec2 p = atlas_uv(pos,830.0) - TIME * vec2(0.00033,0.00011);
    vec3 bank = texture(paper,p).rgb;
    float field = bank.r * 0.68 + bank.g * 0.32;
    float wisp = texture(paper,p*4.0).g;
    float shadow = texture(paper,p-vec2(0.009,0.012)).r;
    float density = smoothstep(0.68,0.91,field + (wisp-0.5)*0.22);
    vec3 rim = mix(vec3(0.45,0.53,0.62),vec3(1.0,0.91,0.76),smoothstep(0.36,0.94,bank.b + field-shadow));
    return mix(rgb * (1.0-0.13*smoothstep(0.65,0.91,shadow)),rim,0.29*density);
}

void fragment() {
    vec2 uv = position / extent;
    uv.y = clamp(uv.y, 0.001, 0.999);
    float depth = texture(bathymetry, uv).r;
    vec3 noise = texture(paper,atlas_uv(position,411.0)).rgb;
    float coast = texture(shore,position/extent).r;
    // The 200 m and 1,000 m contours delimit the shelf break. The coastline is finer than the grid.
    float d = clamp(depth + 0.035*(noise.b-0.5),0.0,1.0);
    vec3 abyss = mix(vec3(0.030,0.102,0.194),vec3(0.011,0.043,0.103),smoothstep(0.54,0.92,d));
    vec3 sea = mix(vec3(0.044,0.229,0.325),abyss,smoothstep(0.22,0.69,d));
    float shelf = 1.0-smoothstep(0.08,0.33,d);
    sea = mix(sea,vec3(0.073,0.325,0.367),shelf*0.72);
    sea += vec3(0.023,0.036,0.039)*(noise.r-0.5);
    if (quality>=2) {
        float sunward = texture(bathymetry,uv-vec2(0.00058,0.00084)).r;
        sea += vec3(0.045,0.089,0.108)*clamp((sunward-depth)*4.2,-0.65,0.65);
    }
    sea = mix(sea,vec3(0.087,0.356,0.406),0.64*smoothstep(0.13,0.83,coast+0.053*(noise.b-0.5)));
    float shoal = smoothstep(0.57,1.0,coast);
    sea = mix(sea,vec3(0.26,0.55,0.54),shoal*0.82);
    float detail = 1.0-smoothstep(0.45,1.85,fwidth(position.x));
    if (quality>0) {
        vec2 phase = TIME*vec2(0.006,-0.016);
        vec2 p = atlas_uv(position,45.0);
        float wake = texture(paper,p+phase).b;
        float ripple = texture(paper,atlas_uv(position,16.0)*vec2(1.0,3.5)-phase*1.6).g;
        float sun_path = smoothstep(0.52,0.86,noise.g);
        float fleck = smoothstep(0.64,0.95,wake*0.39+ripple*0.61);
        sea += vec3(0.17,0.208,0.192)*fleck*detail*(0.18+0.54*sun_path+0.32*shoal);
        // Break up surf fronts instead of drawing concentric rings around islands.
        float foam = smoothstep(0.72,1.06,coast+0.21*(wake-0.5)+0.067*sin(TIME*0.8+noise.b*11.0));
        sea += vec3(0.22,0.25,0.23)*foam*detail*smoothstep(0.27,0.74,ripple);
    }
    if (weather && quality>=2) sea = atmosphere(sea,position);
    COLOR.rgb = sea*mix(1.0,night_dim,darkness(position));
}
