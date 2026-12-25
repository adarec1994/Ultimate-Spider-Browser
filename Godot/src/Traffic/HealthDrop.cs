using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Traffic;

internal sealed partial class HealthDrop : Node3D
{
    private const float Height = 10f, FallSpeed = 9.8f, Spin = MathF.PI / 2f, Touch = 1.5f;
    private CityWorld _city = null!;
    private float _floor;
    private int _points;

    public static HealthDrop? Create(CityWorld city, GameAssets assets, PcmReader? tokens, SpiderMan hero, int points)
    {
        if (tokens == null) return null;
        var feet = hero.GlobalPosition;
        float top = hero.Ray(feet + Vector3.Up, feet + Vector3.Up * Height) is { } roof ? roof.Position.Y - 0.5f : feet.Y + Height;
        float floor = hero.Ray(feet + Vector3.Up, feet + Vector3.Down * 2f * Height) is { } ground ? ground.Position.Y + 1f : feet.Y;
        var drop = new HealthDrop { Name = "HealthDrop", _city = city, _points = points, _floor = floor };
        foreach (var mesh in CityWorld.TokenArt(assets, tokens, "token_health", (int)city.Detail))
            drop.AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        city.AddChild(drop);
        drop.GlobalPosition = new Vector3(feet.X, top, feet.Z);
        return drop;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        RotateY(Spin * dt);
        GlobalPosition = GlobalPosition with { Y = Mathf.MoveToward(GlobalPosition.Y, _floor, FallSpeed * dt) };
        if (_city.ActiveHero is not { Down: false } hero || hero.GlobalPosition.DistanceTo(GlobalPosition - Vector3.Up) > Touch) return;
        hero.Health.Add(_points);
        _city.Hud?.Play("fx_powerup");
        QueueFree();
    }
}
