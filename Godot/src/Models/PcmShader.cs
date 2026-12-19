using System;
using System.Collections.Generic;
using Godot;

namespace SpiderBrowser.Models;

// PCM materials use the per-section states in PcmPass. Skeleton3D supplies the
// skinned vertex and normal before Godot calls vertex().
internal sealed partial class PcmShader
{
    internal CityWorld.SkyType Sky { get; set; }
    internal int SkyIndex => Sky switch
    {
        CityWorld.SkyType.Night => 1, CityWorld.SkyType.Rainy => 2, CityWorld.SkyType.Sunset => 3, _ => 0
    };
    // USM.exe 55DFB0, ARGB table at 922548 in day / night / rain / sunset order.
    internal Vector3 Horizon => SkyIndex switch
    {
        1 => new Vector3(26, 34, 60) / 255f,
        2 => new Vector3(41, 34, 55) / 255f,
        3 => new Vector3(144, 105, 107) / 255f,
        _ => new Vector3(173, 225, 255) / 255f
    };

    private const string Source = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, BLENDING;
        uniform sampler2D diffuse : hint_default_white, repeat_enable, filter_linear_mipmap;
        uniform sampler2D ink : hint_default_black, repeat_disable;
        uniform bool has_texture;
        uniform float alpha_reference = 0.0;
        uniform float opacity = 1.0;
        uniform vec2 uv_speed = vec2(0.0);
        uniform bool person;
        uniform bool procedural_lit;
        uniform vec4 tint = vec4(1.0);
        uniform bool use_ink;
        uniform bool lit;
        uniform bool water;
        uniform vec3 lod_color = vec3(1.0);
        uniform int layer;
        uniform bool city;
        uniform bool window_mask;
        uniform vec3 horizon;
        uniform float wave_scale = 1.0;
        uniform float ocean_scale = 1.0;
        uniform bool debug_volume;

        void vertex() {
            UV += fract(uv_speed * TIME);
            if (layer == 4) {
                // Draw the original skydome at the camera, within the editor far plane.
                MODELVIEW_MATRIX = VIEW_MATRIX * mat4(mat3(MODEL_MATRIX));
                MODELVIEW_MATRIX[3] = vec4(mat3(VIEW_MATRIX) * vec3(0.0, -0.85, 0.0), 1.0);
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
                    // The ocean frame sequence has a constant RGB and animated alpha.
                    ripple = city ? clamp(wave_a.a + wave_b.a, 0.0, 1.0) : (wave_a.r + wave_b.r) * 0.5;
                }
                float elevation = clamp((mat3(INV_VIEW_MATRIX) * VIEW).y, 0.0, 1.0);
                float fresnel = pow(1.0 - elevation, 3.0);
                vec3 base = mix(mix(deep, shallow, ripple), shallow, fresnel * 0.4);
                result = vec4(base + vec3(pow(elevation, 8.0) * 0.25), mix(0.78, 0.94, fresnel));
            } else if (procedural_lit) {
                vec3 normal = mat3(INV_VIEW_MATRIX) * normalize(NORMAL);
                float light = max(dot(normal, vec3(0.0, 0.57735026, -0.81649655)), 0.0);
                result = vec4(COLOR.rgb * (0.18 + 0.82 * light), COLOR.a);
            } else if (debug_volume) {
                result = vec4(0.85, 0.85, 0.9, 0.18);
            } else {
                vec4 texel = has_texture ? texture(diffuse, UV) : vec4(1.0);
                if (window_mask) {
                    texel.rgb = mix(texture(ink, UV).rgb, texel.rgb, texel.a);
                    texel.a = 1.0;
                }
                if (person) {
                    vec3 n = normalize(NORMAL);
                    vec3 world_normal = mat3(INV_VIEW_MATRIX) * n;
                    vec3 light_dir = vec3(0.0, 0.57735026, -0.81649655);
                    float light = lit ? max(dot(world_normal, light_dir), 0.0) : 0.0;
                    result = texel * vec4(mix(tint.rgb, vec3(1.0), light), tint.a);
                    if (use_ink) {
                        vec4 ink_sample = texture(ink, vec2(n.x, -n.y) * 0.5 + 0.5);
                        result.rgb = result.rgb * ink_sample.a + ink_sample.rgb;
                    }
                } else {
                    result = texel * COLOR * vec4(lod_color, 1.0);
                }
            }
            result.a *= opacity;
            COVERAGE
            if (city) {
                float haze = smoothstep(80.0, 2350.0, length(VERTEX));
                if (layer == 4)
                    haze = 1.0 - smoothstep(0.0, 0.13, -normalize(mat3(INV_VIEW_MATRIX) * VIEW).y);
                result.rgb = mix(result.rgb, horizon, haze);
            }
            // The original preview does its texture math in display space.
            ALBEDO = OUTPUT_IS_SRGB ? result.rgb : pow(max(result.rgb, vec3(0.0)), vec3(2.2));
            OUTPUT_ALPHA
        }
        """;

    private readonly Dictionary<int, Shader> _programs = new();

    private Shader Program(int blend, bool sky = false, bool city = false)
    {
        int key = city ? 200 + blend : sky ? 100 + blend : blend;
        if (_programs.TryGetValue(key, out var shader)) return shader;
        string mode = blend switch
        {
            3 or 6 => "blend_add", 4 or 7 => "blend_sub", 8 => "blend_mul", _ => "blend_mix"
        };
        // D3DCMP_GREATER runs on the composed pixel, including vertex
        // opacity. A cutout remains in the opaque depth-writing pass.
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
        shader = new Shader
        {
            Code = (city ? CitySource : Source).Replace("BLENDING", mode).Replace("COVERAGE", coverage).Replace("OUTPUT_ALPHA", alpha)
        };
        return _programs[key] = shader;
    }

    private ShaderMaterial? _procedural;

    public ShaderMaterial Procedural()
    {
        if (_procedural != null) return _procedural;
        _procedural = new ShaderMaterial { ResourceName = "Procedural", Shader = Program(0) };
        _procedural.SetShaderParameter("procedural_lit", true);
        return _procedural;
    }

    public ShaderMaterial Create(string model, string name, string shader, Texture2D? diffuse,
        PersonMaterial? person, bool world = false, PcmPass? pass = null)
    {
        bool sky = world && model.StartsWith("sky_", StringComparison.OrdinalIgnoreCase);
        bool water = shader is "usocean" or "usocean2";
        bool debug = shader is "uscolorvol" or "usshadowvol" || pass is { StencilOnly: true };
        int blend = water || debug ? 2 : pass?.Blend ?? 0;

        bool city = world && !sky && !water && !debug && person == null;
        var result = new ShaderMaterial { ResourceName = name, Shader = Program(blend, sky, city) };
        if (pass is { } state)
        {
            if (!world)
            {
                string usage = shader switch
                {
                    "usm_building" or "usbuildingglass" => "Opaque · window mask",
                    "usocean2" => "Ocean · shoreline mask",
                    _ when state.StencilOnly => "Stencil only",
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
            if (blend == 1) result.SetShaderParameter("alpha_reference", state.Reference / 255f);
            if (state.Opacity != 1f) result.SetShaderParameter("opacity", state.Opacity);
            if (state.Scroll != Vector2.Zero)
            {
                result.SetShaderParameter("uv_speed", state.Scroll);
                result.SetMeta("scrolling", true);
            }
        }
        if (city)
        {
            if (blend == 0) result.SetMeta("solid", true);
            result.SetShaderParameter("horizon", Horizon);
            result.SetShaderParameter("lod_scale", DetailScale);
            result.SetShaderParameter("night", SkyIndex == 1);
            result.SetShaderParameter("glow", blend is 3 or 6);
            if (_light != null) result.SetShaderParameter("ramp", _light);
            if (_windows != null) result.SetShaderParameter("window_ramp", _windows);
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
            // The sea lies just below pavement. Preview-sized waves would flood streets.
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
            result.SetShaderParameter("use_ink", person.Ink != null);
            if (person.Ink != null) result.SetShaderParameter("ink", person.Ink);
        }
        return result;
    }
}
