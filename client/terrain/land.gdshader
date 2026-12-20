shader_type canvas_item;
uniform sampler2D relief : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D landform : filter_linear_mipmap, repeat_disable;
uniform sampler2D water : filter_linear_mipmap, repeat_disable;
uniform sampler2D biomes : filter_linear_mipmap, repeat_enable;
uniform sampler2D forecast : filter_nearest, repeat_disable;
uniform sampler2D paper : filter_linear_mipmap, repeat_enable;
uniform sampler2D shore : filter_linear_mipmap, repeat_disable;
uniform vec2 extent;
uniform bool political;
uniform float political_opacity = 0.55;
uniform bool weather;
uniform int quality = 2;
// Integer numbers of repeats in X keep both sides of longitude 180 in phase.
vec2 atlas_uv(vec2 p, float span) {
    return vec2(p.x * round(extent.x / span) / extent.x, p.y / span);
}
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
    return 1.0 - smoothstep(-0.12, 0.08, dot(n, sun));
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
    mask = cover <= 0.0 ? 0.0 : (1.0 - smoothstep(thr - e, thr + e, n)) * mix(0.85, 1.0, detail);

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
    float street = gridline(q, mix(0.036, 0.059, 1.0 - inner));
    // Discontinuous rows are local streets. The broader avenues cross several
    // rows, with neighborhood-specific spacing and gentler light falloff.
    vec2 avenue = rot * (p / scale) / vec2(5.0+floor(grain(dcell+7.5)*4.0),7.0);
    float arterial = gridline(avenue, 0.013);
    float edge_aa = clamp(aa * 0.53,0.01,0.23);
    vec2 lot = fract(q);
    float face = smoothstep(0.66-edge_aa,0.89+edge_aa,lot.y);
    float cast = smoothstep(0.62-edge_aa,0.93+edge_aa,lot.x);
    if (!park && quality>=2) {
        // A sunlit parapet, shaded facade and short cast shadow per block.
        float height = mix(0.24,0.95,tone)*inner;
        if (industry) height *= 0.38;
        roof *= 1.0 + detail * height * (0.22-0.49*face-0.38*cast);
        if (industry) {
            float bay = fract(q.x*2.0);
            roof *= 1.0+0.29*(bay-0.5)*detail;
        }
    }
    vec3 near = mix(roof, vec3(0.24,0.26,0.275), street * mix(0.43,0.75,inner));
    near = mix(near,vec3(0.68,0.64,0.562),arterial*0.78);
    vec3 far = mix(vec3(0.50,0.49,0.44), vec3(0.45,0.44,0.43), inner) * (0.9 + 0.2 * fbm(p * 0.6));
    float light = u.b;
    float flicker = 0.08 + 0.87*grain(cell+29.0);
    float windows = (park ? 0.0 : inner * footprint * smoothstep(0.22,0.82,b) * 0.56);
    float lamps = street * flicker * 0.42 + arterial * mix(0.21,0.58,pick);
    glow = light * mix(0.13+0.29*inner,lamps*(0.46+0.54*inner)+windows,detail);
    return mix(far, near, detail);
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
    vec3 ground = texture(relief, uv).rgb;
    vec4 local = texture(forecast, UV);
    vec4 cover = texture(forecast, UV + vec2(0.0, 0.5));
    vec3 grain_map = texture(paper,atlas_uv(position,183.0)).rgb;
    vec3 detail_map = texture(paper,atlas_uv(position,37.0)).rgb;
    vec3 forms = texture(landform,uv).rgb;
    float fine = detail_map.g;
    vec3 micro = texture(paper,atlas_uv(position,12.3) + detail_map.rb*0.031).rgb;
    float detail = 1.0 - smoothstep(0.4,2.1,fwidth(position.x));
    float lum = dot(ground,vec3(0.30,0.55,0.15));
    // Blended cover is normalized against the land mask at the coasts. Distort with
    // periodic microrelief so clearings do not follow administrative boundaries.
    vec4 ecotone = texture(biomes,uv + (grain_map.rg-0.5)*13.0/extent);
    float code = round(local.a*255.0);
    float kind = mod(code,128.0);
    float blend = code>=128.0 ? 0.0 : 0.94;
    float jungle = mix(float(kind==2.0),ecotone.g,blend);
    float forest = mix(float(kind==1.0 || kind==2.0),min(1.0,ecotone.r+ecotone.g),blend);
    float sand = mix(float(kind==6.0),ecotone.b,blend);
    float alpine = float(kind==3.0);
    float hills = float(kind==4.0);
    float tundra = mix(float(kind==5.0),ecotone.a,blend);
    float marsh = float(kind==7.0);
    float coast = texture(shore,uv).r;
    float relief_strength = smoothstep(0.13,0.78,forms.g)*(1.0-smoothstep(0.23,0.88,coast));
    float ridges = clamp(relief_strength + 0.14*hills + 0.27*alpine,0.0,1.0);
    float summit = smoothstep(0.34,0.94,forms.b+(grain_map.b-0.5)*0.42);
    float dry = smoothstep(0.0,0.22,ground.r-ground.b-0.056);
    float meadow_mix = smoothstep(0.21,0.79,grain_map.r*0.7+detail_map.r*0.3);
    vec3 meadow = mix(vec3(0.24,0.33,0.17),vec3(0.57,0.56,0.30),meadow_mix);
    vec3 canopy = mix(vec3(0.055,0.17,0.13),vec3(0.23,0.36,0.18),grain_map.g);
    vec3 biome = mix(meadow,canopy,clamp(forest*0.73+(1.0-dry)*(1.0-meadow_mix)*0.63,0.0,1.0));
    biome = mix(biome,vec3(0.43,0.43,0.34),tundra*0.8);
    float dunes = sin(position.y*3.5 + 7.0*grain_map.r + 1.3*sin(atlas_uv(position,11.64).x*6.2831853));
    vec3 ochre = mix(vec3(0.58,0.33,0.16),vec3(0.92,0.76,0.49),grain_map.r)+dunes*0.045*detail;
    biome = mix(biome,ochre,max(sand*0.96,dry*0.7));
    // Plant communities follow the Miller latitude, land cover and local moisture.
    float m = miller_top-position.y/(extent.x/6.2831853);
    float latitude = abs((atan(exp(m/1.25))-0.78539816)/0.4);
    float boreal = smoothstep(0.84,1.14,latitude)*forest;
    float savanna = (1.0-smoothstep(0.33,0.58,latitude))*dry*(1.0-sand)*(1.0-forest);
    biome = mix(biome,vec3(0.49,0.42,0.225),0.6*savanna);
    biome = mix(biome,vec3(0.106,0.255,0.217),0.50*boreal);
    biome = mix(biome,vec3(0.047,0.246,0.149)+vec3(0.12,0.135,0.034)*fine,0.76*jungle);
    float plains = (1.0-smoothstep(0.13,0.39,ridges))*(1.0-max(forest,max(sand,tundra)));
    if (quality>=2) {
        // Illustrative field parcels, not simulated farm sites.
        vec2 parcel_uv = mat2(vec2(0.88,0.47),vec2(-0.47,0.88))*position*vec2(1.3,2.4)+0.47*grain_map.rg;
        float crop = grain(floor(parcel_uv));
        float seam = smoothstep(0.025,0.13,min(fract(parcel_uv.x),fract(parcel_uv.y)));
        float fields = plains*detail*smoothstep(0.35,0.67,grain_map.g)*(1.0-smoothstep(0.88,1.2,latitude));
        biome = mix(biome,mix(vec3(0.22,0.30,0.13),vec3(0.71,0.59,0.32),crop)*(0.78+0.22*seam),fields*0.49);
    }
    vec3 rock = mix(vec3(0.19,0.23,0.26),vec3(0.55,0.49,0.39),summit);
    vec3 base = mix(biome,rock,ridges*(0.35+0.58*summit));
    base = mix(base,cover.rgb,0.03);
    float reeds = smoothstep(0.36,0.68,micro.g*0.63 + grain_map.b*0.37);
    base = mix(base,mix(vec3(0.123,0.257,0.24),vec3(0.307,0.38,0.179),reeds),0.72*marsh);
    float opacity = political ? political_opacity : 0.0;
    float pigment = dot(COLOR.rgb,vec3(0.3,0.55,0.15));
    // At atlas scale let relief contribute mostly value. Local ochre or
    // forest hues used to turn blues grey and change greens across a border.
    float atlas_weight = smoothstep(0.18,1.05,fwidth(position.x));
    float land_value = dot(base,vec3(0.25,0.62,0.13));
    vec3 tint = clamp(mix(vec3(pigment),COLOR.rgb,1.06),0.03,1.0);
    vec3 wash = tint * clamp(0.79+land_value*0.35,0.80,1.08);
    float ink = opacity + opacity*(1.0-opacity)*(0.55+0.27*atlas_weight);
    base = mix(base,wash,ink);
    float frost = 0.0;
    if (weather) {
        if (cover.a > 0.6 && cover.a < 0.9)
            base = mix(base, vec3(0.22,0.53,0.69),0.55);
        else if (cover.a > 0.4 && cover.a < 0.6)
            base *= vec3(0.76,0.82,0.90);
        else if (cover.a > 0.1 && cover.a < 0.4)
            base = mix(base, vec3(0.83,0.53,0.19) * lum,0.45);
        frost = smoothstep(0.14,1.0,local.r + 0.27*(meadow_mix-0.5) + 0.29*ridges*summit);
        base = mix(base, vec3(0.81,0.47,0.16), local.b * (0.11 + 0.43 * forest));
        base = mix(base,vec3(0.73,0.81,0.87),frost*mix(0.56,0.19,opacity));
        float wet = smoothstep(0.26, 0.96, local.g);
        vec2 wind = position - vec2(drift * 0.5, drift);
        float haze = 0.65 * clouds(wind * 0.048) + 0.35 * clouds(wind * 0.19);
        float cloud = smoothstep(0.42, 0.78, haze) * smoothstep(0.18, 0.75, local.g);
        base = mix(base, vec3(0.87,0.93,0.98), cloud * 0.22);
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
    // Illuminate both natural materials and political pigment with the same shaded relief.
    float snow_line = 0.85-0.27*smoothstep(0.25,1.17,latitude);
    float snow = smoothstep(0.51,0.94,ridges)*smoothstep(snow_line-0.17,snow_line+0.15,
        summit+0.17*frost-0.22*sand+0.135*(micro.b-0.5));
    base = mix(base,vec3(0.82,0.88,0.93),snow*0.42);
    float chisel = (lum - 0.72)*1.54 + (forms.r-0.5)*0.76;
    float light = clamp(chisel*(0.40+0.63*ridges) + 0.18*(summit-0.5)*ridges, -0.58,0.47);
    base *= 0.94 + 0.16*meadow_mix + 0.21*(grain_map.b-0.5) + (0.12+forest*0.17)*(fine-0.5);
    float scree = (micro.r - 0.5)*0.41 + (micro.g - 0.5)*0.26;
    base *= 1.0 + light * (0.78 - 0.18*opacity) + detail * scree * (0.19 + 0.49*ridges);
    base += vec3(0.098,0.083,0.058)*detail*ridges*smoothstep(0.64,0.88,micro.b);
    base = base / (1.0 + max(base-vec3(0.76),vec3(0.0))*0.78);
    base += vec3(0.23,0.16,0.065)*max(light,0.0) + vec3(0.018,0.038,0.072)*max(-light,0.0);
    base = mix(base,vec3(0.94,0.79,0.48),0.35*smoothstep(0.74,1.0,coast));
    // Use the relief-derived height texture to give ridgelines a consistent NW key and cool lee shadows.
    if (quality>=2) {
        vec2 step_uv = vec2(0.84,0.63)/extent;
        float near_h = texture(landform,uv-step_uv).b;
        float far_h = texture(landform,uv-4.5*step_uv).b;
        float lee = smoothstep(0.02,0.34,max(near_h-forms.b,(far_h-forms.b)*0.8));
        float crest = smoothstep(0.015,0.23,forms.b-near_h);
        float clarity = (0.43+0.57*detail)*(1.0-opacity*0.48);
        base *= 1.0-lee*clarity*ridges*vec3(0.48,0.33,0.22);
        base += crest*clarity*ridges*vec3(0.18,0.14,0.09);
        // Local curvature separates peaks from valleys even on faces parallel to the sun.
        // Attenuate on political maps to preserve the country pigments.
        float opposite_h = texture(landform,uv+step_uv).b;
        vec2 cross_uv = vec2(-step_uv.y,step_uv.x);
        float east_h = texture(landform,uv+cross_uv).b;
        float west_h = texture(landform,uv-cross_uv).b;
        float across_h = east_h + west_h;
        // Central differences give directional normals without displacing selection polygons.
        vec2 gradient = vec2(opposite_h-near_h,east_h-west_h);
        float slope = length(gradient);
        vec3 normal_h = normalize(vec3(-gradient*3.2,1.0));
        float key_light = dot(normal_h,normalize(vec3(-0.87,0.19,0.64)));
        float face_weight = ridges*clarity*(0.67+0.33*smoothstep(0.025,0.25,slope));
        base *= 1.0+(key_light-0.55)*0.32*face_weight;
        float snow_pack = snow*(1.0-smoothstep(0.13,0.47,slope));
        base = mix(base,vec3(0.76,0.835,0.89)+key_light*0.14,0.58*snow_pack*clarity);
        if (quality==3) {
            vec2 diagonal = vec2(step_uv.x,-step_uv.y)*2.6;
            float shelter = (texture(landform,uv+diagonal).b+texture(landform,uv-diagonal).b)*0.5-forms.b;
            base *= 1.0-0.19*smoothstep(0.01,0.23,shelter)*face_weight;
        }
        float bend = forms.b - 0.25*(near_h+opposite_h+across_h);
        float basin = smoothstep(0.012,0.14,-bend)*ridges*clarity;
        float spine = smoothstep(0.02,0.18,bend)*ridges*clarity;
        base = mix(base,base*vec3(0.54,0.69,0.85)+vec3(0.035,0.065,0.092),basin);
        base += vec3(0.12,0.094,0.065)*spine*(1.0-lee);
        base = mix(base,vec3(0.67,0.79,0.87),0.19*snow*lee*clarity);
    }
    // Roll off bright snow highlights instead of clipping the relief to white.
    vec3 excess = max(base-vec3(0.78),vec3(0.0));
    base = base-excess+excess/(vec3(1.0)+4.5*excess);
    // Soft canopy clumps, with the windward edge caught by the sun.
    float crowns = smoothstep(0.41,0.66,micro.g+0.21*(fine-0.5));
    float trees = forest * detail * (1.0-frost) * (1.0-snow);
    base = mix(base,base*vec3(0.51,0.77,0.68),0.48*trees*crowns);
    base += trees*smoothstep(0.51,0.63,micro.g)*(1.0-smoothstep(0.63,0.70,micro.g))*vec3(0.059,0.074,0.027);
    // Compress highlights on the political atlas so country names remain legible.
    base=mix(base,base*vec3(0.91,0.94,0.96)+vec3(0.023,0.026,0.035),opacity);
    float built = 0.0, glow = 0.0, fires = 0.0;
    vec3 fire_glow = vec3(0.0);
    vec4 u = texture(urban, UV);
    if (cities && u.r > 0.0) {
        vec3 town = city(position, u, built, glow);
        // Cities keep a trace of the national tint so borders still read through them.
        town = mix(town, tint, opacity * 0.18);
        base = mix(base, town, built * (1.0 - 0.45 * opacity));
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
    float river = quality>0 ? bicubic(water, uv).r : texture(water,uv).r;
    float wetland = plains * smoothstep(0.38,0.91,local.g) * smoothstep(0.02,0.24,river+coast*0.16);
    base = mix(base,vec3(0.16,0.34,0.265),wetland*0.46*(1.0-built)*(1.0-opacity));
    vec3 blue = mix(vec3(0.29,0.63,0.76), vec3(0.10,0.31,0.47), smoothstep(0.79,1.0,river));
    float bank_mask = smoothstep(0.008,0.12,river)*(1.0-smoothstep(0.17,0.48,river));
    base *= vec3(1.0)-vec3(0.25,0.15,0.09)*bank_mask*detail*(1.0-0.6*opacity);
    vec3 lit = mix(base, blue, smoothstep(0.05,0.6,river) * (0.96 - 0.18 * opacity));
    float dark = darkness(position);
    if (dark > 0.0)
        lit = mix(lit, lit * night_dim + vec3(1.0,0.76,0.42) * glow * built * 1.15 + fire_glow * fires, dark);
    if (weather && quality>=2) lit = mix(lit,atmosphere(lit,position),1.0-dark);
    COLOR.rgb = lit;
}
