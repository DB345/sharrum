shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D water : filter_linear_mipmap, repeat_disable;
uniform sampler2D forecast : filter_nearest, repeat_disable;
uniform vec2 extent;
uniform bool political;
uniform float political_opacity = 0.55;
uniform bool weather;
uniform float drift;
// Urban growth: per province R = sqrt(built-up coverage), G = industrial share, B = lights.
uniform sampler2D urban : filter_nearest, repeat_disable;
uniform float block_size = 0.3;
uniform float district_size = 14.0;
uniform bool night;
uniform bool cities = true;
uniform float night_dim = 0.14;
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

// Antialiased step: 0 below edge, 1 above, blended over about one pixel of x.
float aastep(float edge, float x) {
    float w = max(fwidth(x) * 0.7, 1e-4);
    return smoothstep(edge - w, edge + w, x);
}

// Smooth bicubic (B-spline) sample from four bilinear taps, so thin rivers keep curved edges up close.
vec4 bicubic(sampler2D tex, vec2 uv) {
    vec2 size = vec2(textureSize(tex, 0));
    vec2 st = uv * size - 0.5;
    vec2 i = floor(st), f = st - i;
    vec2 f2 = f * f, f3 = f2 * f;
    vec2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
    vec2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
    vec2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
    vec2 w3 = f3 / 6.0;
    vec2 g0 = w0 + w1, g1 = w2 + w3;
    vec2 h0 = (w1 / g0 - 1.0 + i + 0.5) / size, h1 = (w3 / g1 + 1.0 + i + 0.5) / size;
    return g0.y * (g0.x * texture(tex, vec2(h0.x, h0.y)) + g1.x * texture(tex, vec2(h1.x, h0.y)))
         + g1.y * (g0.x * texture(tex, vec2(h0.x, h1.y)) + g1.x * texture(tex, vec2(h1.x, h1.y)));
}

float fbm(vec2 p) {
    return 0.5 * clouds(p) + 0.3 * clouds(p * 2.13 + 17.0) + 0.2 * clouds(p * 4.37 + 31.0);
}

// Antialiased grid lines: 1 on a line of half-width w (in cells), fading as cells shrink below a pixel.
float gridline(vec2 q, float w) {
    vec2 d = 0.5 - abs(fract(q) - 0.5);
    vec2 aa = fwidth(q) * 0.75;
    vec2 l = 1.0 - smoothstep(vec2(w) - aa, vec2(w) + aa, d);
    return max(l.x, l.y);
}

// A satellite-style city: blocks on a street grid that is oriented per neighbourhood, built where an
// organic density field falls below the province's coverage. Returns colour; mask and glow are outputs.
vec3 city(vec2 p, vec4 u, out float mask, out float glow) {
    float cover = u.r * u.r;
    float thr = 0.2 + 0.78 * u.r;
    vec2 dcell = floor(p / district_size);
    float ang = (grain(dcell * 1.37) - 0.5) * 1.1;
    mat2 rot = mat2(vec2(cos(ang), sin(ang)), vec2(-sin(ang), cos(ang)));
    // Block size varies by neighbourhood; rows are staggered so streets do not form a perfect lattice.
    float scale = block_size * mix(0.75, 1.35, grain(dcell + 4.4));
    vec2 q = rot * (p / scale);
    q.x += grain(vec2(floor(q.y), dcell.x)) * 0.5;
    vec2 cell = floor(q);
    float aa = fwidth(q.y);
    float detail = 1.0 - smoothstep(0.3, 1.1, aa);

    // Density: dense core well inside the field, sprawl toward a ragged edge that ignores the block grid.
    float n = fbm(p * 0.11) + (fbm(p * 1.9) - 0.5) * 0.07;
    float e = max(fwidth(n), 0.003);
    float inner = clamp((thr - n) / 0.16, 0.0, 1.0);
    mask = cover <= 0.0 ? 0.0 : smoothstep(thr + e, thr - e, n) * mix(0.85, 1.0, detail);

    float pick = grain(cell + 3.7), tone = grain(cell + 11.1);
    bool industry = grain(dcell + 9.1) < u.g * 1.4 && inner > 0.1;
    bool park = pick < 0.04 + 0.06 * (1.0 - inner);

    // Buildings: each block holds a few buildings of mottled roof tone, with trees and yards between them.
    float lots = mix(5.0, 3.0, inner);
    vec2 lq = q * lots;
    vec2 lf = fract(lq);
    float b = grain(floor(lq) + 5.0);
    float footprint = aastep(0.12 + 0.1 * b, lf.x) * aastep(0.1 + 0.12 * grain(floor(lq) + 8.0), lf.y)
        * aastep(0.08 + 0.12 * b, 1.0 - lf.x) * step(mix(0.45, 0.08, inner), b);
    // Lot edges sit on cell boundaries where fract() jumps; fade the footprint as lots shrink below a pixel.
    footprint = mix(footprint, 0.55 * step(mix(0.45, 0.08, inner), b), smoothstep(0.25, 0.6, fwidth(lq.x)));
    vec3 roof_tone = mix(mix(vec3(0.42,0.40,0.38), vec3(0.55,0.40,0.33), step(0.6, b)), vec3(0.66,0.65,0.62), step(0.88, b));
    roof_tone *= 0.72 + 0.45 * grain(floor(lq) + 13.0);
    // Tree canopy in the suburbs, paving and shade downtown.
    float canopy = fbm(p * 6.0);
    vec3 green = mix(vec3(0.25,0.33,0.18), vec3(0.40,0.46,0.28), canopy);
    vec3 ground_tone = mix(green, vec3(0.38,0.37,0.35) * (0.85 + 0.3 * canopy), smoothstep(0.25, 0.8, inner));
    vec3 roof = mix(ground_tone, roof_tone, footprint);
    if (industry) {
        vec2 sq = q * 0.6;
        vec2 shed = fract(sq);
        float s = grain(floor(sq) + 2.0);
        roof = mix(vec3(0.60,0.62,0.64), vec3(0.50,0.44,0.39), step(0.75, s)) * (0.85 + 0.2 * s)
            * (0.78 + 0.25 * aastep(0.1, min(shed.x, shed.y)));
    }
    // Sprawl: toward the edge many plots are still fields and gardens between scattered houses.
    if (!industry && grain(cell + 21.0) < 0.45 * (1.0 - smoothstep(0.0, 0.35, inner)))
        roof = mix(vec3(0.33,0.40,0.25), roof, footprint * step(0.7, grain(floor(lq) + 17.0)));
    if (park) {
        // Parks are rounded, slightly irregular greens inside their block, not square tiles.
        vec2 pf = abs(fract(q) - 0.5);
        float edge = length(max(pf - 0.22, 0.0)) + (fbm(p * 5.0) - 0.5) * 0.08;
        float lawn = 1.0 - aastep(0.16, edge);
        roof = mix(roof, vec3(0.24,0.35,0.19) * (0.8 + 0.35 * fbm(p * 9.0)), lawn);
    }

    // Streets: a local grid, wider arterials every six blocks.
    float street = gridline(q, mix(0.05, 0.08, 1.0 - inner));
    float arterial = gridline(q / 6.0, 0.02);
    vec3 near = mix(roof, vec3(0.47,0.47,0.46), street * mix(0.6, 0.9, inner));
    near = mix(near, vec3(0.58,0.57,0.54), arterial);
    vec3 far = mix(vec3(0.50,0.49,0.44), vec3(0.45,0.44,0.43), inner) * (0.9 + 0.2 * fbm(p * 0.6));
    float light = u.b;
    // Streets glow unevenly from block to block; arterials and the core shine brightest.
    float flicker = 0.35 + 0.9 * grain(cell + 29.0);
    glow = light * mix(0.18 + 0.32 * inner, (street * 0.45 * flicker + arterial * 0.9) * (0.5 + 0.6 * inner)
        + (park ? 0.0 : 0.08 * inner * footprint), detail);
    return mix(far, near, detail);
}

void fragment() {
    vec2 uv = position / extent;
    vec3 ground = texture(relief, uv).rgb;
    // Recover fine relief from the atlas at the current pixel footprint.
    vec2 dx = max(vec2(1.0)/vec2(textureSize(relief,0)), fwidth(uv)) * vec2(1.4,1.0);
    vec3 nw = texture(relief,uv-dx).rgb;
    vec3 se = texture(relief,uv+dx).rgb;
    float facet = dot(nw-se,vec3(0.30,0.55,0.15));
    float crest = dot(ground-0.5*(nw+se),vec3(0.30,0.55,0.15));
    vec4 local = texture(forecast, UV);
    vec4 cover = texture(forecast, UV + vec2(0.0, 0.5));
    float forest = step(0.2, local.a) * (1.0 - step(0.6, local.a));
    float sand = step(0.6, local.a);
    // Smooth value noise in place of per-texel grain, so forests read as canopy rather than pixels.
    float fine = 0.6 * clouds(position * 4.0) + 0.4 * clouds(position * 9.3 + 7.0);
    float detail = 1.0 - smoothstep(0.4, 2.1, fwidth(position.x));
    float dunes = sin(position.y * 8.0 + 2.5 * sin(position.x * 1.3 + position.y));
    float texture_bias = detail * (forest * (fine - 0.5) * 0.30 + sand * dunes * 0.055);
    float lum = dot(ground, vec3(0.3,0.55,0.15));
    // Both views share the same topographic base and weather. Keep borders
    // and labels separate so reducing national tint never fades the map itself.
    vec3 base = mix(cover.rgb, ground, 0.58) * (0.62 + 0.43 * lum) * (1.0 + texture_bias);
    float opacity = political ? political_opacity : 0.0;
    if (weather) {
        if (cover.a > 0.6 && cover.a < 0.9)
            base = mix(base, vec3(0.22,0.53,0.69),0.55);
        else if (cover.a > 0.4 && cover.a < 0.6)
            base *= vec3(0.76,0.82,0.90);
        else if (cover.a > 0.1 && cover.a < 0.4)
            base = mix(base, vec3(0.83,0.53,0.19) * lum,0.45);
        float frost = smoothstep(0.04, 1.03, local.r + (lum - 0.7) * 0.58 + (fine - 0.5) * 0.12 * detail);
        base = mix(base, vec3(0.81,0.47,0.16), local.b * (0.11 + 0.43 * forest));
        base = mix(base, vec3(0.87,0.94,0.98) * (0.52 + 0.55 * lum), frost * 0.88);
        float wet = smoothstep(0.26, 0.96, local.g);
        vec2 wind = position - vec2(drift * 0.5, drift);
        float haze = 0.65 * clouds(wind * 0.048) + 0.35 * clouds(wind * 0.19);
        float cloud = smoothstep(0.42, 0.78, haze) * smoothstep(0.18, 0.75, local.g);
        base = mix(base, vec3(0.87,0.93,0.98), cloud * 0.32);
        // Rain falls as thin slanted streaks and snow as round flakes, each antialiased within its cell.
        vec2 rs = vec2((wind.x - 0.5 * wind.y) * 2.5, wind.y * 0.5);
        vec2 rc = floor(rs), rf = fract(rs) - 0.5;
        float rain = step(0.925, grain(rc)) * (1.0 - aastep(0.09, abs(rf.x))) * (1.0 - smoothstep(0.25, 0.45, abs(rf.y)));
        vec2 fs = wind * 2.0;
        vec2 fc = floor(fs), ff = fract(fs) - 0.5 - (vec2(grain(fc + 1.3), grain(fc + 2.7)) - 0.5) * 0.4;
        float flake = step(0.95, grain(fc)) * (1.0 - aastep(0.14, length(ff)));
        base = mix(base, vec3(0.14,0.27,0.42), wet * 0.29);
        base += vec3(0.63,0.82,0.99) * mix(rain,flake,frost) * detail * wet * 0.55;
    }
    vec3 tint = COLOR.rgb * (0.49 + 0.67 * lum) * (1.0 + texture_bias);
    base = mix(base, tint, opacity);
    // Broad relief contrast and a warm key light over cool shadow.
    float ridge = clamp((lum - 0.48) * 1.65, -0.48, 0.58);
    base *= vec3(1.0) + ridge * vec3(0.46, 0.36, 0.25);
    base += vec3(0.014, 0.027, 0.045) * max(0.0, -ridge);
    float edge = clamp(0.48*facet+0.72*crest,-0.22,0.24);
    base *= 1.0 + edge;
    base += vec3(0.96,0.75,0.46)*max(edge,0.0)*0.28;
    // Preserve snowy ridges even at high political opacity.
    float alpine = smoothstep(0.71,0.94,lum)*smoothstep(0.04,0.21,abs(facet)+abs(crest));
    base = mix(base, ground*vec3(0.93,0.98,1.05), alpine*opacity*0.62);
    float built = 0.0, glow = 0.0, fires = 0.0;
    vec3 fire_glow = vec3(0.0);
    vec4 u = texture(urban, UV);
    if (cities && u.r > 0.0) {
        vec3 town = city(position, u, built, glow);
        // Cities keep a trace of the national tint so borders still read through them.
        town = mix(town, tint, opacity * 0.18);
        base = mix(base, town, built);
        if (u.a > 0.0) {
            // War: scorched blocks spread with intensity, and fires flicker among them.
            float war = u.a;
            // Patches of burnt-out blocks: about a quarter of the city at full intensity, soot rather than black.
            float scorch = smoothstep(0.46, 0.36, fbm(position * 0.7 + 3.1) + (1.0 - war) * 0.3) * built;
            vec3 char_col = vec3(0.22, 0.20, 0.18) * (0.75 + 0.5 * fbm(position * 6.0));
            base = mix(base, char_col, scorch * 0.7);
            vec2 fc = floor(position / 1.3);
            float pick = grain(fc + 41.0);
            vec2 spot = (fc + 0.25 + 0.5 * vec2(grain(fc + 5.0), grain(fc + 9.0))) * 1.3;
            float px = fwidth(position.x);
            // A minimum radius of about two pixels keeps fires visible when zoomed out.
            float radius = max(0.22 + 0.3 * grain(fc + 13.0), px * 2.5);
            float lick = 0.75 + 0.25 * sin(TIME * (5.0 + 4.0 * pick) + pick * 40.0) * clouds(position * 4.0 + vec2(0.0, -TIME * 3.0));
            float d = length(position - spot) / (radius * lick);
            float on = step(pick, war * 0.5) * built;
            float flame = (1.0 - smoothstep(0.55, 1.0, d)) * on;
            fire_glow = mix(vec3(1.0, 0.72, 0.3), vec3(0.9, 0.3, 0.05), smoothstep(0.0, 0.8, d));
            vec3 fire_col = mix(vec3(1.0, 0.92, 0.55), vec3(0.95, 0.32, 0.06), smoothstep(0.0, 0.8, d));
            base = mix(base, fire_col, flame);
            glow += scorch * 0.1 * war;
            fires = flame;
        }
    }
    if (cover.a > 0.9) base = vec3(0.12,0.36,0.50);
    float river = bicubic(water, uv).r;
    vec3 blue = mix(vec3(0.29,0.63,0.76), vec3(0.10,0.31,0.47), smoothstep(0.79,1.0,river));
    vec3 lit = mix(base, blue, smoothstep(0.05,0.6,river) * (0.96 - 0.18 * opacity));
    float dark = darkness(position);
    if (dark > 0.0)
        lit = mix(lit, lit * night_dim + vec3(1.0,0.76,0.42) * glow * built * 1.15 + fire_glow * fires, dark);
    COLOR.rgb = lit;
}
