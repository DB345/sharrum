shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform vec2 extent;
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

void fragment() {
    vec3 earth = texture(relief, position / extent).rgb;
    // The relief raster has a lighter blue over the continental shelves.
    float shelf = smoothstep(0.53, 0.84, earth.g);
    float ocean = smoothstep(0.01, 0.12, earth.b - earth.r);
    COLOR.rgb = mix(COLOR.rgb, mix(vec3(0.018,0.098,0.17),vec3(0.09,0.48,0.52),pow(shelf,1.35)), ocean * 0.87);
    COLOR.rgb += vec3(0.02,0.083,0.094) * ocean * smoothstep(0.35,0.89,earth.b);
    // Subtle moving reflections fade before their wavelength becomes subpixel.
    float visible = 1.0-smoothstep(0.7,2.0,fwidth(position.y));
    float ripple = sin(position.y*2.7 + sin(position.x*0.41+TIME*0.35) + TIME*0.53);
    float wave = sin(position.x*0.99 - position.y*1.74 - TIME*0.41);
    float glint = smoothstep(1.52,2.0,ripple+wave);
    COLOR.rgb += vec3(0.045,0.09,0.10)*glint*visible*shelf*ocean;
    COLOR.rgb *= mix(1.0, night_dim, darkness(position));
}
