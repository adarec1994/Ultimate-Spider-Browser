shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear_mipmap;
global uniform float usm_glow;

void vertex() {
    POSITION = usm_glow <= 0.0 ? vec4(0.0) : vec4(VERTEX.xy * 2.0, 0.5, 1.0);
}

void fragment() {
    float wide = 0.055 * VIEWPORT_SIZE.y, sum = 0.0;
    float fine = log2(max(VIEWPORT_SIZE.y / 270.0, 1.0));
    vec3 light = vec3(0.0);
    for (int i = 0; i < 22; ++i) {
        float share = (float(i) + 0.5) / 22.0, far = share, turn = float(i) * 2.399963;
        vec3 there = textureLod(scene, SCREEN_UV + vec2(cos(turn), sin(turn)) * far * wide / VIEWPORT_SIZE, fine + 1.6 * share).rgb;
        if (!OUTPUT_IS_SRGB) there = pow(max(there, vec3(0.0)), vec3(0.4545));
        float weight = exp(-far * far * 3.0), peak = max(there.r, max(there.g, there.b));
        light += there * smoothstep(0.52, 0.95, peak) * weight;
        sum += weight;
    }
    vec3 own = textureLod(scene, SCREEN_UV, 0.0).rgb;
    if (!OUTPUT_IS_SRGB) own = pow(max(own, vec3(0.0)), vec3(0.4545));
    light *= 0.62 * usm_glow / sum * (1.0 - 0.8 * smoothstep(0.3, 0.9, max(own.r, max(own.g, own.b))));
    ALBEDO = OUTPUT_IS_SRGB ? light : pow(max(light, vec3(0.0)), vec3(1.6));
}
