shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;

uniform sampler2D sprite : hint_default_white, filter_linear_mipmap, repeat_disable;
uniform bool splash;
uniform vec2 speed;
uniform vec2 min_size;
uniform vec2 max_size;
varying float strength;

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
    if (splash) {
        float age = fract(TIME * (1.1 + size) + phase) * 3.8;
        float width = mix(0.12, 0.34, size) * min(1.0, age * 4.0);
        extent = right * VERTEX.x * width + vec3(0.0, (VERTEX.y + 0.5) * width * 0.78 + 0.015, 0.0);
        UV.x = 0.5 * (UV.x + step(0.5, phase));
        strength = (1.0 - smoothstep(0.25, 1.0, age)) * 0.65;
    } else {
        vec2 scale = mix(min_size, max_size, size);
        float velocity = mix(speed.x, speed.y, size);
        float relative = mod(phase * 32.0 - TIME * velocity - eye.y + 16.0, 32.0) - 16.0;
        center.y = eye.y + relative;
        center.xz += (vec2(noise1(seed + 3.2), noise1(seed + 8.4)) - 0.5) * 2.25;
        extent = right * VERTEX.x * scale.x + vec3(0.0, VERTEX.y * scale.y, 0.0);
        float height = max(0.0, center.y + 0.5 * scale.y - base.y);
        strength = 0.46 * (1.0 - smoothstep(12.0, 16.0, abs(relative))) * min(height / scale.y, 1.0);
        center.y = max(center.y + extent.y, base.y);
        extent.y = 0.0;
    }
    float d = distance(eye, center);
    strength *= smoothstep(1.3, 4.0, d) * (1.0 - smoothstep(13.0, 20.0, d));
    POSITION = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(center + extent, 1.0));
}

void fragment() {
    vec4 texel = texture(sprite, UV);
    ALBEDO = texel.rgb;
    ALPHA = texel.a * strength;
}
