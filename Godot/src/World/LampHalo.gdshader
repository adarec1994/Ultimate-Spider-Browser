shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

global uniform vec4 usm_mist;
global uniform float usm_glow;
global uniform float usm_highlight;
uniform float reach = 1400.0;
uniform vec4 signals[2];
varying flat vec3 tint;
varying flat float veil;

void vertex() {
    int light = int(INSTANCE_CUSTOM.x + 0.5);
    vec3 at = MODEL_MATRIX[3].xyz + vec3(0.0, light > 0 ? signals[light - 1].w : 0.0, 0.0), eye = MAIN_CAM_INV_VIEW_MATRIX[3].xyz, to_eye = eye - at;
    float size = length(MODEL_MATRIX[0].xyz), far = max(length(to_eye), 0.01);
    float facing = INSTANCE_CUSTOM.y > 0.5 ? smoothstep(0.05, 0.55, dot(to_eye / far, normalize(MODEL_MATRIX[2].xyz))) : 1.0;
    float seen = (1.0 - smoothstep(reach * 0.6, reach, far)) * facing * usm_glow * step(0.001, size);
    float wide = max(size, far * 0.0052);
    veil = usm_mist.a <= 0.0 ? 0.0 : 1.0 - exp(-usm_mist.a * max(far - 8.0, 0.0));
    tint = (light > 0 ? signals[light - 1].rgb : COLOR.rgb) * seen * mix(1.0, 0.45, smoothstep(150.0, 900.0, far)) * (1.0 - 0.8 * veil);
    vec4 place = VIEW_MATRIX * vec4(at + to_eye / far * min(0.45, far * 0.4), 1.0);
    place.xy += VERTEX.xy * 2.0 * wide * (1.0 + 0.6 * veil);
    POSITION = seen <= 0.0 ? vec4(0.0) : PROJECTION_MATRIX * place;
}

void fragment() {
    float r = length(UV * 2.0 - 1.0);
    if (r >= 1.0) discard;
    float rim = 1.0 - r;
    float heart = exp(-r * r * 90.0), body = exp(-r * r * 16.0) * 0.34 + rim * rim * 0.13;
    vec3 light = tint * body + mix(tint, vec3(max(tint.r, max(tint.g, tint.b))), 0.65) * heart * usm_highlight;
    ALBEDO = OUTPUT_IS_SRGB ? light : pow(max(light, vec3(0.0)), vec3(1.6));
}
