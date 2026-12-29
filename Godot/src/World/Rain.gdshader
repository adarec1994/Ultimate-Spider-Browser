shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D sprite : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform sampler2D second : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform sampler2D third : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform sampler2D fourth : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform int kind;
uniform vec2 speed;
uniform vec2 min_size;
uniform vec2 max_size;
uniform float amount = 1.0;
uniform vec2 wind;
uniform float reach = 20.0;
uniform vec3 light = vec3(1.0);
varying float strength;
varying flat float which;

const float CELL = 2.25;

float noise1(float seed) {
    return fract(sin(seed * 17.153) * 1854.49);
}

void vertex() {
    vec3 eye = INV_VIEW_MATRIX[3].xyz;
    vec3 base = MODEL_MATRIX[3].xyz;
    float seed = float(INSTANCE_ID) + 0.51;
    float phase = noise1(seed);
    float size = noise1(seed + 4.13);
    vec3 center = base;
    vec3 extent;
    vec3 right = normalize(vec3(INV_VIEW_MATRIX[0].x, 0.0, INV_VIEW_MATRIX[0].z) + vec3(0.00001, 0.0, 0.0));
    which = floor(phase * 3.999);
    strength = noise1(seed + 12.7) < amount ? 1.0 : 0.0;
    if (kind == 1) {
        float age = fract(TIME * (1.1 + size) + phase) * 3.8;
        float width = mix(0.16, 0.42, size) * min(1.0, age * 4.0);
        extent = right * VERTEX.x * width + vec3(0.0, (VERTEX.y + 0.5) * width * 0.78 + 0.015, 0.0);
        UV.x = 0.5 * (UV.x + step(0.5, phase));
        strength *= 1.0 - smoothstep(0.35, 1.0, age);
    } else if (kind == 2) {
        float falls = mix(1.1, 2.3, size);
        float relative = mod(phase * 18.0 - TIME * falls - eye.y + 9.0, 18.0) - 9.0;
        vec2 scatter = vec2(noise1(seed + 3.2), noise1(seed + 8.4)) - 0.5;
        float turn = TIME * (0.6 + size) + phase * 40.0;
        center.xz += scatter * CELL + wind * (-relative / falls) + 0.22 * vec2(sin(turn), cos(turn * 0.83));
        center.y = eye.y + relative;
        if (center.y < base.y) strength = 0.0;
        float wide = mix(0.030, 0.075, noise1(seed + 6.6));
        extent = (INV_VIEW_MATRIX[0].xyz * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * wide;
        strength *= 1.0 - smoothstep(7.0, 9.0, abs(relative));
    } else if (kind == 3) {
        float grown = smoothstep(0.0, 0.5, amount - 0.5 * noise1(seed + 12.7));
        float turn = phase * TAU, wide = mix(0.9, 2.3, size) * mix(0.6, 1.0, grown);
        vec2 flat_at = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * VERTEX.xy * wide;
        extent = vec3(flat_at.x, 0.022 + 0.0016 * distance(eye, base), flat_at.y);
        which = floor(noise1(seed + 9.9) * 3.999);
        strength = grown * 0.55;
    } else {
        vec2 scale = mix(min_size, max_size, size);
        float velocity = mix(speed.x, speed.y, size);
        float relative = mod(phase * 32.0 - TIME * velocity - eye.y + 16.0, 32.0) - 16.0;
        center.y = eye.y + relative;
        vec2 lean = wind / velocity;
        center.xz += (vec2(noise1(seed + 3.2), noise1(seed + 8.4)) - 0.5) * CELL - lean * relative;
        extent = right * VERTEX.x * scale.x + vec3(-lean.x, 1.0, -lean.y) * VERTEX.y * scale.y;
        float height = max(0.0, center.y + 0.5 * scale.y - base.y);
        strength *= 0.62 * (1.0 - smoothstep(12.0, 16.0, abs(relative))) * min(height / scale.y, 1.0);
        extent.y = max(center.y + extent.y, base.y) - center.y;
    }
    float d = distance(eye, center);
    strength *= (kind == 3 ? 1.0 : smoothstep(1.3, 3.0, d)) * (kind == 3 ? 1.0 - smoothstep(reach * 0.75, reach, d) : 1.0 - smoothstep(13.0, 20.0, d));
    POSITION = strength <= 0.0 ? vec4(2.0, 2.0, 2.0, 1.0) : PROJECTION_MATRIX * (VIEW_MATRIX * vec4(center + extent, 1.0));
}

void fragment() {
    vec4 texel;
    if (kind == 2) {
        float r = length(UV - 0.5) * 2.0, soft = fwidth(r);
        texel = vec4(mix(vec3(0.60, 0.68, 0.88), vec3(1.0), 1.0 - smoothstep(0.62 - soft, 0.70 + soft, r)), 1.0 - smoothstep(0.92 - soft, 0.95 + soft, r));
    } else if (kind == 3) {
        texel = which < 0.5 ? texture(sprite, UV) : which < 1.5 ? texture(second, UV) : which < 2.5 ? texture(third, UV) : texture(fourth, UV);
    } else {
        texel = texture(sprite, UV);
        if (kind == 0) texel.rgb = mix(texel.rgb, vec3(0.80, 0.79, 0.95), 0.55);
    }
    vec3 color = texel.rgb * light;
    ALBEDO = OUTPUT_IS_SRGB ? color : pow(max(color, vec3(0.0)), vec3(2.2));
    ALPHA = texel.a * strength;
}
