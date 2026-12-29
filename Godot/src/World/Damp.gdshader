shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;
global uniform vec4 usm_mist;
uniform float wet;
uniform float rain;
uniform float reach = 150.0;
uniform vec3 high = vec3(0.5);
uniform vec3 low = vec3(0.3);

void vertex() {
    POSITION = vec4(VERTEX.xy * 2.0, 0.5, 1.0);
}

float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), f.x), f.y);
}

vec2 rings(vec2 p) {
    vec2 slope = vec2(0.0);
    for (int k = 0; k < 2; ++k) {
        vec2 q = p * (k == 0 ? 1.7 : 2.6) + float(k) * 13.7, cell = floor(q);
        float seed = hash(cell + float(k) * 31.0), age = fract(TIME * (0.8 + 0.5 * seed) + seed * 7.0);
        vec2 off = q - cell - 0.5 - 0.3 * (vec2(hash(cell + 3.1), hash(cell + 8.7)) - 0.5);
        float far = length(off), wave = far - age * 0.45;
        slope += off / max(far, 0.01) * sin(clamp(wave * 34.0, -PI, PI)) * (1.0 - age) * step(hash(cell + floor(TIME * (0.8 + 0.5 * seed) + seed * 7.0)), 0.75);
    }
    return slope;
}

vec3 seen(vec2 uv, float z, mat4 inverse_projection) {
    vec4 at = inverse_projection * vec4(uv * 2.0 - 1.0, mix(CLIP_SPACE_FAR, 1.0, z), 1.0);
    return at.xyz / at.w;
}

void fragment() {
    float z = textureLod(depth, SCREEN_UV, 0.0).r;
    vec3 at = seen(SCREEN_UV, max(z, 0.000001), INV_PROJECTION_MATRIX);
    vec2 pixel = 1.0 / VIEWPORT_SIZE;
    vec3 right = seen(SCREEN_UV + vec2(pixel.x, 0.0), max(textureLod(depth, SCREEN_UV + vec2(pixel.x, 0.0), 0.0).r, 0.000001), INV_PROJECTION_MATRIX) - at;
    vec3 left = at - seen(SCREEN_UV - vec2(pixel.x, 0.0), max(textureLod(depth, SCREEN_UV - vec2(pixel.x, 0.0), 0.0).r, 0.000001), INV_PROJECTION_MATRIX);
    vec3 above = seen(SCREEN_UV + vec2(0.0, pixel.y), max(textureLod(depth, SCREEN_UV + vec2(0.0, pixel.y), 0.0).r, 0.000001), INV_PROJECTION_MATRIX) - at;
    vec3 below = at - seen(SCREEN_UV - vec2(0.0, pixel.y), max(textureLod(depth, SCREEN_UV - vec2(0.0, pixel.y), 0.0).r, 0.000001), INV_PROJECTION_MATRIX);
    float d = length(at);
    if (z <= 0.0000005 || d > reach) discard;
    vec3 across = dot(right, right) < dot(left, left) ? right : left, along = dot(above, above) < dot(below, below) ? above : below;
    float up = abs((mat3(INV_VIEW_MATRIX) * normalize(cross(across, along))).y);
    vec3 world = (INV_VIEW_MATRIX * vec4(at, 1.0)).xyz, eye = INV_VIEW_MATRIX[3].xyz;
    float lies = smoothstep(0.90, 0.985, up) * step(world.y, eye.y) * smoothstep(-2.0, -1.0, world.y);
    if (lies <= 0.0) discard;

    float pools = noise(world.xz * 0.33) * 0.62 + noise(world.xz * 1.25 + 9.0) * 0.38;
    float gloss = mix(0.30, 1.0, smoothstep(0.44, 0.60, pools));
    vec2 slope = (vec2(noise(world.xz * 3.1), noise(world.xz * 3.1 + 40.0)) - 0.5) * mix(0.075, 0.018, gloss);
    if (rain > 0.0 && d < 22.0) slope += rings(world.xz) * 0.07 * rain * (1.0 - smoothstep(9.0, 22.0, d));
    vec3 normal = normalize(vec3(slope.x, 1.0, slope.y)), look = normalize(world - eye);
    vec3 way = reflect(look, normal);
    way.y = max(way.y, 0.02);
    vec3 ray = mat3(VIEW_MATRIX) * normalize(way);

    float t = 0.35 + d * 0.012, before = 0.0, after = 0.0, gap = 0.0;
    vec2 hit = vec2(0.0);
    bool found = false;
    for (int i = 0; i < 24; ++i) {
        vec3 p = at + ray * t;
        vec4 clip = PROJECTION_MATRIX * vec4(p, 1.0);
        vec2 uv = clip.xy / clip.w * 0.5 + 0.5;
        if (clip.w <= 0.0 || any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) break;
        float over = seen(uv, max(textureLod(depth, uv, 0.0).r, 0.000001), INV_PROJECTION_MATRIX).z - p.z;
        if (over > 0.0) {
            hit = uv; gap = over; after = t; found = true;
        } else before = t;
        if (!found) t += 0.55 + 0.30 * t;
        else {
            if (after - before < 0.1 + t * 0.006) break;
            t = (after + before) * 0.5;
        }
    }
    float steep = clamp(way.y, 0.0, 1.0);
    vec3 sky = mix(mix(low, high, 0.62), low, steep);
    vec3 color = OUTPUT_IS_SRGB ? sky : pow(max(sky, vec3(0.0)), vec3(2.2));
    if (found) {
        vec2 rim = min(hit, 1.0 - hit);
        float sure = smoothstep(0.0, 0.08, min(rim.x, rim.y)) * (1.0 - smoothstep(1.5, 5.0 + 0.12 * t, gap));
        float blur = clamp(0.6 + t * 0.10, 0.6, 3.5);
        vec3 there = textureLod(scene, hit, blur).rgb * 0.5 + textureLod(scene, hit + vec2(0.0, 5.0 * pixel.y), blur).rgb * 0.25 + textureLod(scene, hit - vec2(0.0, 5.0 * pixel.y), blur).rgb * 0.25;
        color = mix(color, there, sure);
    }
    float graze = pow(1.0 - clamp(-look.y, 0.0, 1.0), 2.4);
    float mist = usm_mist.a <= 0.0 ? 0.0 : 1.0 - exp(-usm_mist.a * max(d - 8.0, 0.0));
    ALBEDO = color;
    ALPHA = clamp(wet * lies * gloss * (0.12 + 0.52 * graze), 0.0, 0.70) * (1.0 - mist) * (1.0 - smoothstep(reach * 0.65, reach, d));
}
