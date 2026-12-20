using Godot;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class PcmShader
{
    internal float DetailScale { get; set; } = 1f;
    private Texture2D? _light, _windows;

    internal void LoadLights(GameAssets assets)
    {
        string prefix = $"us_{Sky.ToString().ToLowerInvariant()}_light";
        Texture2D? Ramp(string name)
        {
            uint key = GameAssets.Hash(name);
            var entry = assets.Resources.FirstOrDefault(e => e.Type == 6 && e.Hash == key);
            return entry == null ? null : assets.Texture(entry);
        }
        _light = Ramp(prefix);
        _windows = Ramp(prefix + "_window");
        if (_light == null || _windows == null) GD.PushWarning($"[NYC] Missing {prefix} lighting textures.");
    }

    private const string CitySource = """
        shader_type spatial;
        render_mode ambient_light_disabled, specular_disabled, CULL_MODE, fog_disabled, BLENDING;

        uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
        uniform sampler2D ink : hint_default_black, repeat_enable, filter_linear_mipmap_anisotropic;
        uniform sampler2D ramp : hint_default_white, repeat_disable, filter_linear;
        uniform sampler2D window_ramp : hint_default_white, repeat_disable, filter_linear;
        uniform bool has_texture;
        uniform float alpha_reference = 0.0;
        uniform float depth_bias = 0.0;
        uniform float opacity = 1.0;
        uniform vec2 uv_speed = vec2(0.0);
        uniform bool debug_volume;
        uniform bool window_mask;
        uniform bool glow;
        uniform bool night;
        uniform sampler2D distant_tints : hint_default_white, filter_nearest, repeat_disable;
        uniform int distant_slot = -1;
        uniform vec3 lod_color = vec3(1.0);
        uniform vec3 horizon;
        uniform int layer;
        uniform int detail;
        uniform float lod_scale = 1.0;
        uniform vec2 lod_range;
        varying float glass;

        void vertex() {
            vec3 camera = MAIN_CAM_INV_VIEW_MATRIX[3].xyz;
            float cutoff = 147.0 * lod_scale;
            bool hide = false;
            if (layer == 1 || layer == 2) {
                vec3 origin = (MODEL_MATRIX * vec4(UV2.x, UV.x, UV2.y, 1.0)).xyz;
                hide = layer == 1 ? (detail == 2 || (detail == 0 && distance(origin.xz, camera.xz) >= cutoff))
                                  : (detail == 1 || (detail == 0 && distance(origin, camera) < cutoff));
            } else if (layer == 3) {
                float d = detail == 1 ? 0.0 : distance(camera, MODEL_MATRIX[3].xyz);
                hide = d < lod_range.x || d >= lod_range.y;
            } else if (layer == 5) {
                float limit = (camera.y > 50.0 ? 3000.0 : 1700.0) * sqrt(lod_scale);
                hide = detail == 0 && (distance(camera.xz, MODEL_MATRIX[3].xz) <= cutoff ||
                    distance(camera.xz, INSTANCE_CUSTOM.xy) >= limit);
            }
            if (hide) VERTEX = vec3(0.0);
            if (distant_slot >= 0) {
                COLOR.rgb *= texelFetch(distant_tints, ivec2(UV) + ivec2(0, distant_slot), 0).rgb;
            }
            vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
            float unit = 0.00001 * (1.0 - CLIP_SPACE_FAR) * max(clip.w, 0.0);
            float limit_z = 0.01 * abs(PROJECTION_MATRIX[3][2]) / max(clip.w, 0.001);
            clip.z += depth_bias * min(unit, limit_z);
            POSITION = clip;
            UV += fract(uv_speed * TIME);
        }

        void fragment() {
            vec4 texel = has_texture ? texture(diffuse, UV) : vec4(1.0);
            glass = 0.0;
            if (window_mask) {
                glass = 1.0 - texel.a;
                texel.rgb = mix(texel.rgb, texture(ink, UV).rgb, glass);
                texel.a = 1.0;
            }
            vec4 result = texel * COLOR * vec4(lod_color, opacity);
            COVERAGE
            if (layer == 5) {
                result.rgb *= night ? mix(horizon, vec3(1.0), 0.21) : vec3(1.35);
            } else if (layer == 2 && night) {
                result.rgb *= mix(horizon, vec3(1.0), 0.5);
            }
            float d = length(VERTEX);
            float haze = smoothstep(90.0, 1800.0 + 550.0 * sqrt(lod_scale), d);
            haze = mix(haze, 1.0, 0.16 * smoothstep(180.0, 1080.0, d));
            vec3 base = OUTPUT_IS_SRGB ? result.rgb : pow(max(result.rgb, vec3(0.0)), vec3(2.2));
            vec3 fog = OUTPUT_IS_SRGB ? horizon : pow(horizon, vec3(2.2));
            float fill = glow ? 1.0 : (night ? mix(0.45, 0.95, glass) : 0.18);
            EMISSION = mix(base * fill, fog, haze);
            ALBEDO = base * (1.0 - fill) * (1.0 - haze);
            OUTPUT_ALPHA
        }

        void light() {
            float incidence = dot(normalize(NORMAL), LIGHT);
            float level = clamp(0.5 + 0.5 * incidence, 0.0, 1.0);
            float u = mix(0.0, level, ATTENUATION);
            if (night) u = 1.0 - u;
            vec3 shade = texture(ramp, vec2(u, 0.5)).rgb;
            if (window_mask) shade = mix(shade, texture(window_ramp, vec2(u, 0.5)).rgb, glass);
            if (LIGHT_IS_DIRECTIONAL) {
                DIFFUSE_LIGHT += shade * LIGHT_COLOR / PI;
            } else {
                DIFFUSE_LIGHT += max(incidence, 0.0) * ATTENUATION * LIGHT_COLOR / PI;
            }
        }
        """;
}
