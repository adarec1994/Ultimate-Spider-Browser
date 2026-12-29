shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform sampler2D picture : repeat_disable, filter_linear_mipmap;
uniform vec3 tone = vec3(1.0);
uniform float there;
const float LOWEST = -0.65;
const float TALL = 1.9635;
varying vec3 way;

void vertex() {
    way = VERTEX;
    vec4 clip = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * VERTEX, 1.0);
    clip.z = mix(CLIP_SPACE_FAR, 1.0, 0.0000013) * clip.w;
    POSITION = clip;
}

void fragment() {
    vec3 d = normalize(way);
    float round_ = atan(d.x, d.z) / TAU * 4.0 + 4.5;
    float across = abs(fract(round_ * 0.5) * 2.0 - 1.0);
    float high = (asinh(d.y / max(length(d.xz), 0.0001)) - LOWEST) / TALL;
    vec3 color = textureLod(picture, vec2(across, 1.0 - clamp(high, 0.002, 0.998)), 0.0).rgb;
    color = mix(color, vec3(0.884, 0.834, 0.793), smoothstep(0.93, 1.12, high));
    color *= tone;
    ALBEDO = OUTPUT_IS_SRGB ? color : pow(max(color, vec3(0.0)), vec3(2.2));
    ALPHA = there;
}
