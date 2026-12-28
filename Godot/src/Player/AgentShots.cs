using Godot;
using SpiderBrowser.Combat;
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

internal sealed partial class Grenade(AgentVenom? owner, Vector3 from, Vector3 speed, float harm) : Node3D
{
    private const float Weight = 15f, Swift = 31f, Lasts = 5f, Radius = 4.2f, Size = 0.13f;
    private static Mesh? s_shape;
    private BulletLine _line = null!;
    private float _age;

    internal static Vector3 Cast(Vector3 from, Vector3 to)
    {
        var gap = to - from;
        float time = MathF.Max(0.12f, gap.Length() / Swift);
        return gap / time + Vector3.Up * (0.5f * Weight * time);
    }

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = from;
        s_shape ??= EvoDrop.Blob(Size, new Color(0.13f, 0.12f, 0.2f), new Color(0.3f, 0.27f, 0.46f), new Color(0.75f, 0.35f, 1f));
        AddChild(new MeshInstance3D { Mesh = s_shape, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(_line = new BulletLine(new Streak(new Color(0.75f, 0.35f, 1f, 0.8f), 0.13f, 0f, 1f, 0f, 1.6f), null));
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        var next = GlobalPosition + speed * dt;
        speed += Vector3.Down * (Weight * dt);
        if (owner != null && (!IsInstanceValid(owner) || !owner.IsInsideTree()))
        {
            QueueFree();
            return;
        }
        var met = owner?.Meets(GlobalPosition, next + speed.Normalized() * 0.1f, 0.12f);
        if (met != null || _age > Lasts)
        {
            owner?.Bursts(met ?? next, Radius, harm, AgentEffects.Booms);
            QueueFree();
            return;
        }
        if (owner == null && _age > 0.25f)
        {
            using var query = PhysicsRayQueryParameters3D.Create(GlobalPosition, next);
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count > 0) QueueFree();
        }
        GlobalPosition = next;
        RotateObjectLocal(Vector3.Right, 14f * dt);
        var tail = next - speed.Normalized() * MathF.Min(1.6f, _age * 20f);
        _line.Draw(tail, next, next);
    }
}

internal sealed partial class Bolt(AgentVenom? owner, Vector3 from, Vector3 way, IMark? mark, float full, float harm, Vector3? end = null) : Node3D
{
    private const float Swift = 62f, Turns = 7.5f, Reach = 95f;
    private static Mesh? s_shape;
    private MeshInstance3D _ball = null!;
    private BulletLine _line = null!;
    private float _gone, _age;
    private Vector3 _way = way;

    internal static MeshInstance3D Ball()
    {
        s_shape ??= EvoDrop.Blob(0.25f, new Color(0.1f, 0.55f, 0.95f), new Color(0.38f, 0.88f, 1f), new Color(0.92f, 1f, 1f));
        return new MeshInstance3D { Mesh = s_shape, Visible = false, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off };
    }

    public override void _Ready()
    {
        TopLevel = true;
        GlobalPosition = from;
        AddChild(_ball = Ball());
        (_ball.TopLevel, _ball.Visible) = (false, true);
        AddChild(_line = new BulletLine(new Streak(new Color(0.36f, 0.86f, 1f, 0.9f), 0.2f + 0.3f * full, 0f, 1f, 0f, 1f), null));
        ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (owner != null && (!IsInstanceValid(owner) || !owner.IsInsideTree()) || _gone > Reach || end is { } stop && _gone >= from.DistanceTo(stop))
        {
            QueueFree();
            return;
        }
        if (mark is { Around: true, Alive: true } && (mark.Place + Vector3.Up * 0.15f - GlobalPosition).Normalized() is var toward && toward.Dot(_way) > -0.2f)
            _way = _way.Lerp(toward, 1f - MathF.Exp(-(Turns + 30f * _age) * dt)).Normalized();
        var next = GlobalPosition + _way * (Swift * dt);
        _gone += Swift * dt;
        if (owner?.Meets(GlobalPosition, next + _way * 0.15f, 0.12f + 0.25f * full) is { } met)
        {
            owner.Bites(GlobalPosition, met + _way * 0.4f, 0.3f + 0.2f * full, harm);
            owner.Bursts(met, 0.8f + 2.2f * full, 0.5f * harm * full, AgentEffects.Zaps);
            QueueFree();
            return;
        }
        GlobalPosition = next;
        _ball.Scale = Vector3.One * ((0.35f + 0.75f * full) * (1f + 0.12f * MathF.Sin(_age * 50f)));
        _ball.Rotation = new Vector3(_age * 13f, _age * 9f, 0f);
        _line.Draw(next - _way * MathF.Min(1f + 3f * full, _gone), next, next);
    }
}

internal sealed partial class Pop(Vector3 at) : Node3D
{
    private const float Lasts = 0.2f;
    private MeshInstance3D _ball = null!;
    private float _age;

    public override void _Ready()
    {
        AddChild(_ball = Bolt.Ball());
        (_ball.Visible, _ball.GlobalPosition) = (true, at);
    }

    public override void _Process(double delta)
    {
        if ((_age += (float)delta) >= Lasts)
        {
            QueueFree();
            return;
        }
        float share = _age / Lasts;
        _ball.Scale = Vector3.One * MathF.Max(0.01f, 5.5f * MathF.Sin(MathF.Pow(share, 0.6f) * MathF.PI));
    }
}
