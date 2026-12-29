using Godot;
using System;

namespace SpiderBrowser.Models;

internal sealed class StylizedSky
{
    private readonly record struct Look(Color Zenith, Color Middle, Color Horizon, Color CloudLight, Color CloudTone, Color CloudDark,
        Color Glow, Color Body, float Size, float Rays, float Stars, float Cover, float Overcast, float ShadowOpacity, float CloudShadows,
        Color Lit, Color Shade)
    {
        internal static Look Between(in Look a, in Look b, float t)
        {
            float Mix(float from, float to) => Mathf.Lerp(from, to, t);
            return new(a.Zenith.Lerp(b.Zenith, t), a.Middle.Lerp(b.Middle, t), a.Horizon.Lerp(b.Horizon, t), a.CloudLight.Lerp(b.CloudLight, t),
                a.CloudTone.Lerp(b.CloudTone, t), a.CloudDark.Lerp(b.CloudDark, t), a.Glow.Lerp(b.Glow, t), a.Body.Lerp(b.Body, t),
                Mix(a.Size, b.Size), Mix(a.Rays, b.Rays), Mix(a.Stars, b.Stars), Mix(a.Cover, b.Cover), Mix(a.Overcast, b.Overcast),
                Mix(a.ShadowOpacity, b.ShadowOpacity), Mix(a.CloudShadows, b.CloudShadows),
                a.Lit.Lerp(b.Lit, t), a.Shade.Lerp(b.Shade, t));
        }
    }

    private static readonly Look Day = new(new("1b62c4"), new("4fb0ee"), new("ade1ff"), new("fffdf6"), new("c9def6"), new("8aa9dc"),
        new("fff0c8"), new("fff7d6"), 0.046f, 0.45f, 0f, 0.80f, 0f, 1f, 0.75f, new(1.22f, 1.17f, 1.04f), new(0.58f, 0.68f, 0.90f));
    private static readonly Look Sunset = new(new("3b2a6e"), new("b8508a"), new("e88c62"), new("ffd29a"), new("e0788a"), new("7a4688"),
        new("ffb04a"), new("fff0b4"), 0.092f, 1f, 0.10f, 0.84f, 0f, 1f, 0.55f, new(1.45f, 1.20f, 0.92f), new(0.76f, 0.64f, 0.92f));
    private static readonly Look Dawn = new(new("35509c"), new("b98fc0"), new("f2b79c"), new("ffe6c4"), new("e3a6b8"), new("7f7cb8"),
        new("ffcf86"), new("fff4cc"), 0.080f, 0.85f, 0.12f, 0.78f, 0f, 1f, 0.55f, new(1.38f, 1.18f, 0.98f), new(0.70f, 0.66f, 0.94f));
    private static readonly Look Twilight = new(new("181544"), new("56387c"), new("a4607a"), new("b987bd"), new("6d4f98"), new("36295f"),
        new("e08a78"), new("fff0c8"), 0.080f, 0.60f, 0.55f, 0.76f, 0f, 1f, 0.5f, new(1.12f, 1.04f, 1.10f), new(0.82f, 0.76f, 0.98f));
    private static readonly Look Night = new(new("080a26"), new("152a62"), new("1d2f52"), new("6f86c8"), new("2f4284"), new("161f4c"),
        new("6f9ae8"), new("fbf4dc"), 0.070f, 0.10f, 1f, 0.62f, 0f, 1f, 0.6f, new(1.10f, 1.18f, 1.38f), new(0.70f, 0.72f, 0.92f));
    private static readonly Look Rain = new(new("231f38"), new("353250"), new("37324c"), new("7a78a0"), new("4a4768"), new("262238"),
        new("8a86a8"), new("c9c6d8"), 0.050f, 0f, 0f, 0.55f, 1f, 0.55f, 0f, new(1.10f, 1.10f, 1.14f), new(0.86f, 0.88f, 0.98f));

    private static readonly (float Hour, Look Look)[] Hours =
        [(0f, Night), (4.2f, Night), (5.3f, Twilight), (6.4f, Dawn), (8.8f, Day), (16.2f, Day), (18.3f, Sunset), (19.5f, Twilight), (20.7f, Night), (24f, Night)];

    private const float Change = 3f, Sundown = 19f, Moonrise = 19.7f, Moonset = 5f, Sunrise = 5.6f;
    private static readonly StringName ClockSlot = "clock", BodySlot = "body", ShineSlot = "shine", MoonSlot = "moon";
    private static readonly StringName ZenithSlot = "zenith", MiddleSlot = "middle", HorizonSlot = "horizon", CloudLightSlot = "cloud_light";
    private static readonly StringName CloudToneSlot = "cloud_tone", CloudDarkSlot = "cloud_dark", GlowSlot = "glow", BodyColorSlot = "body_color";
    private static readonly StringName BodySizeSlot = "body_size", RaysSlot = "rays", StarsSlot = "stars", CoverSlot = "cover";
    private static readonly StringName OvercastSlot = "overcast";
    private static readonly StringName Drift = "usm_cloud_drift", Light = "usm_cloud_light", Lit = "usm_lit", Shade = "usm_shade";

    private readonly MeshInstance3D _dome;
    private readonly ShaderMaterial _paint = new() { ResourceName = "StylizedSky", Shader = GD.Load<Shader>("res://src/World/StylizedSky.gdshader"), RenderPriority = -128 };
    private Look _from, _look;
    private Look? _painted;
    private Vector3 _fromLight;
    private double _clock;
    private float _change = 1f, _hour, _fromHour, _fromShine;
    private bool _rain;

    internal float Veiled { get; set; }
    internal Vector3 ToLight { get; private set; }
    internal Vector3 Sun { get; private set; } = Vector3.Up;
    internal float SunShine { get; private set; }
    internal float ShadowOpacity { get; private set; }
    internal Vector3 Horizon => Of(_look.Horizon);
    internal Vector3 Water => Of(_look.Horizon.Lerp(_look.Middle, 0.55f));

    internal StylizedSky(Node3D root, float hour, bool rain)
    {
        _dome = new MeshInstance3D
        {
            Name = "StylizedSky", Mesh = new BoxMesh { Size = Vector3.One * 20f, Material = _paint }, Layers = Scenes.ScenePage.Sky,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true, ExtraCullMargin = 16384,
            CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f)
        };
        root.AddChild(_dome);
        (_hour, _rain) = (hour, rain);
        Step(0, hour, rain, false);
    }

    internal void Leave()
    {
        if (GodotObject.IsInstanceValid(_dome)) _dome.QueueFree();
        RenderingServer.GlobalShaderParameterSet(Light, Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(Lit, Vector3.One);
        RenderingServer.GlobalShaderParameterSet(Shade, Vector3.One);
    }

    private static Vector3 Of(Color color) => new(color.R, color.G, color.B);

    private static Look LookAt(float hour)
    {
        int i = 1;
        while (i < Hours.Length - 1 && hour > Hours[i].Hour) ++i;
        var (before, after) = (Hours[i - 1], Hours[i]);
        return Look.Between(before.Look, after.Look, Mathf.SmoothStep(before.Hour, after.Hour, hour));
    }

    private static bool IsMoon(float hour) => hour < (Moonset + Sunrise) / 2f || hour >= (Sundown + Moonrise) / 2f;

    private static Vector3 BodyAt(float hour, bool moon)
    {
        float way = moon ? (Mathf.PosMod(hour - Moonrise, 24f)) / (24f - Moonrise + Moonset) : (hour - Sunrise) / (Sundown - Sunrise);
        if (moon && way > 1.4f) way -= 24f / (24f - Moonrise + Moonset);
        float turn = Mathf.DegToRad(287f - 180f * way), height = Mathf.DegToRad(moon ? 46f : 60f) * MathF.Sin(Math.Clamp(way, -0.2f, 1.2f) * MathF.PI);
        return new Vector3(MathF.Sin(turn) * MathF.Cos(height), MathF.Sin(height), MathF.Cos(turn) * MathF.Cos(height));
    }

    private static Vector3 Raised(Vector3 body)
    {
        const float lowest = 0.40f;
        float height = body.Y >= 0.5f ? body.Y : lowest + 0.1f * MathF.Max(0f, body.Y) / 0.5f;
        return (new Vector3(body.X, 0f, body.Z).Normalized() * MathF.Sqrt(1f - height * height) + Vector3.Up * height).Normalized();
    }

    private static Vector3 LightAt(float hour)
    {
        if (hour > Sundown && hour < Moonrise)
            return Raised(BodyAt(Sundown, false)).Lerp(Raised(BodyAt(Moonrise, true)) + Vector3.Up * 0.01f, Mathf.SmoothStep(Sundown, Moonrise, hour)).Normalized();
        if (hour > Moonset && hour < Sunrise)
            return Raised(BodyAt(Moonset, true)).Lerp(Raised(BodyAt(Sunrise, false)) + Vector3.Up * 0.01f, Mathf.SmoothStep(Moonset, Sunrise, hour)).Normalized();
        return Raised(BodyAt(hour, IsMoon(hour)));
    }

    internal void Step(double delta, float hour, bool rain, bool cut)
    {
        _clock += delta;
        float leap = MathF.Abs(Mathf.PosMod(hour - _hour + 12f, 24f) - 12f);
        if (leap > 0.4f || rain != _rain) (_from, _fromLight, _fromHour, _fromShine, _change) = (_look, ToLight, _hour, ShineAt(_hour), 0f);
        (_hour, _rain) = (hour, rain);
        _change = cut ? 1f : MathF.Min(1f, _change + (float)delta / Change);
        float t = Mathf.SmoothStep(0f, 1f, _change), shine = ShineAt(hour);
        (_look, ToLight) = (rain ? Rain : LookAt(hour), LightAt(hour));
        bool moon = IsMoon(hour);
        var body = BodyAt(hour, moon);
        if (_change < 1f)
        {
            _look = Look.Between(_from, _look, t);
            ToLight = (_fromLight.Lerp(ToLight, t) + Vector3.Up * 0.01f).Normalized();
            if (_change < 0.5f) (moon, body) = (IsMoon(_fromHour), BodyAt(_fromHour, IsMoon(_fromHour)));
            shine = _change < 0.5f ? _fromShine * (1f - 2f * _change) : shine * (2f * _change - 1f);
        }
        ShadowOpacity = _look.ShadowOpacity * shine * (1f - 0.75f * Veiled);
        (Sun, SunShine) = (body, moon ? 0f : shine * (1f - _look.Overcast));
        Paint(body, moon, shine);
    }

    private static float ShineAt(float hour) => Mathf.SmoothStep(-0.02f, 0.07f, BodyAt(hour, IsMoon(hour)).Y);

    private void Paint(Vector3 body, bool moon, float shine)
    {
        _paint.SetShaderParameter(ClockSlot, (float)(_clock % 36000.0));
        _paint.SetShaderParameter(BodySlot, body);
        _paint.SetShaderParameter(ShineSlot, shine);
        _paint.SetShaderParameter(MoonSlot, moon ? 1f : 0f);
        RenderingServer.GlobalShaderParameterSet(Drift, new Vector2((float)(_clock * 5.5 % 262144.0), (float)(_clock * 2.3 % 262144.0)));
        RenderingServer.GlobalShaderParameterSet(Light, new Vector4(ToLight.X, ToLight.Y, ToLight.Z, _look.CloudShadows * shine * (1f - Veiled)));
        var even = _look.Lit.Lerp(_look.Shade, 0.5f);
        RenderingServer.GlobalShaderParameterSet(Lit, Of(even.Lerp(_look.Lit, shine * (1f - 0.7f * Veiled))));
        RenderingServer.GlobalShaderParameterSet(Shade, Of(even.Lerp(_look.Shade, shine * (1f - 0.7f * Veiled))));
        if (_painted == _look) return;
        _painted = _look;
        _paint.SetShaderParameter(ZenithSlot, Of(_look.Zenith));
        _paint.SetShaderParameter(MiddleSlot, Of(_look.Middle));
        _paint.SetShaderParameter(HorizonSlot, Of(_look.Horizon));
        _paint.SetShaderParameter(CloudLightSlot, Of(_look.CloudLight));
        _paint.SetShaderParameter(CloudToneSlot, Of(_look.CloudTone));
        _paint.SetShaderParameter(CloudDarkSlot, Of(_look.CloudDark));
        _paint.SetShaderParameter(GlowSlot, Of(_look.Glow));
        _paint.SetShaderParameter(BodyColorSlot, Of(_look.Body));
        _paint.SetShaderParameter(BodySizeSlot, _look.Size);
        _paint.SetShaderParameter(RaysSlot, _look.Rays);
        _paint.SetShaderParameter(StarsSlot, _look.Stars);
        _paint.SetShaderParameter(CoverSlot, _look.Cover);
        _paint.SetShaderParameter(OvercastSlot, _look.Overcast);
    }
}
