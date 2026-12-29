using Godot;
using System.Linq;

namespace SpiderBrowser.Models;

internal static class PaintedLight
{
    internal const uint Casts = 1 << 17;
    internal const float Shade = 0.32f;
    internal static readonly StringName Horizon = "usm_horizon";
    private static readonly float[] Under = [0.4f, 0.8f, 0.2f, 0.4f];
    private static readonly StringName Painted = "usm_painted", Shadowed = "usm_shadowed", Heights = "usm_heights", Sky = "usm_sky";
    private static readonly Projection[] Steps =
    [
        Of(new(174, 174, 174), new(185, 185, 185), new(211, 211, 211), new(237, 237, 237)),
        Of(new(138, 203, 210), new(107, 146, 152), new(50, 44, 46), new(25, 0, 0)),
        Of(new(128, 128, 128), new(149, 149, 149), new(181, 181, 181), new(200, 200, 200)),
        Of(new(131, 131, 131), new(157, 157, 157), new(205, 205, 205), new(240, 240, 240))
    ];
    private static bool _there;

    private static Projection Of(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        static Vector4 Full(Vector3 color) => new Vector4(color.X, color.Y, color.Z, 255f) / 255f;
        return new(Full(a), Full(b), Full(c), Full(d));
    }

    internal static void Ready()
    {
        if (_there) return;
        _there = true;
        string[] known = Engine.IsEditorHint() ? [.. RenderingServer.GlobalShaderParameterGetList().Select(n => n.ToString())] : [];
        Air.Ready(known);
        void Add(StringName name, RenderingServer.GlobalShaderParameterType type, Variant value)
        {
            if (!known.Contains(name.ToString()) && !ProjectSettings.HasSetting($"shader_globals/{name}")) RenderingServer.GlobalShaderParameterAdd(name, type, value);
        }
        Add(Painted, RenderingServer.GlobalShaderParameterType.Float, 0f);
        Add(Shadowed, RenderingServer.GlobalShaderParameterType.Float, 0f);
        Add(Heights, RenderingServer.GlobalShaderParameterType.Mat4, Steps[0]);
        Add(Sky, RenderingServer.GlobalShaderParameterType.Int, 0);
        Add(Horizon, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(173, 225, 255) / 255f);
    }

    internal static void Turn(int sky)
    {
        Ready();
        RenderingServer.GlobalShaderParameterSet(Sky, sky);
    }

    internal static void Show(bool painted, int sky, bool shadows = false, bool above = false)
    {
        RenderingServer.GlobalShaderParameterSet(Painted, painted ? 1f : 0f);
        RenderingServer.GlobalShaderParameterSet(Shadowed, !painted || !shadows ? 0f : above ? -Under[sky] : Shade);
        RenderingServer.GlobalShaderParameterSet(Heights, Steps[sky]);
        Turn(sky);
    }

    internal static Vector3 Above(Vector3 way) => (way + 2f * Vector3.Up).Normalized();

    internal static Vector3 Falls(Vector3 way)
    {
        const float flattest = 0.7f;
        if (way.Y >= flattest) return way;
        var flat = new Vector3(way.X, 0f, way.Z).Normalized();
        return flat * Mathf.Sqrt(1f - flattest * flattest) + Vector3.Up * flattest;
    }
}
