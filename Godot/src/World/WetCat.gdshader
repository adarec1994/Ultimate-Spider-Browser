shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform sampler2D face : repeat_disable, filter_linear_mipmap;
uniform vec3 body = vec3(0.0, 1.0, 0.0);
uniform float size = 0.17;
uniform float there;
uniform float turn;
varying vec3 way;

void vertex() {
    way = VERTEX;
    vec4 clip = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * VERTEX, 1.0);
    clip.z = mix(CLIP_SPACE_FAR, 1.0, 0.0000014) * clip.w;
    POSITION = clip;
}

void fragment() {
    vec3 d = normalize(way);
    float facing = dot(d, body);
    if (facing < 0.3) discard;
    vec3 right = normalize(cross(body, vec3(0.0, 1.0, 0.0)));
    vec2 m = vec2(dot(d, right), dot(d, cross(right, body))) / (facing * tan(size));
    float l = length(m);
    if (l > 2.4) discard;
    vec4 cat = texture(face, vec2(m.x, -m.y) * 0.5 + 0.5);
    float spin = atan(m.y, m.x) + turn;
    float beam = smoothstep(-0.15, 0.35, sin(spin * 14.0));
    float fades = 1.0 - smoothstep(1.0, 1.35 + 0.35 * beam, l);
    float halo = 0.30 * pow(max(0.0, 1.0 - (l - 1.0) / 1.4), 2.0);
    vec3 color = mix(vec3(1.0, 0.80, 0.30), vec3(1.0, 0.94, 0.62), fades);
    float glow = l > 1.0 ? max(fades * (0.35 + 0.55 * beam), halo) : 1.0;
    float disc = l < 1.02 ? cat.a : 0.0;
    color = mix(color, cat.rgb, disc);
    ALBEDO = OUTPUT_IS_SRGB ? color : pow(max(color, vec3(0.0)), vec3(2.2));
    ALPHA = max(glow, disc) * there * smoothstep(-0.01, 0.03, d.y);
}
