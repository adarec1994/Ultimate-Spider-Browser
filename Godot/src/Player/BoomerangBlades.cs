using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

internal abstract partial class Blade : Node3D
{
    private const float Spins = 26f;
    private Node3D? _shape;
    private float _turned = GD.Randf() * MathF.Tau;

    protected void Carves(Boomerang owner)
    {
        TopLevel = true;
        ProcessMode = ProcessModeEnum.Pausable;
        if ((_shape = owner.Effects?.Blade()) is { } shape)
        {
            shape.Scale = Vector3.One * BoomerangEffects.Large;
            AddChild(shape);
        }
        AddChild(new BladeTrail(this));
    }

    protected void Whirls(Vector3 lean, float dt)
    {
        _turned = (_turned + Spins * dt) % MathF.Tau;
        if (_shape != null) _shape.Basis = (new Basis(Quaternion.FromEuler(lean)) * new Basis(Vector3.Up, _turned)).Scaled(Vector3.One * BoomerangEffects.Large);
    }
}

internal sealed partial class ThrownBlade(Boomerang owner, Vector3 from, Vector3 goal, IMark? mark, float side, bool bursts, bool wheels = false, bool ghost = false) : Blade
{
    private const float Swift = 40f, Hastens = 34f, Lasts = 7f, Close = 1.1f, Bows = 0.16f, Furthest = 9f;
    private Vector3 _start = from, _goal = goal, _across;
    private IMark? _mark = mark;
    private float _share, _length, _age, _back, _wait;
    private int _hops;
    private bool _returns, _done;
    internal bool Ghost => ghost;
    internal bool Bursts => bursts;

    public override void _Ready()
    {
        Carves(owner);
        GlobalPosition = from;
        Sets();
        ResetPhysicsInterpolation();
    }

    public override void _ExitTree()
    {
        if (_done || ghost || !IsInstanceValid(owner)) return;
        _done = true;
        owner.Regains(bursts);
    }

    private void Sets()
    {
        var way = _goal - _start;
        _length = MathF.Max(0.5f, way.Length());
        _across = way.Slide(Vector3.Up) is var flat && flat.LengthSquared() > 1e-3f ? flat.Normalized().Cross(Vector3.Up) * side : Vector3.Right * side;
        _share = 0f;
    }

    private void Leaves()
    {
        if (!_done && !ghost && IsInstanceValid(owner)) owner.Regains(bursts);
        _done = true;
        QueueFree();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree() || _age > Lasts)
        {
            Leaves();
            return;
        }
        Whirls(new Vector3(0.12f, 0f, 0.35f * side), dt);
        if (_returns) Homes(dt);
        else Flies(dt);
    }

    private void Flies(float dt)
    {
        if (_mark is { Around: true } mark) _goal = _goal.Lerp(mark.Place + Vector3.Up * 0.15f, 1f - MathF.Exp(-12f * dt));
        _share += Swift * dt / _length;
        float bow = bursts ? 0.5f * Bows : Bows;
        var next = _start.Lerp(_goal, MathF.Min(1f, _share)) + _across * (bow * _length * MathF.Sin(MathF.PI * MathF.Min(1f, _share)));
        var before = GlobalPosition;
        if (owner.Bars(before, next) is { } wall)
        {
            GlobalPosition = wall.Position + wall.Normal * 0.15f;
            if (bursts) Explodes();
            else
            {
                if (!ghost) owner.Clanks(GlobalPosition);
                Turns();
            }
            return;
        }
        GlobalPosition = next;
        if (!ghost)
        {
            int hits = bursts ? owner.Touches(before, next) ? 1 : 0 : owner.Cuts(before, next, false);
            if (hits > 0 && bursts)
            {
                Explodes();
                return;
            }
        }
        if (_share < 1f) return;
        if (bursts)
        {
            Explodes();
            return;
        }
        if (!ghost && wheels && _hops == 0) owner.Clanks(GlobalPosition);
        if (!ghost && _hops < 2 && owner.Another(GlobalPosition, Furthest) is { } other)
        {
            _hops++;
            (_start, _goal, _mark) = (GlobalPosition, other, null);
            Sets();
            return;
        }
        Turns();
    }

    private void Explodes()
    {
        if (!ghost) owner.Bursts(GlobalPosition);
        Leaves();
    }

    private void Turns()
    {
        (_returns, _back, _wait) = (true, 12f, 0f);
        if (!ghost) owner.Anew();
    }

    private void Homes(float dt)
    {
        _wait += dt;
        _back = MathF.Min(Swift * 1.35f + owner.Velocity.Length(), _back + Hastens * 3f * dt);
        var hand = owner.Palm;
        var gap = hand - GlobalPosition;
        float left = gap.Length();
        if (left <= Close + _back * dt)
        {
            if (!ghost) owner.Catches(GlobalPosition);
            Leaves();
            return;
        }
        var way = (gap / left + _across * (0.5f * MathF.Exp(-1.6f * _wait) * MathF.Min(1f, left / 12f))).Normalized();
        var next = GlobalPosition + way * (_back * dt);
        if (!ghost && _wait < 2.5f) owner.Cuts(GlobalPosition, next, true);
        GlobalPosition = next;
    }
}

internal sealed partial class CirclingBlade(Boomerang owner, float from, bool ghost = false) : Blade
{
    internal const float Widest = 10f, Lasts = 1.7f;
    private const float Rounds = 12f;
    private float _age, _angle = from;

    public override void _Ready()
    {
        Carves(owner);
        GlobalPosition = owner.Palm;
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!IsInstanceValid(owner) || !owner.IsInsideTree() || _age >= Lasts)
        {
            if (!ghost && IsInstanceValid(owner)) owner.Rounded();
            QueueFree();
            return;
        }
        float share = _age / Lasts, wide = 1.1f + (Widest - 1.1f) * MathF.Sin(MathF.PI * share);
        _angle += Rounds / MathF.Max(0.55f, wide / 6f) * dt;
        var middle = owner.Heart + Vector3.Up * 0.1f;
        var aside = new Vector3(MathF.Sin(_angle), 0f, MathF.Cos(_angle));
        if (owner.Bars(middle, middle + aside * wide) is { } wall) wide = MathF.Max(0.6f, wall.Position.DistanceTo(middle) - 0.3f);
        var next = middle + aside * wide;
        if (!ghost) owner.Mows(GlobalPosition, next, aside);
        GlobalPosition = next;
        Whirls(new Vector3(0.1f, 0f, 0.1f), dt);
    }
}

internal sealed partial class WardingBlade(Boomerang owner, int which, int many) : Blade
{
    internal const float Wide = 1.35f;
    private float _age;

    public override void _Ready()
    {
        Carves(owner);
        GlobalPosition = owner.Heart;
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
        float angle = owner.Spinning * 11f + which * MathF.Tau / many, wide = Wide * MathF.Min(1f, _age / 0.18f);
        GlobalPosition = owner.Heart + new Vector3(MathF.Sin(angle) * wide, 0.15f + 0.35f * MathF.Sin(angle + which), MathF.Cos(angle) * wide);
        Whirls(new Vector3(0.2f * MathF.Sin(angle), 0f, 0.2f), dt);
    }
}
