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
        PaintedLight.Turn(SkyIndex);
        RenderingServer.GlobalShaderParameterSet(PaintedLight.Horizon, Horizon);
        string prefix = $"us_{Sky.ToString().ToLowerInvariant()}_light";
        Texture2D? Ramp(string name)
        {
            uint key = GameAssets.Hash(name);
            var entry = assets.Find(6, key);
            return entry == null ? null : assets.Texture(entry);
        }
        _light = Ramp(prefix);
        _windows = Ramp(prefix + "_window");
        if (_light == null || _windows == null) GD.PushWarning($"[NYC] Missing {prefix} lighting textures.");
    }

    private CityAtlas? _atlas;
    internal CityAtlas Atlas => _atlas ??= new(this);
    private static readonly Dictionary<Shader, Shader?> _merged = [];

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
            varying flat vec4 tone;

            vec4 cell(int at) { return texelFetch(table, ivec2(at & 1023, at >> 10), 0); }
            vec4 pictured(float code, vec2 uv) {
                int which = int(code + 0.5);
                vec3 at = vec3(uv, float(which & 4095));
                switch (which >> 12) {
            """ + string.Concat(System.Linq.Enumerable.Range(0, CityAtlas.Slots - 1).Select(i => $"\n        case {i}: return texture(sets[{i}], at);")) + $$"""

                }
                return texture(sets[{{CityAtlas.Slots - 1}}], at);
            }
            vec2 sized(float code) {
                switch (int(code + 0.5) >> 12) {
            """ + string.Concat(Enumerable.Range(0, CityAtlas.Slots - 1).Select(i => $"\n        case {i}: return vec2(textureSize(sets[{i}], 0).xy);")) + $$"""

                }
                return vec2(textureSize(sets[{{CityAtlas.Slots - 1}}], 0).xy);
            }
            """);
        Turn("uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;", "");
        Turn("uniform sampler2D ink : hint_default_black, repeat_enable, filter_linear_mipmap_anisotropic;", "");
        Turn("uniform sampler2D distant_tints : hint_default_white, filter_nearest, repeat_disable;", "");
        Turn("distant_slot >= 0", "false");
        Turn("texelFetch(distant_tints, at, 0)", "vec4(1.0)");
        Turn("texelFetch(distant_tints, at + ivec2(0, 4), 0)", "vec4(1.0)");
        Turn("void vertex() {", """
            void vertex() {
                vec3 told = layer == 1 || layer == 2 ? cell(int(UV2.y + 0.5)).xyz : vec3(0.0);
            """);
        Turn("vec3(UV2.x, UV.x, UV2.y)", "told");
        Turn("if (hide) VERTEX", """
            if (layer == 6) {
                    int at = int(UV2.y + 0.5) * 2;
                    vec4 thing = texelFetch(things, ivec2(at & 1023, at >> 10), 0);
                    vec2 span = texelFetch(things, ivec2((at + 1) & 1023, (at + 1) >> 10), 0).xy;
                    float away = distance(camera, thing.xyz);
                    shown = 1.0 - (away - span.y) / max(usm_fade, 0.001);
                    hide = thing.w < 0.5 || away < span.x || shown <= 0.0 || (usm_fade <= 0.0 && away >= span.y);
                }
                float bias = 0.0;
                if (!hide) {
                    int row = int(UV2.x + 0.5) + sky * 2;
                    pick = cell(row);
                    tone = cell(row + 1);
                    bias = tone.w;
                    tone.w = floor(pick.z / 256.0);
                    pick.z = (pick.z - tone.w * 256.0) / 255.0;
                } else {
                    pick = vec4(0.0);
                    tone = vec4(0.0);
                }
                if (hide) VERTEX
            """.TrimEnd());
        Turn("depth_bias * min(", "bias * min(");
        Turn("vec4 texel = has_texture ? texture(diffuse, uv)", "vec4 texel = pick.x >= 0.0 ? pictured(pick.x, uv)");
        Turn("if (window_mask)", "if (pick.y >= 0.0)");
        Turn("texture(ink, kind == 7 ? spot.xy : UV * (kind == 3 ? 1.0 : 0.2))", "pictured(pick.y, kind == 7 ? spot.xy : UV * (kind == 3 ? 1.0 : 0.2))");
        Turn("usm_pbr && has_texture", "usm_pbr && pick.x >= 0.0");
        Turn(SurfaceMaps.Slope, """
            vec2 slope_of(sampler2DArray sheet, vec3 at) {
                vec2 pixel = 1.0 / vec2(textureSize(sheet, 0).xy);
                vec3 dx = vec3(pixel.x, 0.0, 0.0), dy = vec3(0.0, pixel.y, 0.0);
                return vec2(brightness(texture(sheet, at + dx).rgb) - brightness(texture(sheet, at - dx).rgb),
                            brightness(texture(sheet, at + dy).rgb) - brightness(texture(sheet, at - dy).rgb));
            }
            vec2 slope_at(vec2 uv, float slice) {
                int which = int(slice + 0.5);
                vec3 at = vec3(uv, float(which & 4095));
                switch (which >> 12) {
            """ + string.Concat(Enumerable.Range(0, CityAtlas.Slots - 1).Select(i => $"\n        case {i}: return slope_of(sets[{i}], at);")) + $$"""

                }
                return slope_of(sets[{{CityAtlas.Slots - 1}}], at);
            }
            """);
        Turn("vec2(textureSize(diffuse, 0))", "sized(pick.x)");
        Turn(SurfaceMaps.Single, "pick.x");
        Turn("vec4(lod_color, opacity)", "vec4(tone.rgb, opacity * pick.w)");
        Turn("uniform float room = 0.0;", "");
        Turn("int(room + 0.5)", "int(tone.w + 0.5)");
        if (code.Contains("<= alpha_reference")) Turn("<= alpha_reference", "<= pick.z");
        return _merged[single] = new Shader { Code = code };
    }

    private static readonly Dictionary<Shader, Shader> _fading = [];

    private static string WithFade(string code)
    {
        const string mark = "surface = vec2(1.0, 0.0);";
        string fade = code.Contains("ALPHA = result.a;") ? "result.a *= clamp(shown, 0.0, 1.0);"
            : "if (shown < 1.0 && fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715)))) >= shown) discard;";
        return code.Replace(mark, mark + "\n            " + fade);
    }

    internal Shader Fading(Shader steady)
    {
        if (_fading.TryGetValue(steady, out var shader)) return shader;
        string code = steady.Code;
        if (!code.Contains("clouded = 0.0;") || code.Contains("discard;")) return _fading[steady] = steady;
        return _fading[steady] = new Shader { Code = WithFade(code) };
    }

    internal void Light(ShaderMaterial material)
    {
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
        uniform float room = 0.0;
        uniform sampler2D distant_tints : hint_default_white, filter_nearest, repeat_disable;
        uniform int distant_slot = -1;
        uniform vec3 lod_color = vec3(1.0);
        global uniform vec3 usm_horizon;
        global uniform int usm_sky;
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
        global uniform float usm_painted;
        global uniform float usm_shadowed;
        global uniform mat4 usm_heights;
        global uniform float usm_glow;
        varying float rise;
        varying float afar;
        varying float glass;
        varying float clouded;
        varying float shown;
        varying float house;
        varying vec3 spot;
        AIR
        SURFACE_UNIFORMS
        EDGES
        SPOT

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

        vec3 lamplight(vec2 which) {
            float mood = cloud_hash(which), power = cloud_hash(which + 57.0);
            vec3 warm = mood < 0.55 ? mix(vec3(1.0, 0.62, 0.26), vec3(1.0, 0.78, 0.46), mood / 0.55) : mood < 0.86 ? vec3(1.0, 0.88, 0.68) : vec3(0.74, 0.88, 1.0);
            return warm * mix(0.62, 1.30, power);
        }

        void vertex() {
            vec3 camera = MAIN_CAM_INV_VIEW_MATRIX[3].xyz;
            rise = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
            float cutoff = 147.0 * lod_scale, high = max(camera.y - 250.0 * (1.0 - clear_air / lod_scale), 0.0);
            bool hide = false;
            shown = 1.0;
            if (layer == 1 || layer == 2) {
                vec3 middle = vec3(UV2.x, UV.x, UV2.y);
                float reach = fract(middle.x) * 2048.0, half_size = layer == 2 ? fract(middle.z) * 2048.0 : max(reach - 157.0 * lod_scale, 0.0);
                middle.x = floor(middle.x);
                if (layer == 2) middle.z = floor(middle.z);
                vec3 origin = (MODEL_MATRIX * vec4(middle, 1.0)).xyz;
                float across = distance(origin.xz, camera.xz);
                if (layer == 1 && detail == 0) shown = 1.0 - (across + max(high - half_size, 0.0) - reach) / max(usm_fade, 0.001);
                hide = layer == 1 ? detail == 2 || shown <= 0.0 : (detail == 1 || (detail == 0 && max(distance(origin, camera), across + max(high - 2.0 * half_size, 0.0)) < reach));
            } else if (layer == 3) {
                float d = detail == 1 ? 0.0 : distance(camera, MODEL_MATRIX[3].xyz);
                shown = 1.0 - (d - lod_range.y) / max(usm_fade, 0.001);
                hide = d < lod_range.x || shown <= 0.0 || (usm_fade <= 0.0 && d >= lod_range.y);
            } else if (layer == 7) {
                shown = (90.0 * sqrt(lod_scale) - distance(camera, MODEL_MATRIX[3].xyz)) / max(usm_fade, 0.001);
                hide = shown <= 0.0;
            } else if (layer == 5) {
                house = fract(dot(MODEL_MATRIX[3].xz, vec2(0.0137, 0.0091)));
                float limit = (camera.y > 50.0 ? 3000.0 : 1700.0) * sqrt(lod_scale);
                float girth = length(vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz)));
                hide = detail == 0 && (distance(camera.xz, MODEL_MATRIX[3].xz) + max(high - 2.0 * girth, 0.0) <= cutoff ||
                    clear_air < 0.5 && distance(camera.xz, INSTANCE_CUSTOM.xy) >= limit);
            }
            if (hide) VERTEX = vec3(0.0);
            if (distant_slot >= 0) {
                ivec2 at = ivec2(UV) + ivec2(0, distant_slot);
                vec4 plain = texelFetch(distant_tints, at, 0);
                if (usm_painted > 0.5) COLOR.rgb = COLOR.rrr;
                COLOR.rgb *= plain.rgb;
                if (usm_painted > 0.5 && fract(UV.x) > 0.25)
                    COLOR.rgb = mix(texelFetch(distant_tints, at + ivec2(0, 4), 0).rgb * textureLod(window_ramp, vec2(rise * 0.01, 0.5), 0.0).rgb,
                        COLOR.rgb * textureLod(ramp, vec2(rise * 0.02, 0.5), 0.0).rgb, plain.a);
            }
            if (usm_painted > 0.5 && (int(room + 0.5) & 7) == 4) COLOR.rgb *= usm_heights[int(clamp(rise * 0.08, 0.0, 3.0))].rgb * (layer == 5 ? 1.0 : 0.5);
            if ((int(room + 0.5) & 7) == 7) spot = spot_of(normalize(mat3(MODEL_MATRIX) * NORMAL), camera - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
            vec4 place = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
            if (PROJECTION_MATRIX[3][3] == 0.0) {
                vec2 back = layer == 2 ? vec2(1.005, 2.5) : layer == 5 ? vec2(1.004, 0.5) : layer == 3 || layer == 6 ? vec2(0.9998, -0.01) :
                    (int(room + 0.5) & 8) != 0 ? vec2(1.0002, 0.02) : vec2(1.0, 0.0);
                place.xyz *= back.x + back.y / max(length(place.xyz), 1.0);
            }
            vec4 clip = PROJECTION_MATRIX * place;
            float unit = 0.00001 * (1.0 - CLIP_SPACE_FAR) * max(clip.w, 0.0);
            float limit_z = abs(PROJECTION_MATRIX[3][2]) * max(0.01 / max(clip.w, 0.001), 0.001);
            clip.z += depth_bias * min(unit, limit_z);
            POSITION = clip;
            UV += fract(uv_speed * TIME);
        }

        void fragment() {
            int code = int(room + 0.5), kind = distant_slot >= 0 ? 1 : code & 7;
            bool indoors = (code & 8) != 0, painted = usm_painted > 0.5;
            vec2 wide = max(abs(dFdx(UV)), abs(dFdy(UV))), uv = UV;
            if ((code & 96) != 0) uv = edged(UV, wide, vec2(textureSize(diffuse, 0)), code);
            vec4 texel = has_texture ? texture(diffuse, uv) : vec4(1.0);
            vec3 pane = vec3(0.0);
            glass = 0.0;
            if ((code & 128) != 0) texel.a = 1.0;
            if (window_mask) {
                pane = texture(ink, kind == 7 ? spot.xy : UV * (kind == 3 ? 1.0 : 0.2)).rgb;
                if (kind != 7) {
                    glass = kind == 3 ? 1.0 : 1.0 - texel.a;
                    if (!painted) texel.rgb = mix(texel.rgb, pane, glass);
                    texel.a = 1.0;
                }
            }
            vec4 dye = vec4(lod_color, opacity), result = texel * COLOR * dye;
            if (kind == 7) {
                float peak = max(max(pane.r, pane.g), max(pane.b, 0.001));
                result = vec4(pane / peak, peak * texel.a * spot.z * opacity);
            }
            COVERAGE
            SURFACE_FRAGMENT
            if (painted) {
                if (kind != 1 && kind != 4 && kind != 7 && (code & 16) == 0) result.rgb = texel.rgb * COLOR.r * dye.rgb;
                if (kind == 2 || kind == 3)
                    result.rgb = mix(result.rgb * textureLod(ramp, vec2(rise * 0.02, 0.5), 0.0).rgb, pane * textureLod(window_ramp, vec2(rise * 0.01, 0.5), 0.0).rgb, glass);
            } else if (layer == 5) {
                const vec3 walls[4] = { vec3(1.35), vec3(0.74, 0.72, 0.82), vec3(0.74, 0.62, 0.8), vec3(1.08, 0.68, 0.42) };
                const vec3 dark[4] = { vec3(0.4, 0.56, 0.64), vec3(0.05, 0.05, 0.08), vec3(0.12, 0.1, 0.24), vec3(0.56, 0.3, 0.12) };
                const vec3 lamps[4] = { vec3(0.52, 0.7, 0.78), vec3(0.9, 0.8, 0.2), vec3(0.9, 0.62, 0.2), vec3(0.78, 0.44, 0.16) };
                const float share[4] = { 0.4, 0.32, 0.24, 0.35 };
                float grey = dot(result.rgb, vec3(0.3, 0.59, 0.11));
                result.rgb = mix(result.rgb, vec3(grey), usm_sky == 0 ? 0.0 : 0.6) * walls[usm_sky];
                vec3 at = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, turned = normalize(cross(dFdx(at), dFdy(at)));
                vec2 cell = vec2(dot(at.xz, vec2(-turned.z, turned.x)) / mix(2.6, 4.6, house), at.y / 4.0) + house * 17.0, step_size = fwidth(cell);
                if (abs(turned.y) < 0.5) {
                    vec2 inner = fract(cell), rim = min(step_size, vec2(0.45)), pane = smoothstep(vec2(0.24) - rim, vec2(0.24) + rim, inner) * (1.0 - smoothstep(vec2(0.76) - rim, vec2(0.76) + rim, inner));
                    float far = smoothstep(0.4, 1.0, max(step_size.x, step_size.y)), lit = mix(step(cloud_hash(floor(cell)), share[usm_sky]), share[usm_sky], far), open = mix(pane.x * pane.y, 0.27, far);
                    result.rgb = mix(result.rgb, mix(dark[usm_sky], lamps[usm_sky], lit), open);
                    if (night) glass = open * lit;
                    if (night && usm_glow > 0.0) result.rgb = mix(result.rgb, mix(lamplight(floor(cell) + 3.0) * mix(0.7, 1.1, inner.y), vec3(0.95, 0.76, 0.48) * share[usm_sky], far), open * lit * (1.0 - far) * usm_glow);
                }
            } else if (layer == 2 && night) {
                result.rgb *= mix(usm_horizon, vec3(1.0), 0.5);
            }
            if (!glow && !indoors && kind != 7) {
                if (usm_wet != 0.0 || usm_snow.a > 0.0) result.rgb = weathered(result.rgb, (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, (mat3(INV_VIEW_MATRIX) * normalize(NORMAL)).y, 1.0);
                result.rgb *= mix(usm_gloom, vec3(1.0), night ? 0.7 * glass : 0.0);
            }
            if (usm_glow > 0.0) {
                if ((code & 256) != 0) result.a *= 1.0 - usm_glow;
                if (night && glass > 0.0 && (kind == 2 || kind == 3)) {
                    float far = smoothstep(0.25, 0.9, max(wide.x, wide.y)), peak = max(pane.r, pane.g);
                    float lit = smoothstep(mix(0.38, 0.10, far), mix(0.62, 0.50, far), peak) * smoothstep(1.08, 1.35, pane.r / max(pane.b, 0.01));
                    vec3 shine = mix(lamplight(floor(UV) + floor(rise * 0.02)) * mix(1.12, 0.78, fract(UV.y)), vec3(1.0, 0.78, 0.48), far) * peak * 1.15;
                    result.rgb = mix(result.rgb, shine, glass * lit * usm_glow);
                } else if (night && (code & 512) != 0 && glass <= 0.0) {
                    float peak = max(result.r, max(result.g, result.b));
                    result.rgb *= mix(1.0, clamp(1.05 / max(peak, 0.01), 1.0, 1.75), usm_glow * smoothstep(0.35, 0.75, peak));
                }
            }
            clouded = 0.0;
            if (usm_cloud_light.w > 0.0) {
                vec3 at = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                vec2 above = (at.xz - usm_cloud_light.xz * (at.y / max(usm_cloud_light.y, 0.2)) + usm_cloud_drift) / 210.0;
                float cloud = cloud_noise(above) * 0.72 + cloud_noise(above * 3.1 + 5.0) * 0.28;
                clouded = usm_cloud_light.w * smoothstep(0.565, 0.59, cloud);
            }
            if (!glow && !indoors && !painted) result.rgb *= layer == 5 ? usm_turn_far : mix(usm_turn, usm_turn_glass, glass);
            float d = length(VERTEX);
            afar = smoothstep(110.0, 145.0, d);
            float haze = smoothstep(90.0, 1800.0 + 550.0 * sqrt(lod_scale), d);
            haze = mix(haze, 1.0, 0.16 * smoothstep(180.0, 1080.0, d)) * (1.0 - clear_air) * (1.0 - usm_painted);
            vec3 base = OUTPUT_IS_SRGB ? result.rgb : pow(max(result.rgb, vec3(0.0)), vec3(2.2));
            vec3 fog = OUTPUT_IS_SRGB ? usm_horizon : pow(usm_horizon, vec3(2.2));
            float fill = glow || indoors && usm_shadowed >= 0.0 ? 1.0 : painted ? 1.0 - abs(usm_shadowed) : (night ? mix(0.45, 0.95, glass) : 0.18);
            float bright = glow ? usm_highlight : night && !indoors ? mix(1.0, usm_highlight, glass) : 1.0;
            EMISSION = mix(base * fill * bright, fog, haze);
            ALBEDO = base * (1.0 - fill) * (1.0 - haze);
            float mist = indoors ? 0.0 : misted(d) * (1.0 - clear_air);
            if (mist > 0.0) {
                EMISSION = mix(EMISSION, OUTPUT_IS_SRGB ? MISTY : pow(MISTY, vec3(2.2)), mist);
                ALBEDO *= 1.0 - mist;
            }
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
            if (usm_painted > 0.5) {
                shade = vec3(1.0);
                float falls = usm_shadowed > 0.0 ? ATTENUATION * smoothstep(-0.02, 0.05, incidence) : (int(room + 0.5) & 16) != 0 ? 1.0 : ATTENUATION;
                if (LIGHT_IS_DIRECTIONAL) DIFFUSE_LIGHT += mix(falls, 1.0, afar) * LIGHT_COLOR / PI;
            } else if (LIGHT_IS_DIRECTIONAL) {
                shade *= mix(usm_shade, usm_lit, smoothstep(0.0, 0.07, incidence) * ATTENUATION * (1.0 - clouded));
                DIFFUSE_LIGHT += shade * LIGHT_COLOR / PI;
            } else {
                DIFFUSE_LIGHT += max(incidence, 0.0) * ATTENUATION * LIGHT_COLOR / PI;
            }
            SURFACE_LIGHT
        }
        """;
}
