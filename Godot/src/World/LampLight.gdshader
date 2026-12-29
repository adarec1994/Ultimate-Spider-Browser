shader_type spatial;
render_mode unshaded, blend_add, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_nearest;
uniform sampler2D depth : hint_depth_texture, repeat_disable, filter_nearest;
global uniform vec4 usm_mist;
global uniform float usm_glow;
uniform float reach = 220.0;
varying flat vec4 lamp;
varying flat vec3 way;
varying flat vec3 tint;
varying flat vec3 kind;

void vertex() {
    vec3 at = MODEL_MATRIX[3].xyz;
    float size = length(MODEL_MATRIX[0].xyz), far = distance(at, MAIN_CAM_INV_VIEW_MATRIX[3].xyz);
    float near = 1.0 - smoothstep(reach * 0.7, reach, far - size);
    lamp = vec4((VIEW_MATRIX * vec4(at, 1.0)).xyz, size);
    way = normalize((VIEW_MATRIX * vec4(-MODEL_MATRIX[1].xyz, 0.0)).xyz + vec3(0.000001));
    tint = COLOR.rgb * usm_glow * near;
    kind = INSTANCE_CUSTOM.xyz;
    POSITION = near <= 0.0 || size < 0.01 || usm_glow <= 0.0 ? vec4(0.0) : PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
}

vec3 seen(vec2 uv, mat4 inverse_projection) {
    vec4 at = inverse_projection * vec4(uv * 2.0 - 1.0, mix(CLIP_SPACE_FAR, 1.0, max(textureLod(depth, uv, 0.0).r, 0.000001)), 1.0);
    return at.xyz / at.w;
}

float spread(vec3 from) { return smoothstep(kind.x, kind.y, dot(from, way)); }

void fragment() {
    vec2 pixel = 1.0 / VIEWPORT_SIZE;
    vec3 at = seen(SCREEN_UV, INV_PROJECTION_MATRIX);
    float d = length(at);
    vec3 look = at / max(d, 0.001), light = vec3(0.0), to_lamp = lamp.xyz - at;
    float gap = length(to_lamp);

    if (gap < lamp.w) {
        vec3 right = seen(SCREEN_UV + vec2(pixel.x, 0.0), INV_PROJECTION_MATRIX) - at, left = at - seen(SCREEN_UV - vec2(pixel.x, 0.0), INV_PROJECTION_MATRIX);
        vec3 above = seen(SCREEN_UV + vec2(0.0, pixel.y), INV_PROJECTION_MATRIX) - at, below = at - seen(SCREEN_UV - vec2(0.0, pixel.y), INV_PROJECTION_MATRIX);
        vec3 normal = normalize(cross(dot(right, right) < dot(left, left) ? right : left, dot(above, above) < dot(below, below) ? above : below));
        if (dot(normal, look) > 0.0) normal = -normal;
        vec3 from = to_lamp / max(gap, 0.05);
        float rim = 1.0 - pow(gap / lamp.w, 2.0), falls = rim * rim / (1.0 + 5.0 * gap * gap / (lamp.w * lamp.w));
        float level = falls * smoothstep(-0.12, 0.75, dot(normal, from)) * spread(-from);
        vec3 base = textureLod(scene, SCREEN_UV, 0.0).rgb;
        if (!OUTPUT_IS_SRGB) base = pow(max(base, vec3(0.0)), vec3(0.4545));
        base = mix(base, vec3(dot(base, vec3(0.30, 0.59, 0.11))) * 1.08, 0.6);
        float bright = clamp(max(base.r, max(base.g, base.b)), 0.0, 1.0);
        light = tint * level * (base * 9.0 * (1.0 - 0.85 * bright) + 0.035);
    }

    float middle = dot(look, lamp.xyz), away = sqrt(max(dot(lamp.xyz, lamp.xyz) - middle * middle, 0.0004));
    if (kind.z > 0.0 && away < lamp.w) {
        float half_way = sqrt(lamp.w * lamp.w - away * away), near = max(middle - half_way, 0.05), far = min(middle + half_way, d);
        if (far > near) {
            float low = atan((near - middle) / away), high = atan((far - middle) / away), total = 0.0;
            float start = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
            for (int i = 0; i < 7; ++i) {
                vec3 here = look * (middle + away * tan(mix(low, high, (float(i) + start) / 7.0))) - lamp.xyz;
                float off = length(here), rim = clamp(1.0 - off / lamp.w, 0.0, 1.0);
                total += rim * rim * spread(here / max(off, 0.01));
            }
            float thick = kind.z * (1.0 + min(usm_mist.a * 45.0, 1.6));
            light += tint * min(total / 7.0 * (high - low) / away * thick, 0.55);
        }
    }

    float mist = usm_mist.a <= 0.0 ? 0.0 : 1.0 - exp(-usm_mist.a * max(min(d, length(lamp.xyz)) - 8.0, 0.0));
    light *= 1.0 - 0.8 * mist;
    ALBEDO = OUTPUT_IS_SRGB ? light : pow(max(light, vec3(0.0)), vec3(1.6));
}
