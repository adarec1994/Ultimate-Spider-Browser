using Godot;
using SpiderBrowser.Story;
using System;

namespace SpiderBrowser.Models;

internal sealed partial class Lightning : Node3D
{
    private const int Bends = 16, Twigs = 9;
    private const float Broad = 3.6f, Thin = 1.5f, Lives = 0.5f;
    private readonly TubeMesh _stem = new() { Radius = Broad, Sides = 2, Tiles = 0.04f }, _twig = new() { Radius = Thin, Sides = 2, Tiles = 0.04f };
    private float _age;

    internal Lightning(Vector3 from, Vector3 to, Texture2D? core, CityWeather dice)
    {
        Name = "Lightning";
        Shape(_stem, from, to, Bends, dice);
        int fork = 3 + dice.Roll(6);
        float reach = from.DistanceTo(to) / 3f;
        var start = GameSpace.ToGodot(_stem.Points[fork]);
        Shape(_twig, start, new Vector3(start.X + dice.Roll(-reach, reach), Mathf.Lerp(start.Y, to.Y, 0.6f), start.Z + dice.Roll(-reach, reach)), Twigs, dice);
        foreach (var part in new[] { _stem, _twig })
        {
            part.Texture(core);
            part.Additive(true);
            part.IgnoreOcclusionCulling = true;
            part.ExtraCullMargin = 400f;
            AddChild(part);
        }
    }

    private static void Shape(TubeMesh tube, Vector3 from, Vector3 to, int count, CityWeather dice)
    {
        var way = to - from;
        float length = way.Length(), wide = length / count * 0.62f;
        var side = way.Cross(MathF.Abs(way.Normalized().Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        var other = way.Cross(side).Normalized();
        float bow = dice.Roll(0f, MathF.PI);
        for (int i = 0; i < count; ++i)
        {
            float t = i / (count - 1f), loose = i == 0 || i == count - 1 ? 0f : 1f;
            var bend = side * (dice.Roll(-wide, wide) + MathF.Sin(t * 5f + bow) * length * 0.05f * (1f - t)) + other * dice.Roll(-wide, wide);
            tube.Points.Add(GameSpace.ToGodot(from + way * t + bend * loose));
        }
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        float glow = _age < 0.06f ? _age / 0.06f : _age < 0.1f ? 1f : _age < 0.135f ? 0f : MathF.Max(0f, 1f - (_age - 0.135f) / (Lives - 0.135f));
        foreach (var part in new[] { _stem, _twig })
        {
            part.Tint = new Color(0.93f * glow, 0.90f * glow, glow, glow);
            part.Changed();
        }
        if (_age > Lives) QueueFree();
    }
}
