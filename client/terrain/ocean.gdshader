shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform vec2 extent;
uniform bool night;
uniform float night_dim = 0.14;
varying vec2 position;

void vertex() {
    position = VERTEX;
}

void fragment() {
    vec3 earth = texture(relief, position / extent).rgb;
    // The relief raster has a lighter blue over the continental shelves.
    float shelf = smoothstep(0.53, 0.84, earth.g);
    float ocean = smoothstep(0.01, 0.12, earth.b - earth.r);
    COLOR.rgb = mix(COLOR.rgb, mix(vec3(0.062,0.148,0.238),vec3(0.16,0.39,0.49),shelf), ocean * 0.87);
    if (night) COLOR.rgb *= night_dim;
}
