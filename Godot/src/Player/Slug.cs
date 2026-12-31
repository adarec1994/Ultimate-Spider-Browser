using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class Slug(Vector3 from, Vector3 to, Streak streak, Texture2D? art = null) : Node3D
{
    private BulletLine _line = null!;
    private float _at;

    public override void _Ready() => AddChild(_line = new BulletLine(streak, art));

    public override void _Process(double delta)
    {
        float length = from.DistanceTo(to);
        var way = (to - from) / MathF.Max(length, 0.01f);
        if (_at >= length + streak.Trail)
        {
            QueueFree();
            return;
        }
        float head = MathF.Min(length, _at);
        _line.Draw(from + way * MathF.Max(0f, _at - streak.Trail), from + way * head, from + way * MathF.Min(length, head + streak.Length));
        _at += streak.Speed * (float)delta;
    }
}
