shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D paper : filter_linear_mipmap, repeat_enable;
uniform sampler2D shore : filter_linear_mipmap, repeat_disable;
uniform vec2 extent;
uniform bool weather;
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
    return smoothstep(0.08, -0.12, dot(n, sun));
}

void vertex() {
    position = VERTEX;
}


// Shared map-space coordinates keep the same cloud and its shadow on both sides of the shore.
vec3 atmosphere(vec3 rgb, vec2 pos) {
    vec2 p = pos / 830.0 - TIME * vec2(0.00033,0.00011);
    vec3 bank = texture(paper,p).rgb;
    float field = bank.r * 0.68 + bank.g * 0.32;
    float wisp = texture(paper,p*3.7).g;
    float shadow = texture(paper,p-vec2(0.009,0.012)).r;
    float density = smoothstep(0.68,0.91,field + (wisp-0.5)*0.22);
    vec3 rim = mix(vec3(0.45,0.53,0.62),vec3(1.0,0.91,0.76),smoothstep(0.36,0.94,bank.b + field-shadow));
    return mix(rgb * (1.0-0.2*smoothstep(0.65,0.91,shadow)),rim,0.54*density);
}

void fragment() {
    vec3 earth = texture(relief, position / extent).rgb;
    vec3 noise = texture(paper, position/327.0).rgb;
    float coast = texture(shore,position/extent).r;
    float depth = clamp(0.14+0.63*(earth.g-0.46)+0.38*noise.r+0.20*noise.g+0.65*coast,0.0,1.0);
    vec3 sea = mix(vec3(0.009,0.047,0.104),vec3(0.015,0.245,0.316),depth);
    sea = mix(sea,vec3(0.07,0.47,0.50),smoothstep(0.10,0.86,coast)*0.85);
    sea += vec3(0.014,0.053,0.061)*(noise.b-0.5);
    vec2 p = position/42.0 + vec2(TIME*0.001,0.0);
    float wave = texture(paper,p).b+texture(paper,p.yx*1.6).g;
    sea += vec3(0.18,0.28,0.26)*smoothstep(1.13,1.74,wave)*coast;
    sea += vec3(0.29,0.33,0.23)*smoothstep(0.82,1.0,coast);
    if (weather) sea = atmosphere(sea,position);
    COLOR.rgb = sea*mix(1.0,night_dim,darkness(position));
}
