shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

global uniform float usm_highlight;
uniform float clock;
uniform vec3 zenith;
uniform vec3 middle;
uniform vec3 horizon;
uniform vec3 cloud_light;
uniform vec3 cloud_tone;
uniform vec3 cloud_dark;
uniform vec3 glow;
uniform vec3 body_color;
uniform vec3 body = vec3(0.0, 1.0, 0.0);
uniform float body_size = 0.05;
uniform float shine;
uniform float moon;
uniform float rays;
uniform float stars;
uniform float cover;
uniform float overcast;
varying vec3 way;

void vertex() {
    way = VERTEX;
    vec4 clip = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * VERTEX, 1.0);
    clip.z = mix(CLIP_SPACE_FAR, 1.0, 0.000001) * clip.w;
    POSITION = clip;
}

float hash1(float n) { return fract(sin(n * 91.3458) * 4751.5453); }
float hash2(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
vec3 hash3(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.xxy + p.yxx) * p.zyx);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash2(i), hash2(i + vec2(1.0, 0.0)), f.x), mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0)), f.x), f.y);
}

float layers(vec2 p) { return noise(p) * 0.54 + noise(p * 2.13 + 5.2) * 0.27 + noise(p * 4.41 + 1.7) * 0.13 + noise(p * 9.07 + 8.3) * 0.06; }

void cloud(inout vec3 color, vec3 d, float azimuth, float height, float seed, float size, float px) {
    vec3 c = vec3(sin(azimuth) * cos(height), sin(height), cos(azimuth) * cos(height));
    float z = dot(d, c);
    if (z < 0.4) return;
    vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), c));
    vec3 above = cross(c, right);
    vec2 p = vec2(dot(d, right), dot(d, above)) / (z * size);
    if (abs(p.x) > 1.86 || p.y < -0.16 || p.y > 0.99) return;
    px = max(px / size, 0.002);
    vec3 light = normalize(vec3(dot(body, right), dot(body, above) + 0.35, 0.45 - dot(body, c)));

    vec2 q = p + vec2(clock * 0.0016, -clock * 0.0022);
    vec2 bend = vec2(noise(q * 5.0 + seed), noise(q * 5.0 - seed)) - 0.5;
    vec2 curl = vec2(noise(q * 13.0 - seed), noise(q * 13.0 + seed)) - 0.5;
    vec2 curd = vec2(noise(q * 31.0 + seed), noise(q * 31.0 - seed)) - 0.5;
    vec2 hand = p + bend * 0.13 + curl * 0.060 + curd * 0.022;

    float all = 0.0, body_of = 0.0;
    vec3 normal = vec3(0.0);
    for (int i = 0; i < 12; ++i) {
        float k = float(i);
        if (abs(hand.x - (k - 5.5) * 0.235) > 0.55) continue;
        float a = hash1(seed + k * 7.31), b = hash1(seed * 1.7 + k * 3.17);
        float x = (k - 5.5) * 0.235 + (a - 0.5) * 0.30;
        float swell = max(0.0, 1.0 - x * x * 0.62);
        float r = (0.15 + 0.23 * b) * (0.40 + 0.60 * swell);
        r *= 1.0 + 0.04 * sin(clock * 0.06 * (0.6 + a) + k * 2.1 + seed);
        vec2 at = hand - vec2(x, 0.06 + 0.42 * swell * swell * a);
        float inside = 1.0 - dot(at, at) / (r * r);
        body_of = max(body_of, inside * r);
        if (inside <= 0.0) continue;
        float bulge = sqrt(inside);
        float weight = exp(16.0 * r * bulge) - 1.0;
        normal += vec3(at / r, bulge) * weight;
        all += weight;
    }
    float reach = 1.25 + 0.5 * hash1(seed + 9.1);
    float bank = 0.13 * (1.0 - pow(abs(hand.x) / reach, 2.0)) - abs(hand.y - 0.05);
    if (bank > 0.0) {
        float weight = exp(16.0 * bank) - 1.0;
        normal += vec3(0.0, (hand.y - 0.05) * 6.0, 0.8) * weight;
        all += weight;
        body_of = max(body_of, bank);
    }
    float there = smoothstep(0.0, 0.020 + px, body_of);
    there *= smoothstep(-0.10, 0.10, p.y + bend.x * 0.10 + curl.y * 0.06);
    if (there <= 0.001) return;
    normal = normalize(normal / max(all, 0.0001) + vec3(curl * 0.35 + curd * 0.30, 0.0));

    float lit = dot(normal, light) * 0.5 + 0.5;
    lit += (p.y - 0.28) * 0.35;
    vec3 tone = mix(cloud_dark, cloud_tone, smoothstep(0.18, 0.50, lit));
    tone = mix(tone, cloud_light, smoothstep(0.50, 0.80, lit));
    float behind = smoothstep(0.45, 1.0, dot(d, body)) * shine * (1.0 - overcast);
    float edge = 1.0 - smoothstep(0.0, 0.085, body_of);
    tone = mix(tone, mix(cloud_light, body_color, 0.6), edge * (0.18 + 0.72 * behind));
    tone = mix(tone, mix(horizon, middle, 0.35), 0.62 * (1.0 - smoothstep(-0.02, 0.42, p.y)) * (1.0 - overcast * 0.5));
    tone = mix(tone, horizon, 0.90 * (1.0 - smoothstep(0.01, 0.30, d.y)));
    color = mix(color, tone, there);
}

void clouds(inout vec3 color, vec3 d, float turn, float px, float height, float count, float size, float speed, float seed) {
    float largest = 1.27 * size;
    float bottom = (sin(0.8 * height) - 0.16 * largest) * inversesqrt(1.0 + 4.5 * largest * largest);
    if (d.y < bottom || d.y > sin(1.25 * height) + largest) return;
    float cell = TAU / count;
    float a = turn + clock * speed;
    float k = floor(a / cell);
    float other = a / cell - k > 0.5 ? k + 1.0 : k - 1.0;
    for (int i = 0; i < 2; ++i) {
        float at = i == 0 ? min(k, other) : max(k, other);
        float s = mod(at, count) * 13.7 + seed;
        if (hash1(s) > cover) continue;
        float azimuth = (at + 0.5 + 0.5 * (hash1(s + 1.3) - 0.5)) * cell - clock * speed;
        cloud(color, d, azimuth, height * (0.8 + 0.45 * hash1(s + 2.9)), s + 0.37, size * (0.72 + 0.55 * hash1(s + 4.7)), px);
    }
}

void fragment() {
    vec3 d = normalize(way);
    float px = 0.75 * (length(dFdx(d)) + length(dFdy(d)));
    float turn = atan(d.x, d.z);
    float up = max(d.y, 0.0);
    float open = 1.0 - overcast;

    float rise = pow(up, 0.70);
    vec3 color = mix(horizon, middle, smoothstep(0.02, 0.46, rise));
    color = mix(color, zenith, smoothstep(0.36, 0.98, rise));

    if (stars > 0.01 && d.y > 0.02) {
        float shown = stars * open * smoothstep(0.02, 0.40, d.y);
        float river = dot(d, normalize(vec3(0.62, 0.30, -0.72)));
        vec2 along = vec2(atan(d.y, d.x) * 2.2, river * 5.0);
        float milk = exp(-river * river * 13.0) * smoothstep(0.30, 0.78, layers(along * 1.6 + 3.0));
        color += mix(vec3(0.10, 0.16, 0.34), vec3(0.30, 0.20, 0.42), layers(along + 20.0)) * milk * shown * 0.85;
        for (int i = 0; i < 2; ++i) {
            float scale = i == 0 ? 46.0 : 88.0;
            vec3 g = d * scale, cell = floor(g), h = hash3(cell + float(i) * 71.0);
            float r = (i == 0 ? 0.10 + 0.13 * h.y * h.y : 0.10) + px * scale * 0.4;
            float star = step(i == 0 ? 0.80 : 0.72 - 0.25 * milk, h.x) * smoothstep(r, r * 0.25, length(g - cell - 0.5 - 0.3 * (h.yzx - 0.5)));
            float twinkle = 0.70 + 0.30 * sin(clock * (0.5 + 1.6 * h.z) + h.y * 40.0);
            color += mix(vec3(0.70, 0.82, 1.0), vec3(1.0, 0.90, 0.78), h.z) * star * twinkle * shown * (i == 0 ? 0.95 : 0.45);
        }
    }

    float facing = dot(d, body), bright = 0.0;
    if (shine > 0.001) {
        float seen = shine * open;
        float off = acos(clamp(facing, -1.0, 1.0));
        float low = 1.0 - smoothstep(0.0, 0.55, d.y);
        color = mix(color, glow, seen * rays * low * 0.55 * exp(-off * 1.15));
        color = mix(color, glow, seen * (0.30 + 0.35 * rays) * exp(-off * 3.4));
        color = mix(color, mix(glow, body_color, 0.7), seen * 0.60 * exp(-max(off - body_size, 0.0) * 13.0));
        if (facing > 0.2) {
            vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), body));
            vec2 m = vec2(dot(d, right), dot(d, cross(body, right))) / (facing * body_size);
            float l = length(m), pm = px / body_size;
            float spin = atan(m.y, m.x);
            float beam = 0.5 + 0.5 * sin(spin * 7.0 + clock * 0.020) * sin(spin * 4.0 - clock * 0.013 + 1.3);
            color = mix(color, mix(glow, body_color, 0.4), smoothstep(0.45, 1.0, beam) * smoothstep(0.8, 3.5, l) * exp(-off * 3.0) * rays * seen * 0.26);
            vec3 face = body_color;
            if (moon > 0.5 && l < 1.0 + pm + 0.03) {
                float seas = smoothstep(0.42, 0.66, layers(m * 1.35 + 14.0));
                float ball = sqrt(max(0.0, 1.0 - l * l));
                face *= mix(vec3(1.0), vec3(0.72, 0.78, 0.92), seas);
                face *= mix(vec3(0.42, 0.50, 0.78), vec3(1.0), smoothstep(-0.25, 0.55, dot(vec3(m, ball), normalize(vec3(0.62, 0.35, 0.55)))));
            } else {
                face = mix(face, vec3(1.0), smoothstep(1.0, 0.35, l) * 0.8);
            }
            float disc = smoothstep(1.0 + pm + 0.03, 1.0 - pm - 0.03, l) * seen;
            color = mix(color, face, disc);
            bright = disc;
        }
    }

    if (d.y > 0.08 && open > 0.0) {
        vec2 high = d.xz / (up + 0.16);
        high = vec2(high.x * 0.40 + high.y * 0.14, high.y * 1.5 - high.x * 0.5) + clock * vec2(0.0020, 0.0008);
        high.y += 0.35 * noise(high * 1.3);
        float veil = smoothstep(0.50, 0.82, layers(high * vec2(1.3, 2.6))) * smoothstep(0.08, 0.50, d.y) * open;
        color = mix(color, mix(cloud_light, glow, 0.25), veil * 0.32);
        bright *= 1.0 - veil * 0.32;
    }

    if (overcast > 0.001) {
        vec2 roof = d.xz / (up + 0.30) * 1.25 + clock * vec2(0.012, 0.005);
        vec2 fold = vec2(layers(roof * 0.9 + clock * 0.004), layers(roof * 0.9 + 17.0 - clock * 0.003)) - 0.5;
        float deep = layers(roof + fold * 1.9);
        float over = layers(roof + fold * 1.9 + vec2(0.10, 0.14));
        float relief = clamp(0.5 + (deep - over) * 3.6, 0.0, 1.0);
        vec3 storm = mix(cloud_dark, cloud_tone, smoothstep(0.32, 0.66, deep) * 0.75 + relief * 0.25);
        storm = mix(storm, cloud_light, smoothstep(0.55, 0.95, relief) * smoothstep(0.45, 0.70, deep) * 0.50);
        storm = mix(horizon, storm, smoothstep(0.02, 0.42, d.y));
        color = mix(color, storm, overcast);
    }

    if (cover > 0.01 && d.y > -0.02) {
        vec3 before = color;
        clouds(color, d, turn, px, 0.085, 13.0, 0.145, 0.0009, 3.0);
        clouds(color, d, turn, px, 0.200, 9.0, 0.220, 0.0014, 41.0);
        clouds(color, d, turn, px, 0.420, 6.0, 0.320, 0.0021, 83.0);
        clouds(color, d, turn, px, 0.850, 4.0, 0.300, 0.0028, 127.0);
        bright *= 1.0 - smoothstep(0.0, 0.10, length(before - color));
    }

    color = mix(horizon, color, smoothstep(0.0, 0.06, d.y));
    color += (hash2(FRAGCOORD.xy) - 0.5) / 255.0;
    vec3 light = OUTPUT_IS_SRGB ? color : pow(max(color, vec3(0.0)), vec3(2.2));
    ALBEDO = light * mix(1.0, max(usm_highlight, 1.0), bright);
    ALPHA = 1.0;
}
