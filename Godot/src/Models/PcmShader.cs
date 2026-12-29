using System;
using System.Collections.Generic;
using Godot;

namespace SpiderBrowser.Models;

internal sealed partial class PcmShader
{
    internal CityWorld.SkyType Sky { get; set; }
    internal int SkyIndex => Sky switch
    {
        CityWorld.SkyType.Night => 1, CityWorld.SkyType.Rainy => 2, CityWorld.SkyType.Sunset => 3, _ => 0
    };
    private Vector3? _haze;
    internal Vector3 Horizon => _haze ?? SkyIndex switch
    {
        1 => new Vector3(26, 34, 60) / 255f,
        2 => new Vector3(41, 34, 55) / 255f,
        3 => new Vector3(144, 105, 107) / 255f,
        _ => new Vector3(173, 225, 255) / 255f
    };

    internal Color Void => SkyIndex switch
    {
        1 => Color.Color8(27, 25, 31),
        2 => Color.Color8(41, 34, 55),
        3 => Color.Color8(50, 35, 23),
        _ => Color.Color8(54, 54, 54)
    };

    private const string Source = """
        shader_type spatial;
        render_mode unshaded, CULL_MODE, BLENDING;
        uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap;
        uniform sampler2D ink : hint_default_black, repeat_disable;
        uniform bool has_texture;
        uniform float alpha_reference = 0.0;
        uniform float opacity = 1.0;
        uniform vec4 render_color = vec4(1.0);
        uniform vec2 uv_speed = vec2(0.0);
        uniform bool person;
        uniform bool glossy;
        uniform vec4 tint = vec4(1.0);
        uniform bool ink_dims;
        uniform bool ink_shines;
        uniform bool lit;
        FIGURE_LIGHT
        AIR
        const float dusted = 0.0;
        varying float level;
        varying vec3 inner;
        varying vec3 shade;
        varying vec2 rounded;
        uniform sampler2D other : hint_default_black, repeat_enable, filter_linear_mipmap;
        uniform int extra;
        uniform int edges;
        varying vec2 across;
        varying vec3 spot;
        uniform bool water;
        uniform vec3 lod_color = vec3(1.0);
        uniform bool timed;
        uniform vec3 hours[4];
        global uniform int usm_sky;
        global uniform float usm_painted;
        uniform int layer;
        uniform bool city;
        uniform bool window_mask;
        uniform vec3 horizon;
        uniform float clear_air;
        uniform float wave_scale = 1.0;
        uniform float ocean_scale = 1.0;
        uniform bool debug_volume;

        EDGES
        SPOT

        void vertex() {
            across = UV2;
            level = normalize(mat3(MODEL_MATRIX) * NORMAL).y;
            inner = VERTEX + 31.0;
            if (extra == 3) spot = spot_of(normalize(mat3(MODEL_MATRIX) * NORMAL), CAMERA_POSITION_WORLD - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
            UV += fract(uv_speed * TIME);
            if (layer == 4) {
                MODELVIEW_MATRIX = VIEW_MATRIX * mat4(mat3(MODEL_MATRIX));
                MODELVIEW_MATRIX[3] = vec4(mat3(VIEW_MATRIX) * (MODEL_MATRIX[3].xyz - CAMERA_POSITION_WORLD) * 0.01, 1.0);
                if (VERTEX.y < 1.0) VERTEX.y -= 9000.0;
                VERTEX *= 0.01;
            }
            if (water) {
                float wave1 = sin(VERTEX.x * 0.0040 + TIME * 0.7);
                float wave2 = sin(VERTEX.z * 0.0055 + TIME * 0.9);
                float wave3 = sin((VERTEX.x + VERTEX.z) * 0.012 + TIME * 1.6);
                VERTEX.y += wave_scale * (wave1 * 6.0 + wave2 * 5.0 + wave3 * 1.5);
                UV *= ocean_scale;
                UV += vec2(TIME * 0.012, TIME * 0.009);
            }
            if (glossy) rounded = (mat3(VIEW_MATRIX) * normalize(mat3(MODEL_MATRIX) * NORMAL)).xy * 0.5 + 0.5;
            if (person) {
                vec3 n = normalize(mat3(MODEL_MATRIX) * NORMAL);
                vec3 low = 0.5 * tint.rgb * lamp_base;
                vec3 high = lamp_tone * (vec3(1.0) - low) * lamp_base;
                shade = lit ? 2.0 * clamp(low + high * clamp(dot(n, lamp_way), 0.0, 1.0), vec3(0.0), vec3(1.0)) : tint.rgb;
                vec3 seen = mat3(VIEW_MATRIX) * n;
                rounded = vec2(seen.x, -seen.y) * 0.5 + 0.5;
            }
        }

        void fragment() {
            vec4 result;
            if (water) {
                vec3 deep = vec3(0.05, 0.20, 0.32);
                vec3 shallow = vec3(0.30, 0.55, 0.62);
                float ripple = 0.0;
                if (has_texture) {
                    vec2 uv2 = UV * 1.7 + vec2(TIME * -0.018, TIME * 0.014);
                    vec4 wave_a = texture(diffuse, UV);
                    vec4 wave_b = texture(diffuse, uv2);
                    ripple = city ? clamp(wave_a.a + wave_b.a, 0.0, 1.0) : (wave_a.r + wave_b.r) * 0.5;
                }
                float elevation = clamp((mat3(INV_VIEW_MATRIX) * VIEW).y, 0.0, 1.0);
                float fresnel = pow(1.0 - elevation, 3.0);
                vec3 base = mix(mix(deep, shallow, ripple), shallow, fresnel * 0.4);
                result = vec4(base + vec3(pow(elevation, 8.0) * 0.25), mix(0.78, 0.94, fresnel));
            } else if (glossy) {
                result = vec4(texture(ink, rounded).rgb * COLOR.rgb, 1.0);
            } else if (debug_volume) {
                result = vec4(0.85, 0.85, 0.9, 0.18);
            } else {
                vec2 uv = edged(UV, max(abs(dFdx(UV)), abs(dFdy(UV))), vec2(textureSize(diffuse, 0)), edges);
                vec4 texel = has_texture ? texture(diffuse, uv) : vec4(1.0);
                vec3 shine = vec3(0.0);
                if (window_mask) {
                    texel.rgb = mix(texture(other, extra == 1 ? across : UV * 0.2).rgb, texel.rgb, texel.a);
                    texel.a = 1.0;
                } else if (extra == 2) {
                    vec4 dirt = texture(other, across);
                    texel = mix(texel, dirt, dirt.a);
                } else if (extra >= 3) {
                    if (extra == 3) shine = texture(ink, spot.xy).rgb * texel.a * spot.z;
                    texel.a = 1.0;
                }
                if (person) {
                    result = texel * vec4(shade, tint.a);
                    if (ink_dims || ink_shines) {
                        vec4 round = texture(ink, rounded);
                        if (ink_dims) result.rgb *= round.a;
                        if (ink_shines) result.rgb += round.rgb;
                    }
                    result.rgb = min(result.rgb, vec3(1.0)) * lamp_veil;
                } else if (extra == 4) {
                    result = vec4(texel.rgb * COLOR.rgb * hours[usm_sky], 1.0);
                } else if (timed) {
                    result = texel * (usm_painted > 0.5 ? COLOR.rrra : COLOR) * vec4(hours[usm_sky], 1.0);
                } else {
                    result = texel * COLOR * vec4(lod_color, 1.0);
                }
                result.rgb += shine;
            }
            result *= render_color;
            result.a *= opacity;
            COVERAGE
            if (city) {
                float haze = smoothstep(80.0, 2350.0, length(VERTEX)) * (1.0 - clear_air);
                if (layer == 4)
                    haze = (1.0 - usm_painted) * (1.0 - smoothstep(0.0, 0.13, -normalize(mat3(INV_VIEW_MATRIX) * VIEW).y));
                result.rgb = mix(result.rgb, horizon, haze);
            }
            if (layer != 4) {
                if (dusted > 0.0) result.rgb = weathered(result.rgb, inner, level, dusted) * usm_gloom;
                result.rgb = mix(result.rgb, MISTY, misted(length(VERTEX)) * (1.0 - clear_air));
            }
            ALBEDO = OUTPUT_IS_SRGB ? result.rgb : pow(max(result.rgb, vec3(0.0)), vec3(2.2));
            OUTPUT_ALPHA
        }
        """;

    private const string Edges = """
        vec2 edged(vec2 uv, vec2 wide, vec2 size, int sides) {
            if ((sides & 96) == 0) return uv;
            vec2 rim = min(vec2(0.5), 0.5 * exp2(max(ceil(log2(max(max(wide.x * size.x, wide.y * size.y), 1.0))), 0.0)) / size);
            return vec2((sides & 32) != 0 ? clamp(uv.x, rim.x, 1.0 - rim.x) : uv.x, (sides & 64) != 0 ? clamp(uv.y, rim.y, 1.0 - rim.y) : uv.y);
        }
        """;

    private const string Spot = """
        vec3 spot_of(vec3 normal, vec3 to_eye) {
            vec3 middle = normalize(normalize(to_eye) + vec3(0.0, 1.0001, 0.0));
            vec3 side = normalize(cross(normal, vec3(0.2981, 0.1987, 0.9336))), up = cross(normal, side);
            return vec3(vec2(dot(middle, side), dot(middle, up)) * 0.5 + 0.5, step(0.0, normal.y));
        }
        """;

    private static readonly Dictionary<int, Shader> _programs = new();

    private const string Figured = """
        instance uniform vec3 lamp_way = vec3(0.6537, 2.7837, 0.9075);
        instance uniform vec3 lamp_tone = vec3(0.50196);
        instance uniform vec3 lamp_base = vec3(1.0);
        instance uniform float lamp_veil = 1.0;
        """, Plain = "const vec3 lamp_way = vec3(0.0, 1.0, 0.0), lamp_tone = vec3(0.0), lamp_base = vec3(1.0); const float lamp_veil = 1.0;";

    internal CityPreparation.Pending<bool>? PreparePrograms(bool opaque)
    {
        if (!SurfaceMaps.TakesOcclusion || Engine.IsEditorHint()) return null;
        var programs = new List<Shader>();
        foreach (bool cull in new[] { false, true })
        {
            var solid = Program(0, city: true, cullBack: cull);
            var combined = Merged(solid)!;
            if (opaque)
            {
                programs.Add(solid);
                programs.Add(combined);
                continue;
            }
            programs.Add(Fading(solid));
            programs.Add(Fading(combined));
            for (int blend = 1; blend <= 3; ++blend)
            {
                var single = Program(blend, city: true, cullBack: cull);
                if (blend == 1 || blend == 2 && cull) programs.Add(single);
                programs.Add(Merged(single)!);
            }
        }
        if (opaque)
        {
            programs.Add(Program(0, sky: true));
            programs.Add(Program(2, sky: true));
        }
        else programs.Add(Program(2));
        return Compile(programs);
    }

    internal CityPreparation.Pending<bool>? PrepareObjectPrograms()
    {
        if (!SurfaceMaps.TakesOcclusion || Engine.IsEditorHint()) return null;
        List<Shader> programs = [
            Program(1), Program(Inside, cullBack: true),
            Program(0, cullBack: true), Program(1, cullBack: true), Program(2, cullBack: true), Program(3, cullBack: true),
            Program(0, cullBack: true, figure: true), Program(1, cullBack: true, figure: true)
        ];
        GameEffect.AddPrograms(programs);
        return Compile(programs);
    }

    private static CityPreparation.Pending<bool> Compile(List<Shader> programs) => new(() =>
    {
        foreach (var program in programs) program.GetRid();
        return true;
    });

    private Shader Program(int blend, bool sky = false, bool city = false, bool cullBack = false, bool figure = false)
    {
        PaintedLight.Ready();
        blend = blend switch { 5 => 2, 6 => 3, 7 => 4, _ => blend };
        int key = (city ? 200 : sky ? 100 : figure ? 300 : 0) + (cullBack ? 1000 : 0) + blend;
        if (_programs.TryGetValue(key, out var shader)) return shader;
        string mode = blend switch
        {
            3 or 6 => "blend_add", 4 or 7 => "blend_sub", 8 => "blend_mul", Inside => "blend_mix, depth_draw_always", _ => "blend_mix"
        };
        string coverage = blend == 0 ? "" : "if (result.a <= alpha_reference) discard;";
        string alpha = blend switch
        {
            < 2 => "",
            8 => "ALBEDO = vec3(result.a); ALPHA = 1.0;",
            _ => "ALPHA = result.a;"
        };
        if (sky)
        {
            mode += ", depth_draw_never, fog_disabled";
            alpha = (blend == 0 ? "ALPHA = 1.0;" : alpha) + " DEPTH = 0.000001;";
        }
        string code = (city ? CitySource.Replace("SURFACE_UNIFORMS", SurfaceMaps.Uniforms)
                .Replace("SURFACE_FRAGMENT", SurfaceMaps.Fragment).Replace("SURFACE_LIGHT", SurfaceMaps.Light).Replace("SURFACE_SLICE", SurfaceMaps.Single)
                .Replace(SurfaceMaps.Unlit, SurfaceMaps.TakesOcclusion ? "" : SurfaceMaps.Unlit) : Source.Replace("FIGURE_LIGHT", figure ? Figured : Plain))
                .Replace("AIR", Air.Uniforms).Replace("MISTY", blend is 3 or 4 or 6 or 7 or 8 ? "vec3(0.0)" : "usm_mist.rgb")
                .Replace("EDGES", Edges).Replace("SPOT", Spot)
                .Replace("CULL_MODE", cullBack ? "cull_back" : "cull_disabled").Replace("BLENDING", mode).Replace("COVERAGE", coverage).Replace("OUTPUT_ALPHA", alpha);
        return _programs[key] = new Shader { Code = city && blend != 0 ? WithFade(code) : code };
    }

    private static readonly Dictionary<Shader, Shader> _vehicles = [];

    internal static Shader Vehicle(Shader source)
    {
        if (_vehicles.TryGetValue(source, out var shader)) return shader;
        string code = source.Code.Replace("const float dusted = 0.0;", "const float dusted = 0.72;").Replace("void vertex() {", """
            instance uniform vec3 vehicle_paint = vec3(1.0);
            void vertex() {
                if (UV2.x > 0.5) COLOR.rgb = floor(COLOR.rgb * vehicle_paint * 255.0) / 255.0;
            """);
        return _vehicles[source] = new Shader { Code = code };
    }

    private static Shader? _missionBeam;

    internal static void MissionBeam(MeshInstance3D beam)
    {
        if (RenderingServer.GetCurrentRenderingDriverName() != "vulkan" || beam.GetActiveMaterial(0) is not ShaderMaterial source) return;
        _missionBeam ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;
                uniform sampler2D diffuse : repeat_enable, filter_linear_mipmap;
                uniform vec4 render_color = vec4(1.0);
                varying float across;
                varying flat float distance_to_base;

                void vertex() {
                    distance_to_base = length(MODELVIEW_MATRIX[3].xyz);
                    VERTEX.xz *= clamp(distance_to_base / 320.0, 1.0, 5.0);
                    vec2 offset = CAMERA_POSITION_WORLD.xz - MODEL_MATRIX[3].xz;
                    vec2 radial = (mat3(MODEL_MATRIX) * vec3(VERTEX.x, 0.0, VERTEX.z)).xz;
                    across = dot(normalize(radial), vec2(-offset.y, offset.x)) / max(length(offset), 2.0 * length(radial));
                }

                void fragment() {
                    float ray = texture(diffuse, UV).r;
                    float halo = 1.0 - smoothstep(0.0, 1.0, abs(across));
                    float core = 1.0 - smoothstep(0.0, 0.3, abs(across));
                    float peak = max(render_color.r, max(render_color.g, render_color.b));
                    vec3 tint = render_color.rgb / max(peak, 0.001);
                    float pulse = sqrt(sqrt(render_color.a)) * smoothstep(0.0, 0.15, peak);
                    float fade = smoothstep(max(1.0, 0.08 * distance_to_base), max(13.0, 0.48 * distance_to_base), -VERTEX.z);
                    float strength = mix(0.48, 0.96, smoothstep(6.0, 120.0, -VERTEX.z));
                    ALBEDO = tint * (0.72 + 0.4 * ray) + vec3(0.14 * core * core);
                    float light = halo * (0.25 + 1.15 * ray) + core * 0.32 + 0.06 * ray;
                    ALPHA = COLOR.a * pulse * fade * strength * light * smoothstep(0.0, 0.16, UV.y);
                }
                """
        };
        var material = new ShaderMaterial { ResourceName = "Mission beam", Shader = _missionBeam };
        material.SetShaderParameter("diffuse", source.GetShaderParameter("diffuse"));
        beam.SetSurfaceOverrideMaterial(0, material);
        beam.ExtraCullMargin = 10f;
    }

    private static Shader? _outline;

    public static ShaderMaterial Outline(Vector3 color, float width)
    {
        _outline ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_front, shadows_disabled, fog_disabled;
                uniform vec3 ink;
                uniform float width = 1.0;
                global uniform vec4 usm_mist;
                void vertex() {
                    float far = clamp(distance((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz, INV_VIEW_MATRIX[3].xyz), 0.5, 14.0);
                    float line = far <= 0.5 ? 0.4 : far * (0.9 - 0.8 * far / 14.0);
                    VERTEX += NORMAL * 0.0025 * line * width;
                }
                void fragment() {
                    vec3 line = mix(ink, usm_mist.rgb, 1.0 - exp(-usm_mist.a * max(length(VERTEX) - 8.0, 0.0)));
                    ALBEDO = line;
                }
                """
        };
        var material = new ShaderMaterial { ResourceName = "Outline", Shader = _outline };
        material.SetShaderParameter("ink", color);
        material.SetShaderParameter("width", MathF.Max(1f, width));
        return material;
    }

    private static Shader? _line;

    internal const string LineWidth = """
        float line_width(float far, uint layers, mat4 projection) {
            uint angle = layers >> 24u;
            float side = angle == 0u ? 1.0 / projection[0][0] : exp2((float(angle) - 128.0) / 32.0);
            return far > 20.0 ? 0.0 : 0.003 * clamp(far, 1.0, 10.0) * side;
        }
        """;

    public static ShaderMaterial InkLine(Vector3 middle)
    {
        _line ??= new Shader
        {
            Code = "shader_type spatial;\nrender_mode unshaded, cull_front, shadows_disabled, fog_disabled;\nuniform vec3 middle;\n" + LineWidth + """
                void vertex() {
                    float width = line_width(-(MODELVIEW_MATRIX * vec4(middle, 1.0)).z, CAMERA_VISIBLE_LAYERS, PROJECTION_MATRIX);
                    VERTEX = width > 0.0 ? VERTEX + NORMAL * width : middle;
                }
                void fragment() { ALBEDO = vec3(0.0); }
                """
        };
        var material = new ShaderMaterial { ResourceName = "InkLine", Shader = _line };
        material.SetShaderParameter("middle", middle);
        return material;
    }

    private readonly Dictionary<Texture2D, ShaderMaterial> _glossy = [];

    internal ShaderMaterial Glossy(Texture2D? picture)
    {
        if (picture != null && _glossy.TryGetValue(picture, out var known)) return known;
        var made = new ShaderMaterial { ResourceName = "Glossy", Shader = Program(0) };
        made.SetShaderParameter("glossy", true);
        if (picture == null) return made;
        made.SetShaderParameter("ink", picture);
        return _glossy[picture] = made;
    }

    private static readonly HashSet<string> Uppermost = new(StringComparer.OrdinalIgnoreCase)
    {
        "obj_busstop_lights", "obj_busstop_st", "b0_rh_ofcvertwind", "b0_pi_ofcvertwind", "cos_le_grass", "cos_gh_gutter",
        "bs0_qh_brkside32", "bs0_rg_brkside32", "qh_brkside32_cos", "str_crosswlk", "bs0_blg_parapit_deco"
    };

    internal const int Overlay = -1;
    private const int Inside = 9;

    internal static int Order(bool blended, bool beneath) => !blended ? 0 : beneath ? Overlay - 1 : Overlay;

    private static Shader? _rim, _shaft;

    private static ShaderMaterial Hole(string name, bool rim)
    {
        const string begin = "shader_type spatial;\nrender_mode unshaded, blend_mix, shadows_disabled, fog_disabled, ", end = "ALBEDO = vec3(0.0); ALPHA = 0.0;", nearer = """
            void vertex() {
                vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
                float unit = 0.00002 * (1.0 - CLIP_SPACE_FAR) * max(clip.w, 0.0);
                clip.z += min(unit, abs(PROJECTION_MATRIX[3][2]) * max(0.01 / max(clip.w, 0.001), 0.001));
                POSITION = clip;
            }
            """;
        var shader = rim ? _rim ??= new Shader { Code = begin + "cull_disabled, depth_draw_never;\nstencil_mode write, 1;\n" + nearer + "\nvoid fragment() { " + end + " }" }
            : _shaft ??= new Shader { Code = begin + "cull_disabled, depth_draw_always, depth_test_inverted;\nstencil_mode read, compare_equal, 1;\nvoid fragment() { " + end + " DEPTH = 0.0; }" };
        return new ShaderMaterial { ResourceName = name, Shader = shader, RenderPriority = rim ? Overlay - 5 : Overlay - 4 };
    }

    private static float Nudge(string name, int blend) =>
        name.StartsWith("lod", StringComparison.OrdinalIgnoreCase) ? -1f : blend >= 2 || Uppermost.Contains(name) ? 1f : 0f;

    public ShaderMaterial Create(string model, string name, string shader, Texture2D? diffuse,
        PersonMaterial? person, bool world = false, PcmPass? pass = null) =>
        Resolve(Describe(model, name, shader, diffuse, person, world, pass, false));

    internal CityBinding Describe(string model, string name, string shader, Texture2D? diffuse,
        PersonMaterial? person, bool world, PcmPass? pass, bool defer)
    {
        bool sky = world && model.StartsWith("sky_", StringComparison.OrdinalIgnoreCase);
        bool water = shader is "usocean" or "usocean2";
        bool debug = shader is "uscolorvol" or "usshadowvol", inside = pass is { Hole: 3 };
        if (pass is { Hole: 1 or 2 } hole) return new CityBinding { Name = name, Blended = true, Material = Hole(name, hole.Hole == 1) };
        int blend = water || debug ? 2 : inside ? Inside : pass?.Blend ?? 0;

        bool city = world && !sky && !water && !debug && !inside && person == null;
        float bias = pass is { } layer ? (layer.DepthBias > 0 ? layer.DepthBias : Nudge(name, blend)) : 0f;
        bool cull = !sky && !water && !debug && pass?.CullBack == true;
        var program = Program(blend, sky, city, cull, person != null);
        var binding = new CityBinding
        {
            Name = name, Hidden = debug || world && shader == "usocean", CullBack = cull, Program = city ? program : null, Picture = diffuse, Solid = city && blend == 0,
            Blended = blend >= 2, Glow = blend is 3 or 6, Bias = bias,
            Reference = blend == 1 ? (pass?.Reference ?? 0) / 255f : 0f,
            Opacity = pass?.Opacity ?? 1f, Scrolling = pass is { } settings && settings.Scroll != Vector2.Zero
        };
        if (defer) return binding;
        var result = binding.Material = new ShaderMaterial { ResourceName = name, Shader = program };
        if (debug) result.SetMeta("debug_volume", true);
        if (pass is { } state)
        {
            if (!world)
            {
                string usage = shader switch
                {
                    "usm_building" or "usbuildingglass" => "Opaque · window mask",
                    "usocean2" => "Ocean · shoreline mask",
                    _ when inside => "Inside of a hole",
                    _ when debug => "Volume",
                    _ => blend switch
                    {
                        0 => "Opaque",
                        1 => $"Cutout > {state.Reference}/255",
                        2 or 5 => "Alpha blend",
                        3 or 6 => "Additive",
                        4 or 7 => "Subtractive",
                        _ => "Multiply"
                    }
                };
                result.SetMeta("pcm_pass", $"{shader}  ·  {usage}");
            }
            if (city && bias != 0) result.SetShaderParameter("depth_bias", bias);
            if (blend == 1) result.SetShaderParameter("alpha_reference", state.Reference / 255f);
            if (state.Opacity != 1f) result.SetShaderParameter("opacity", state.Opacity);
            if (state.Scroll != Vector2.Zero)
            {
                result.SetShaderParameter("uv_speed", state.Scroll);
                result.SetMeta("scrolling", true);
            }
        }
        if (blend >= 2) result.SetMeta("blended", true);
        if (city)
        {
            if (blend == 0) result.SetMeta("solid", true);
            else if (blend >= 2) result.RenderPriority = Overlay;
            LightSource(result, blend is 3 or 6);
        }
        else if (inside)
        {
            result.SetShaderParameter("extra", 4);
            result.RenderPriority = Overlay - 3;
        }
        else if (world)
        {
            result.SetShaderParameter("city", true);
            result.SetShaderParameter("horizon", Horizon);
        }
        if (sky)
        {
            result.SetShaderParameter("layer", 4);
            result.RenderPriority = blend == 0 ? -128 : -127;
        }
        if (world && water)
        {
            result.SetShaderParameter("wave_scale", 0.009f);
            result.SetShaderParameter("ocean_scale", 0.19f);
            result.RenderPriority = -100;
        }
        if (diffuse != null) result.SetShaderParameter("diffuse", diffuse);
        result.SetShaderParameter("has_texture", diffuse != null);
        if (!city) result.SetShaderParameter("water", water);
        result.SetShaderParameter("debug_volume", debug);
        if (person != null)
        {
            result.SetShaderParameter("person", true);
            result.SetShaderParameter("lit", person.Lit);
            result.SetShaderParameter("tint", person.Tint);
            result.SetShaderParameter("ink_dims", person.Ink != null && person.Dims);
            result.SetShaderParameter("ink_shines", person.Ink != null && person.Shines);
            if (person.Ink != null) result.SetShaderParameter("ink", person.Ink);
        }
        return binding;
    }
}
