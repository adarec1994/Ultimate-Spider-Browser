using Godot;
using System.Collections.Generic;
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

    private CityAtlas? _atlas;
    internal CityAtlas Atlas => _atlas ??= new(this);
    private readonly Dictionary<Shader, Shader?> _merged = [];

    internal Shader? Merged(Shader single)
    {
        if (_merged.TryGetValue(single, out var shader)) return shader;
        string code = single.Code;
        if (!code.Contains("distant_slot")) return _merged[single] = null;
        void Turn(string from, string to)
        {
            if (!code.Contains(from)) throw new System.InvalidOperationException("The city's shader has no " + from);
            code = code.Replace(from, to);
        }
        Turn("varying float glass;", """
            varying float glass;
            uniform sampler2DArray sets[16] : repeat_enable, filter_linear_mipmap_anisotropic;
            uniform sampler2D table : filter_nearest, repeat_disable;
            uniform sampler2D things : filter_nearest, repeat_disable;
            uniform int sky;
            varying flat vec4 pick;
            varying flat vec3 tone;

            vec4 cell(int at) { return texelFetch(table, ivec2(at & 1023, at >> 10), 0); }
            vec4 pictured(float code, vec2 uv) {
                int which = int(code + 0.5);
                vec3 at = vec3(uv, float(which & 4095));
                switch (which >> 12) {
            """ + string.Concat(System.Linq.Enumerable.Range(0, CityAtlas.Slots - 1).Select(i => $"\n        case {i}: return texture(sets[{i}], at);")) + $$"""

                }
                return texture(sets[{{CityAtlas.Slots - 1}}], at);
            }
            ivec2 size_of(float code) {
                switch (int(code + 0.5) >> 12) {
            """ + string.Concat(System.Linq.Enumerable.Range(0, CityAtlas.Slots - 1).Select(i => $"\n        case {i}: return textureSize(sets[{i}], 0).xy;")) + $$"""

                }
                return textureSize(sets[{{CityAtlas.Slots - 1}}], 0).xy;
            }
            """);
        Turn("uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;", "");
        Turn("uniform sampler2D ink : hint_default_black, repeat_enable, filter_linear_mipmap_anisotropic;", "");
        Turn("uniform sampler2D distant_tints : hint_default_white, filter_nearest, repeat_disable;", "");
        Turn("COLOR.rgb *= texelFetch(distant_tints, ivec2(UV) + ivec2(0, distant_slot), 0).rgb;", "");
        Turn("void vertex() {", """
            void vertex() {
                int row = int(UV2.x + 0.5);
                vec4 traits = cell(row + 2);
                pick = vec4(cell(row)[sky], cell(row + 1)[sky], traits.xy);
                tone = cell(row + 3 + sky).rgb;
                vec3 middle = layer == 1 || layer == 2 ? cell(int(UV2.y + 0.5)).xyz : vec3(0.0);
            """);
        Turn("vec4(UV2.x, UV.x, UV2.y, 1.0)", "vec4(middle, 1.0)");
        Turn("if (hide) VERTEX", """
            if (layer == 6) {
                    int at = int(UV2.y + 0.5) * 2;
                    vec4 thing = texelFetch(things, ivec2(at & 1023, at >> 10), 0);
                    vec2 span = texelFetch(things, ivec2((at + 1) & 1023, (at + 1) >> 10), 0).xy;
                    float away = distance(camera, thing.xyz);
                    shown = 1.0 - (away - span.y) / max(usm_fade, 0.001);
                    hide = thing.w < 0.5 || away < span.x || shown <= 0.0 || (usm_fade <= 0.0 && away >= span.y);
                }
                if (hide) VERTEX
            """.TrimEnd());
        Turn("depth_bias * min(", "traits.z * min(");
        Turn("vec4 texel = has_texture ? texture(diffuse, UV)", "vec4 texel = pick.x >= 0.0 ? pictured(pick.x, UV)");
        Turn("if (window_mask)", "if (pick.y >= 0.0)");
        Turn("texture(ink, UV)", "pictured(pick.y, UV)");
        Turn("usm_pbr && has_texture", "usm_pbr && pick.x >= 0.0");
        Turn("texture(diffuse, uv)", "pictured(slice, uv)");
        Turn("textureSize(diffuse, 0)", "size_of(pick.x)");
        Turn(SurfaceMaps.Single, "pick.x");
        Turn("vec4(lod_color, opacity)", "vec4(tone, opacity * pick.w)");
        if (code.Contains("<= alpha_reference")) Turn("<= alpha_reference", "<= pick.z");
        return _merged[single] = new Shader { Code = code };
    }

    private readonly Dictionary<Shader, Shader> _fading = [];

    internal Shader Fading(Shader steady)
    {
        const string mark = "clouded = 0.0;";
        if (_fading.TryGetValue(steady, out var shader)) return shader;
        if (!steady.Code.Contains(mark)) return _fading[steady] = steady;
        string fade = steady.Code.Contains("ALPHA = result.a;") ? "result.a *= clamp(shown, 0.0, 1.0);"
            : "if (shown < 1.0 && fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715)))) >= shown) discard;";
        return _fading[steady] = new Shader { Code = steady.Code.Replace(mark, mark + "\n            " + fade) };
    }

    internal void Light(ShaderMaterial material)
    {
        material.SetShaderParameter("horizon", Horizon);
        material.SetShaderParameter("lod_scale", DetailScale);
        material.SetShaderParameter("night", SkyIndex == 1);
        if (_light != null) material.SetShaderParameter("ramp", _light);
        if (_windows != null) material.SetShaderParameter("window_ramp", _windows);
        _draws[material] = new CityBinding();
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
        uniform float clear_air;
        uniform int layer;
        uniform int detail;
        uniform float lod_scale = 1.0;
        uniform vec2 lod_range;
        global uniform vec2 usm_cloud_drift;
        global uniform vec4 usm_cloud_light;
        global uniform vec3 usm_lit;
        global uniform vec3 usm_shade;
        global uniform vec3 usm_turn;
        global uniform vec3 usm_turn_glass;
        global uniform vec3 usm_turn_far;
        global uniform float usm_fade;
        varying float glass;
        varying float clouded;
        varying float shown;
        SURFACE_UNIFORMS

        float cloud_hash(vec2 p) {
            vec3 q = fract(vec3(p.xyx) * 0.1031);
            q += dot(q, q.yzx + 33.33);
            return fract((q.x + q.y) * q.z);
        }
        float cloud_noise(vec2 p) {
            vec2 i = floor(p), f = p - i;
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(cloud_hash(i), cloud_hash(i + vec2(1.0, 0.0)), f.x), mix(cloud_hash(i + vec2(0.0, 1.0)), cloud_hash(i + vec2(1.0)), f.x), f.y);
        }

        void vertex() {
            vec3 camera = MAIN_CAM_INV_VIEW_MATRIX[3].xyz;
            float cutoff = 147.0 * lod_scale;
            bool hide = false;
            shown = 1.0;
            if (layer == 1 || layer == 2) {
                vec3 origin = (MODEL_MATRIX * vec4(UV2.x, UV.x, UV2.y, 1.0)).xyz;
                hide = layer == 1 ? (detail == 2 || (detail == 0 && distance(origin.xz, camera.xz) >= cutoff))
                                  : (detail == 1 || (detail == 0 && distance(origin, camera) < cutoff));
            } else if (layer == 3) {
                float d = detail == 1 ? 0.0 : distance(camera, MODEL_MATRIX[3].xyz);
                shown = 1.0 - (d - lod_range.y) / max(usm_fade, 0.001);
                hide = d < lod_range.x || shown <= 0.0 || (usm_fade <= 0.0 && d >= lod_range.y);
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
            float limit_z = abs(PROJECTION_MATRIX[3][2]) * max(0.01 / max(clip.w, 0.001), 0.001);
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
            SURFACE_FRAGMENT
            vec4 result = texel * COLOR * vec4(lod_color, opacity);
            COVERAGE
            if (layer == 5) {
                result.rgb *= night ? mix(horizon, vec3(1.0), 0.21) : vec3(1.35);
            } else if (layer == 2 && night) {
                result.rgb *= mix(horizon, vec3(1.0), 0.5);
            }
            clouded = 0.0;
            if (usm_cloud_light.w > 0.0) {
                vec3 at = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                vec2 above = (at.xz - usm_cloud_light.xz * (at.y / max(usm_cloud_light.y, 0.2)) + usm_cloud_drift) / 210.0;
                float cloud = cloud_noise(above) * 0.72 + cloud_noise(above * 3.1 + 5.0) * 0.28;
                clouded = usm_cloud_light.w * smoothstep(0.565, 0.59, cloud);
            }
            if (!glow) result.rgb *= layer == 5 ? usm_turn_far : mix(usm_turn, usm_turn_glass, glass);
            float d = length(VERTEX);
            float haze = smoothstep(90.0, 1800.0 + 550.0 * sqrt(lod_scale), d);
            haze = mix(haze, 1.0, 0.16 * smoothstep(180.0, 1080.0, d)) * (1.0 - clear_air);
            vec3 base = OUTPUT_IS_SRGB ? result.rgb : pow(max(result.rgb, vec3(0.0)), vec3(2.2));
            vec3 fog = OUTPUT_IS_SRGB ? horizon : pow(horizon, vec3(2.2));
            float fill = glow ? 1.0 : (night ? mix(0.45, 0.95, glass) : 0.18);
            float bright = glow ? usm_highlight : night ? mix(1.0, usm_highlight, glass) : 1.0;
            EMISSION = mix(base * fill * bright, fog, haze);
            ALBEDO = base * (1.0 - fill) * (1.0 - haze);
            OUTPUT_ALPHA
        }

        void light() {
            float incidence = dot(normalize(NORMAL), LIGHT);
            float level = clamp(0.5 + 0.5 * incidence, 0.0, 1.0);
            float u = mix(0.0, level, ATTENUATION);
            if (LIGHT_IS_DIRECTIONAL) u *= 1.0 - clouded;
            if (night) u = 1.0 - u;
            vec3 shade = texture(ramp, vec2(u, 0.5)).rgb;
            if (window_mask) shade = mix(shade, texture(window_ramp, vec2(u, 0.5)).rgb, glass);
            if (LIGHT_IS_DIRECTIONAL) {
                shade *= mix(usm_shade, usm_lit, smoothstep(0.0, 0.07, incidence) * ATTENUATION * (1.0 - clouded));
                DIFFUSE_LIGHT += shade * LIGHT_COLOR / PI;
            } else {
                DIFFUSE_LIGHT += max(incidence, 0.0) * ATTENUATION * LIGHT_COLOR / PI;
            }
            SURFACE_LIGHT
        }
        """;
}
