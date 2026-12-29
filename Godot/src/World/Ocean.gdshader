shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_always, fog_disabled;

uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D specular_map : hint_default_black, repeat_disable, filter_linear;
uniform sampler2D coast : hint_default_black, repeat_disable, filter_linear;
uniform sampler2D water_map : hint_default_black, repeat_enable, filter_linear_mipmap_anisotropic;
#ifndef STILL_WATER
uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;
#endif
uniform float wave_scale;
uniform vec4 coast_map;
uniform vec3 sky_color;
uniform vec3 deep_color;
uniform vec3 glint_color;
uniform vec3 horizon;
uniform float clear_air;
uniform float coming = 1.0;
uniform vec3 mirrored;
uniform bool debug_volume;
global uniform float usm_painted;
global uniform vec4 usm_mist;
global uniform vec3 usm_gloom;
varying vec3 world;
varying vec4 tone;
varying vec2 gloss;

void vertex() {
    vec3 look = normalize(vec3(-VERTEX.x, CAMERA_POSITION_WORLD.y, -VERTEX.z));
    float flat_look = 1.0 - look.y * look.y, low = pow(1.0 - abs(look.y), 4.0);
    float deep = (1.0 - low) * inversesqrt(1.0 + max(0.0, CAMERA_POSITION_WORLD.y * 0.025));
    tone = clamp(vec4(mix(sky_color, deep_color, deep), 1.0 - pow(low, 8.0)), 0.0, 1.0);
    gloss = 0.5 - 0.25 * vec2(look.x, -look.z) * (1.0 + flat_look * flat_look);
    VERTEX.xz += CAMERA_POSITION_WORLD.xz;
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

#ifndef STILL_WATER
vec4 reflection(vec3 start, vec3 ray, mat4 projection, mat4 inverse_projection) {
    float t = 0.6;
    float previous = 0.0;
    vec2 hit_uv = vec2(0.0);
    float error = 0.0;
    float upper = 0.0;
    int hits = 0;
    for (int i = 0; i < 29; ++i) {
        vec3 p = start + ray * t;
        vec4 clip = projection * vec4(p, 1.0);
        vec2 uv = clip.xy / clip.w * 0.5 + 0.5;
        if (clip.w <= 0.0 || any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) break;
        float z = textureLod(depth, uv, 0.0).r;
        float ndc = mix(CLIP_SPACE_FAR, 1.0, z);
        vec4 point = inverse_projection * vec4(uv * 2.0 - 1.0, ndc, 1.0);
        float gap = point.z / point.w - p.z;
        if (gap > 0.0) {
            hit_uv = uv;
            error = gap;
            upper = t;
            hits++;
        } else {
            previous = t;
        }
        if (hits == 0) {
            t += 1.25 + 0.29 * t;
        } else {
            if (upper - previous < 0.25 + t * 0.008) break;
            t = (upper + previous) * 0.5;
        }
    }
    if (hits == 0) return vec4(0.0);
    vec2 edge = min(hit_uv, 1.0 - hit_uv);
    float weight = smoothstep(0.0, 0.065, min(edge.x, edge.y)) *
        (1.0 - smoothstep(1.0, 4.0 + 0.08 * t, error));
    return vec4(textureLod(scene, hit_uv, 1.15).rgb, weight);
}
#endif

void fragment() {
    vec3 eye = CAMERA_POSITION_WORLD - world;
    float d = length(eye);
    vec3 direction = normalize(eye);
    float up = abs(direction.y);
    vec2 game_xz = vec2(world.x, -world.z);
    vec2 mask_uv = (game_xz - coast_map.xy) / coast_map.zw;
    if (any(lessThan(mask_uv, vec2(0.0))) || any(greaterThan(mask_uv, vec2(1.0)))) discard;
    bool painted = usm_painted > 0.5;
    ivec2 cells = textureSize(coast, 0);
    vec4 mask = painted ? texelFetch(coast, min(ivec2(mask_uv * vec2(cells)), cells - 1), 0) : textureLod(coast, mask_uv, 0.0);
    if (mask.a <= 0.0) discard;
    vec2 st = game_xz * vec2(-1.0, 1.0) * wave_scale;
    vec4 wave = texture(diffuse, st);
    vec4 cross_wave = texture(diffuse, mat2(vec2(0.53, 0.27), vec2(-0.27, 0.53)) * st
        + vec2(0.016, -0.012) * TIME);
    float swell = texture(diffuse, st * vec2(0.14, 0.26) + vec2(0.018, -0.025) * TIME).a;
    vec2 slope = vec2(wave.a, cross_wave.a) - vec2(0.17);
    slope += (swell - 0.17) * vec2(0.45, 0.65);
    vec3 water, pattern = vec3(0.0);
    if (painted) {
        if (tone.a + wave.a <= 0.0) discard;
        water = clamp(wave.rgb * tone.rgb + wave.a * glint_color * texture(specular_map, gloss).rgb, 0.0, 1.0);
    } else {
        float grazing = pow(1.0 - up, 4.0);
        pattern = texture(water_map, st * 1.25 + vec2(0.014, 0.003) * TIME).rgb;
        pattern = mix(pattern, texture(water_map, st.yx * vec2(0.7, 1.3) - TIME * 0.009).rgb, 0.35);
        float altitude = inversesqrt(1.0 + max(0.0, CAMERA_POSITION_WORLD.y) * 0.025);
        vec3 tint = mix(sky_color, deep_color, (1.0 - grazing) * altitude);
        vec2 spec_uv = 0.5 - 0.25 * vec2(direction.x, -direction.z) * (1.0 + pow(1.0 - up * up, 2.0));
        vec3 highlight = texture(specular_map, spec_uv + slope * 0.04).rgb * glint_color;
        water = mix(2.0 * wave.rgb * tint, pattern, 0.40);
        water *= vec3(0.82, 0.94, 1.0);
        water += (1.5 * wave.a + 0.5 * cross_wave.a) * highlight;
        water += (slope.x * 0.105 + slope.y * 0.065) * glint_color;
    }
#ifndef STILL_WATER
    float reflectivity = (1.0 - smoothstep(420.0, 1000.0, d)) * (1.0 - up) * mask.r;
    if (reflectivity > 0.02) {
        vec3 ripple = normalize(vec3(slope.x * 0.029, 1.0, -slope.y * 0.021));
        vec3 ray = reflect(normalize(VERTEX), mat3(VIEW_MATRIX) * ripple);
        vec4 reflected = reflection(VERTEX, ray, PROJECTION_MATRIX, INV_PROJECTION_MATRIX);
        water = mix(water, reflected.rgb, reflected.a * reflectivity * 0.5);
    }
#endif
    if (!painted) {
        water = mix(pattern, water, 0.64 + 0.36 * mask.r);
        float sky_there = max(mirrored.r, max(mirrored.g, mirrored.b));
        if (sky_there > 0.0) {
            float shine = dot(water, vec3(0.34, 0.48, 0.18));
            water = mix(water, mirrored * (0.30 + 1.05 * shine), 0.80);
        }
        water = mix(water, horizon, smoothstep(420.0, 2350.0, d) * (1.0 - clear_air));
        if ((1.0 - pow(1.0 - up, 32.0) + wave.a) * mask.a <= 0.0) discard;
    }
    water *= usm_gloom;
    water = mix(water, usm_mist.rgb, (1.0 - exp(-usm_mist.a * max(d - 8.0, 0.0))) * (1.0 - clear_air));
    ALBEDO = OUTPUT_IS_SRGB ? water : pow(max(water, vec3(0.0)), vec3(2.2));
    ALPHA = coming;
}
