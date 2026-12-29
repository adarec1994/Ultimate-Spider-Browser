using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

internal static class Air
{
    private static readonly StringName Mist = "usm_mist", Gloom = "usm_gloom", Snow = "usm_snow", Wet = "usm_wet", Glow = "usm_glow";
    private static (Vector4 Mist, Vector3 Gloom, Vector4 Snow, float Wet) _shown = (Vector4.Zero, Vector3.One, Vector4.Zero, 0f);

    internal static float Shade { get; private set; } = 1f;

    internal const string Uniforms = """
        global uniform vec4 usm_mist;
        global uniform vec3 usm_gloom;
        global uniform vec4 usm_snow;
        global uniform float usm_wet;

        float misted(float far) { return usm_mist.a <= 0.0 ? 0.0 : 1.0 - exp(-usm_mist.a * max(far - 8.0, 0.0)); }
        float drift_hash(vec2 p) {
            vec3 q = fract(vec3(p.xyx) * 0.1031);
            q += dot(q, q.yzx + 33.33);
            return fract((q.x + q.y) * q.z);
        }
        float drift(vec2 p) {
            vec2 i = floor(p), f = p - i;
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(drift_hash(i), drift_hash(i + vec2(1.0, 0.0)), f.x), mix(drift_hash(i + vec2(0.0, 1.0)), drift_hash(i + vec2(1.0)), f.x), f.y);
        }
        vec3 weathered(vec3 color, vec3 at, float level, float most) {
            if (usm_wet != 0.0) color *= 1.0 - abs(usm_wet) * smoothstep(0.6, 0.9, level) * most * mix(0.20, usm_wet > 0.0 ? 0.40 : 0.20, smoothstep(0.40, 0.56, drift(at.xz * 0.33) * 0.62 + drift(at.xz * 1.25 + 9.0) * 0.38));
            if (usm_snow.a <= 0.0 || level < 0.35) return color;
            float lies = drift(at.xz * 0.42) * 0.62 + drift(at.xz * 1.7 + at.y) * 0.38;
            float amount = usm_snow.a * most * smoothstep(0.35, 0.8, level);
            float edge = amount * 1.16 - 0.08, body = smoothstep(lies - 0.05, lies + 0.02, edge), heart = smoothstep(lies + 0.03, lies + 0.16, edge);
            vec3 white = usm_snow.rgb * mix(vec3(0.70, 0.78, 0.94), vec3(1.0), heart);
            return mix(color, white * (0.94 + 0.06 * drift(at.xz * 0.23 + 7.0)), body);
        }
        """;

    internal static void Ready(string[] known)
    {
        void Add(StringName name, RenderingServer.GlobalShaderParameterType type, Variant value)
        {
            if (!known.Contains(name.ToString()) && !ProjectSettings.HasSetting($"shader_globals/{name}")) RenderingServer.GlobalShaderParameterAdd(name, type, value);
        }
        Add(Mist, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        Add(Gloom, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        Add(Snow, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        Add(Wet, RenderingServer.GlobalShaderParameterType.Float, 0f);
        Add(Glow, RenderingServer.GlobalShaderParameterType.Float, 0f);
    }

    internal static void Show(Vector4 mist, Vector3 gloom, Vector4 snow, float wet, float flash)
    {
        Shade = Math.Clamp((gloom.X + gloom.Y + gloom.Z) / 3f, 0f, 1f);
        var lit = gloom.Lerp(new Vector3(1.55f, 1.5f, 1.75f), 0.75f * flash);
        if (_shown == (mist, lit, snow, wet)) return;
        _shown = (mist, lit, snow, wet);
        RenderingServer.GlobalShaderParameterSet(Mist, mist);
        RenderingServer.GlobalShaderParameterSet(Gloom, lit);
        RenderingServer.GlobalShaderParameterSet(Snow, snow);
        RenderingServer.GlobalShaderParameterSet(Wet, wet);
    }

    internal static void Clear() => Show(Vector4.Zero, Vector3.One, Vector4.Zero, 0f, 0f);
}
