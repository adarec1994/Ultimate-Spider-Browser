using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

internal sealed partial class BeetleMissile(Beetle owner, Missile what, Vector3 from, Vector3 way, IMark? mark, Vector3? goal = null) : Node3D
{
    private const float Swift = 1.5f, Turns = 3.2f, Lasts = 3f, Wide = 0.25f;
    private Vector3 _way = way.Normalized();
    private float _speed = Swift * what.Speed, _age;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = from;
        if (owner.Effects?.Trailed() is { } trail) AddChild(trail);
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        _speed += 3f * what.Thrust * dt;
        if (_age > what.SteerAfter && mark is { Around: true, Alive: true } && (mark.Place - GlobalPosition).Normalized() is var toward && !toward.IsZeroApprox())
        {
            float angle = _way.AngleTo(toward), most = (Turns + 6f * _age) * dt;
            _way = angle <= most || angle < 1e-3f ? toward : _way.Slerp(toward, most / angle).Normalized();
        }
        var next = GlobalPosition + _way * (_speed * dt);
        if (goal is { } there)
        {
            if (_age > Lasts || GlobalPosition.DistanceTo(there) <= _speed * dt + 0.3f)
            {
                QueueFree();
                return;
            }
            GlobalPosition = next;
            Basis = Basis.LookingAt(_way, MathF.Abs(_way.Y) > 0.98f ? Vector3.Right : Vector3.Up);
            return;
        }
        var met = owner.Meets(GlobalPosition, next + _way * 0.2f, Wide);
        if (met != null || _age > Lasts)
        {
            owner.Explodes((met ?? next) - _way * 0.2f, Beetle.MissileWide, Beetle.MissileHarm, "beetle_boom");
            QueueFree();
            return;
        }
        GlobalPosition = next;
        Basis = Basis.LookingAt(_way, MathF.Abs(_way.Y) > 0.98f ? Vector3.Right : Vector3.Up);
    }
}

internal sealed partial class BeetleDevice(Beetle owner, Missile what, Vector3 from, Vector3 speed, bool smokes) : Node3D
{
    private const float Lasts = 14f, Arms = 0.35f, Often = 0.08f, Chokes = 1.1f, Cloud = 6.5f, Rests = 1.5f, SmokeFuse = 0.7f;
    private Vector3 _speed = speed;
    private Node3D? _shell;
    private float _age, _look, _still, _smoked = -1f, _choke;
    public bool Lies => _still > 0f;
    internal bool Smokes => smokes;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = from;
        if ((_shell = owner.Effects?.Thrown()) != null) AddChild(_shell);
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree())
        {
            QueueFree();
            return;
        }
        if (_smoked >= 0f)
        {
            Smoulders(dt);
            return;
        }
        if (_still <= 0f) Flies(dt);
        else _still += dt;
        if (owner.Distant)
        {
            if (_age > (smokes ? SmokeFuse + 1f : Lasts + 1f)) QueueFree();
            return;
        }
        if (smokes)
        {
            if (_still > 0f || _age > SmokeFuse) Bursts();
            return;
        }
        if (_age < Arms || (_look -= dt) > 0f) return;
        _look = Often;
        if (_age > Lasts || owner.Detects(GlobalPosition, what.Near)) Ends();
    }

    internal void Ends()
    {
        owner.Explodes(GlobalPosition + Vector3.Up * 0.2f, what.Radius, Beetle.MineHarm, "beetle_mine");
        QueueFree();
    }

    private void Flies(float dt)
    {
        _speed += Vector3.Down * (9.8f * what.Weight * dt);
        var next = GlobalPosition + _speed * dt;
        if (!smokes && !owner.Distant && _age > 0.05f && owner.Touches(GlobalPosition, next))
        {
            GlobalPosition = next;
            Ends();
            return;
        }
        if (owner.Bars(GlobalPosition, next + _speed.Normalized() * 0.08f) is { } hit)
        {
            var into = hit.Normal * _speed.Dot(hit.Normal);
            _speed = (_speed - into) * what.Rub - into * what.Bounce;
            GlobalPosition = hit.Position + hit.Normal * 0.08f;
            if (hit.Normal.Y > 0.6f && _speed.Length() < Rests) Settles();
            return;
        }
        GlobalPosition = next;
        _shell?.RotateObjectLocal(Vector3.Right, 11f * dt);
    }

    private void Settles()
    {
        _still = 0.001f;
        if (_shell != null) _shell.Basis = Basis.Identity;
        if (smokes) return;
        if (owner.Effects?.Laid() is { } mine) AddChild(mine);
        if (owner.Effects?.Pulsed() is { } pulse) AddChild(pulse);
    }

    private void Bursts()
    {
        _smoked = 0f;
        _shell?.Hide();
        owner.Flash(BeetleEffects.Smokes, GlobalPosition);
        owner.Sounds?.Play("beetle_smoke", 1f);
    }

    private void Smoulders(float dt)
    {
        _smoked += dt;
        if ((_choke -= dt) <= 0f)
        {
            _choke = Chokes;
            owner.Chokes(GlobalPosition + Vector3.Up, Cloud);
        }
        if (_smoked > BeetleEffects.SmokeLasts - 2f) QueueFree();
    }
}
