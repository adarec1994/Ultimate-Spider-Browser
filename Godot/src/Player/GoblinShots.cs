using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class GoblinFire(Goblin owner, Vector3 from, Vector3 way, float strong, IMark? mark, Vector3? goal = null) : Node3D
{
    private const float Swift = 34f, Turns = 2.4f, Lasts = 4f, Wide = 0.45f;
    private Vector3 _way = way.Normalized();
    private float _age;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = from;
        if (owner.Fires?.Fireball() is { } flames)
        {
            AddChild(flames);
            (flames.Size, flames.Scale) = (strong, Vector3.One * strong);
        }
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta, step = Swift * dt;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        if (goal is { } there)
        {
            if (_age > Lasts || GlobalPosition.DistanceTo(there) <= step + 0.4f) QueueFree();
            else GlobalPosition += _way * step;
            return;
        }
        if (mark is { Around: true, Alive: true } && (mark.Place - GlobalPosition).Normalized() is var toward && !toward.IsZeroApprox())
        {
            float angle = _way.AngleTo(toward), most = Turns * dt;
            _way = angle <= most || angle < 1e-3f ? toward : angle > 1.4f ? _way : _way.Slerp(toward, most / angle).Normalized();
        }
        var next = GlobalPosition + _way * step;
        var met = owner.Meets(GlobalPosition, next + _way * 0.3f, Wide);
        if (met != null || _age > Lasts)
        {
            owner.Explodes((met ?? next) - _way * 0.25f, strong);
            QueueFree();
            return;
        }
        GlobalPosition = next;
    }
}
