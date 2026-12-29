shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

global uniform vec4 usm_mist;
uniform sampler2D clouds : hint_default_white, repeat_enable, filter_linear_mipmap;
uniform vec3 high = vec3(0.6);
uniform vec3 low = vec3(0.3);
uniform float there;
uniform vec2 roll;
uniform vec4 flash;
varying vec3 way;

void vertex() {
    way = VERTEX;
    vec4 clip = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * VERTEX, 1.0);
    clip.z = mix(CLIP_SPACE_FAR, 1.0, 0.0000012) * clip.w;
    POSITION = clip;
}

void fragment() {
    vec3 d = normalize(way);
    float up = max(d.y, 0.0);
    vec2 roof = d.xz / (up + 0.24);
    float broad = texture(clouds, roof * 0.21 + roll).g, fine = texture(clouds, roof * 0.53 + roll * 1.9 + 0.37).g;
    float puff = smoothstep(0.31, 0.47, broad * 0.66 + fine * 0.34);
    puff = mix(puff, (floor(puff * 4.0) + smoothstep(0.35, 0.65, fract(puff * 4.0))) * 0.25, 0.65);
    vec3 color = mix(low, high, puff);
    color = mix(mix(low, high, 0.62), color, smoothstep(0.03, 0.42, d.y));
    float near = pow(max(dot(d, flash.xyz), 0.0), 7.0);
    color += vec3(0.80, 0.76, 1.0) * flash.w * (0.10 + 0.75 * near) * (0.45 + 0.55 * puff);
    float mist = usm_mist.a <= 0.0 ? 0.0 : 1.0 - exp(-usm_mist.a * 170.0 / (up + 0.055));
    float all = 1.0 - (1.0 - there) * (1.0 - mist);
    if (all <= 0.002) discard;
    color = (color * there * (1.0 - mist) + usm_mist.rgb * mist) / all;
    ALBEDO = OUTPUT_IS_SRGB ? color : pow(max(color, vec3(0.0)), vec3(2.2));
    ALPHA = all;
}
