shader_type canvas_item;
// Smoke plumes over burning cities. UV.x runs downwind from the fire, UV.y across the plume.
// COLOR.r carries a per-plume seed and COLOR.a the war intensity.
uniform bool night;
varying vec2 world;

void vertex() {
    world = VERTEX;
}

float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = smoothstep(vec2(0.0), vec2(1.0), fract(p));
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float fbm(vec2 p) {
    return 0.5 * noise(p) + 0.28 * noise(p * 2.1 + 9.0) + 0.14 * noise(p * 4.3 + 3.0) + 0.08 * noise(p * 8.7 + 1.0);
}

void fragment() {
    float seed = COLOR.r * 97.0;
    float k = COLOR.a;
    float x = UV.x;
    float y = UV.y - 0.5;
    // The column billows outward and wanders as it drifts downwind.
    float wander = (fbm(vec2(x * 3.0 + seed, TIME * 0.05)) - 0.5) * 0.35 * x;
    float width = 0.06 + 0.36 * x;
    float body = exp(-pow((y - wander) / width, 2.0) * 1.6);
    body *= smoothstep(0.0, 0.08, x) * (1.0 - smoothstep(0.55, 1.0, x));
    vec2 flow = vec2(x * 4.0 - TIME * 0.35, y * 3.0 / (0.3 + x)) + seed;
    float puff = fbm(flow * 1.7 + world * 0.08);
    float a = body * smoothstep(0.2, 0.62, puff + 0.3 * (1.0 - x)) * clamp(k * 1.3, 0.0, 1.0) * 0.85;
    // Dense dark smoke near the fire thins to pale haze downwind.
    vec3 col = mix(vec3(0.13, 0.12, 0.12), vec3(0.58, 0.57, 0.55), smoothstep(0.0, 0.8, x)) * (0.85 + 0.3 * puff);
    // The fire lights the base of the column from below.
    float ember = (1.0 - smoothstep(0.02, 0.2, x)) * k;
    col = mix(col, vec3(0.95, 0.42, 0.12), ember * (night ? 0.8 : 0.35));
    if (night) col *= mix(0.3, 1.0, ember);
    // The fire itself at the foot of the column, so even small towns visibly burn.
    vec2 base_uv = vec2((x - 0.07) * 4.0, y * 2.2);
    float flick = 0.8 + 0.2 * sin(TIME * 7.0 + seed * 3.0) * noise(vec2(TIME * 4.0, seed));
    // At least about three pixels across, so a burning town reads at any zoom.
    float fr = max(0.16 * flick, fwidth(base_uv.x) * 3.0);
    float fd = length(base_uv) / fr;
    float fire = (1.0 - smoothstep(0.5, 1.0, fd)) * step(0.3, k);
    vec3 fire_col = mix(vec3(1.0, 0.9, 0.55), vec3(0.95, 0.35, 0.07), smoothstep(0.0, 0.9, fd));
    col = mix(col, fire_col, fire);
    a = max(a, fire * 0.95);
    COLOR = vec4(col, a);
}
