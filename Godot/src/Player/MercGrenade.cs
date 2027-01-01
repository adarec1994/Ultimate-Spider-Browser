using Godot;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class MercGrenade(Mercenary owner, Vector3 from, Vector3 goal, bool ghost = false) : Node3D
{
    private const float Swift = 30f, Falls = 14f, Fuse = 2.6f, Springs = 0.42f, Rolls = 0.72f;
    private Vector3 _speed;
    private float _age;
    private int _bounces;
    private Node3D? _shell;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessMode = ProcessModeEnum.Pausable;
        GlobalPosition = from;
        float time = MathF.Max(0.05f, from.DistanceTo(goal) / Swift);
        _speed = (goal - from) / time + Vector3.Up * (0.5f * Falls * time);
        if ((_shell = owner.Effects?.Grenade()) is { } shell) AddChild(shell);
        AddChild(new BladeTrail(this, 0.14f));
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        _age += dt;
        _speed += Vector3.Down * (Falls * dt);
        var next = GlobalPosition + _speed * dt;
        var wall = owner.Bars(GlobalPosition, next);
        var met = ghost ? null : owner.City?.Life?.Along(GlobalPosition, next, 0.35f);
        if (met is { } him && (wall is not { } first || him.DistanceSquaredTo(GlobalPosition) < first.Position.DistanceSquaredTo(GlobalPosition)) || _age > Fuse || wall != null && _bounces > 1)
        {
            if (!ghost) owner.Explodes(met ?? wall?.Position ?? GlobalPosition);
            QueueFree();
            return;
        }
        if (wall is { } hit)
        {
            ++_bounces;
            float into = _speed.Dot(hit.Normal);
            _speed = (_speed - hit.Normal * into) * Rolls - hit.Normal * (into * Springs);
            next = hit.Position + hit.Normal * 0.06f;
            owner.Bounces(next);
        }
        GlobalPosition = next;
        _shell?.RotateObjectLocal(Vector3.Right, 11f * dt);
    }
}
