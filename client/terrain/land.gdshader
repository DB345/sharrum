shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D water : filter_linear_mipmap, repeat_disable;
uniform sampler2D forecast : filter_nearest, repeat_disable;
uniform vec2 extent;
uniform bool political;
uniform bool weather;
uniform float drift;
varying vec2 position;

void vertex() {
    position = VERTEX;
}

float grain(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float clouds(vec2 p) {
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0.0),vec2(1.0),fract(p));
    return mix(mix(grain(i),grain(i+vec2(1,0)),f.x),
               mix(grain(i+vec2(0,1)),grain(i+vec2(1,1)),f.x), f.y);
}

void fragment() {
    vec2 uv = position / extent;
    vec3 ground = texture(relief, uv).rgb;
    vec4 local = texture(forecast, UV);
    float forest = step(0.2, local.a) * (1.0 - step(0.6, local.a));
    float sand = step(0.6, local.a);
    float fine = grain(floor(position * 4.0));
    float detail = 1.0 - smoothstep(0.4, 2.1, fwidth(position.x));
    float dunes = sin(position.y * 8.0 + 2.5 * sin(position.x * 1.3 + position.y));
    float texture_bias = detail * (forest * (fine - 0.5) * 0.30 + sand * dunes * 0.055);
    float lum = dot(ground, vec3(0.3,0.55,0.15));
    vec3 natural = mix(COLOR.rgb, ground, 0.58) * (0.62 + 0.43 * lum);
    vec3 country = mix(COLOR.rgb, ground, 0.09) * (0.48 + 0.68 * lum);
    vec3 base = (political ? country : natural) * (1.0 + texture_bias);
    if (weather) {
        float strength = political ? 0.48 : 1.0;
        float frost = smoothstep(0.04, 1.03, local.r + (lum - 0.7) * 0.58 + (fine - 0.5) * 0.12 * detail);
        base = mix(base, vec3(0.81,0.47,0.16), strength * local.b * (0.11 + 0.43 * forest));
        base = mix(base, vec3(0.87,0.94,0.98) * (0.52 + 0.55 * lum), strength * frost * 0.88);
        float wet = smoothstep(0.26, 0.96, local.g);
        vec2 wind = position - vec2(drift * 0.5, drift);
        float haze = 0.65 * clouds(wind * 0.048) + 0.35 * clouds(wind * 0.19);
        float cloud = smoothstep(0.42, 0.78, haze) * smoothstep(0.18, 0.75, local.g);
        base = mix(base, vec3(0.87,0.93,0.98), cloud * strength * 0.32);
        float streak = grain(floor(vec2((wind.x - 0.5 * wind.y) * 2.5, wind.y * 0.5)));
        float rain = smoothstep(0.925,1.0,streak);
        float flake = smoothstep(0.95,1.0,grain(floor(wind * 2.0)));
        base = mix(base, vec3(0.14,0.27,0.42), strength * wet * 0.29);
        base += vec3(0.63,0.82,0.99) * mix(rain,flake,frost) * detail * wet * strength * 0.55;
    }
    float river = texture(water, uv).r;
    vec3 blue = mix(vec3(0.29,0.63,0.76), vec3(0.10,0.31,0.47), smoothstep(0.79,1.0,river));
    COLOR.rgb = mix(base, blue, smoothstep(0.07,0.85,river) * (political ? 0.76 : 0.96));
}
