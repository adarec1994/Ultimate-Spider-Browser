using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed partial class SpiderSense : BoneAttachment3D
{
    private const float Moment = 0.1f, PerMetre = 0.35f, Smallest = 1f, Biggest = 3f, Behind = 0.15f;
    private static readonly Vector3 Offset = new(-0.2f, 0f, 0f);
    private Node3D _lines = null!;
    private GameAssets _assets = null!;
    private GameEntry? _spray;
    private GameEffect? _sparks;
    private float _left;

    internal Action? Begins;
    internal bool Tingles => _left > 0f;

    internal static SpiderSense? Create(GameAssets assets, GameEntry pack)
    {
        GameEntry? Find(uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name));
        if (Find(21, "fx_sm_tingling") is not { } lines) return null;
        var sense = new SpiderSense { Name = "SpiderSense", BoneName = "head", Visible = false, _assets = assets, _spray = Find(4, "fx_spidey_tingling") };
        sense.AddChild(sense._lines = assets.Build(lines, out _, out _, animate: false));
        return sense;
    }

    internal void Warn(float seconds = Moment)
    {
        if (seconds <= _left) return;
        if (!Tingles && !EffectNoise.Has(_assets, _spray)) Begins?.Invoke();
        _left = seconds;
    }

    public override void _Process(double delta)
    {
        if (Visible != Tingles)
        {
            Visible = Tingles;
            _sparks?.QueueFree();
            _sparks = null;
            if (Visible && GameEffect.Create(_assets, _spray, quiet: true) is { } sparks)
            {
                (_sparks, sparks.Position, sparks.Away) = (sparks, Offset, Behind);
                AddChild(sparks);
            }
        }
        if (!Tingles) return;
        _left -= (float)delta;
        if (GetViewport().GetCamera3D() is { } camera)
            _lines.Scale = Vector3.One * Math.Clamp(PerMetre * camera.GlobalPosition.DistanceTo(GlobalPosition), Smallest, Biggest);
    }
}
