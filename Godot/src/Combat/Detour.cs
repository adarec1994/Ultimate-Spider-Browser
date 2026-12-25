using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal readonly record struct Hurdle(Vector3 Centre, float Top, Vector3 Speed, Vector3 Heading)
{
    public (Vector3 A, Vector3 A2, Vector3 B, Vector3 B2)? Box { get; init; }
    public float Girth { get; init; } = Detour.Slim;
    public bool Fixed { get; init; }
    public bool Breaks { get; init; }
}

internal sealed class Detour
{
    internal const float Slim = 0.5f;
    private const float Tiny = 1e-4f, Around = 3f, Ahead = 1f;
    private const int Often = 10;
    private readonly List<Hurdle> _near = [];
    private int _wait;
    private float _torn, _side = 1f;

    public bool Turned { get; private set; }
    public bool Taken { get; private set; }

    public void Look(Brawler me, IBrawlWorld world)
    {
        if (--_wait > 0) return;
        _wait = Often;
        _near.Clear();
        if (me.Strides.LengthSquared() < Tiny) return;
        world.Near(me, me.Position + Ahead * me.Strides.Normalized(), Around, _near);
        _near.RemoveAll(it => it.Top - (me.Position.Y - me.Stature) <= 0.4f * me.Stature || me.Reckless && it.Breaks);
    }

    public Vector3 Steer(Brawler me, Vector3 way, Vector3 goal, bool last, float near, float dt)
    {
        const float Back = 0.4f, Patience = 0.8f;
        (Turned, Taken) = (false, false);
        if (way.IsZeroApprox() || _near.Count == 0) return way;
        var here = me.Position;
        var force = Push(me, here, way, way, goal, last, near, null);
        if (force.LengthSquared() <= Tiny) return way;
        var first = (force + way).Normalized();
        dt = Math.Clamp(dt, 1f / 30f, 1f / 15f);
        var there = here + first * me.Strides.Length() * dt;
        var on = goal - there;
        on = on.LengthSquared() >= Tiny ? on.Normalized() : me.Forward;
        force = Push(me, there, on, way, goal, last, near, dt);
        if (force.LengthSquared() <= Tiny || (force + on).Normalized().Dot(first) >= Back)
        {
            Turned = true;
            _torn = 0f;
            return first;
        }
        if ((_torn += dt) <= Patience) return way;
        if (_torn > 2f * Patience) (_torn, _side) = (_torn - Patience, -_side);
        Turned = true;
        return _side * way.Cross(Vector3.Up);
    }

    public Vector3? Out(Vector3 at)
    {
        const float Clear = 0.05f;
        foreach (var it in _near)
        {
            if (it.Box is not var (a, a2, b, b2)) continue;
            (a, b) = (0.5f * (a - a2), 0.5f * (b - b2));
            float wide = a.Length(), deep = b.Length();
            if (wide < Tiny || deep < Tiny) continue;
            float x = (at - it.Centre).Dot(a) / wide, z = (at - it.Centre).Dot(b) / deep;
            if (MathF.Abs(x) >= wide || MathF.Abs(z) >= deep) continue;
            return wide - MathF.Abs(x) < deep - MathF.Abs(z) ? (x < 0f ? -a : a) / wide * (wide - MathF.Abs(x) + Clear) : (z < 0f ? -b : b) / deep * (deep - MathF.Abs(z) + Clear);
        }
        return null;
    }

    public Vector3 Clear(Brawler me, Vector3 goal, float room)
    {
        const float Far = 4f;
        foreach (var it in _near)
        {
            if (it.Fixed) continue;
            var off = (goal - it.Centre) with { Y = 0f };
            float distance = off.Length();
            if (distance is >= Far or <= Tiny) continue;
            float left = distance - (Reach(me, it, off / distance) - me.Girth - (it.Box != null ? 0.5f : 0f));
            if (left < room) return goal + off / distance * (room - left);
        }
        return goal;
    }

    private Vector3 Push(Brawler me, Vector3 at, Vector3 way, Vector3 first, Vector3 goal, bool last, float near, float? soon)
    {
        Vector3 all = Vector3.Zero, drift = Vector3.Zero;
        float hinders = 0f;
        bool left = false, right = false;
        foreach (var it in _near)
        {
            var place = (it.Centre + it.Speed * (soon ?? 0f)) with { Y = at.Y };
            var push = Force(me, it, place, way);
            if (push.LengthSquared() > 0f)
            {
                float deep = Depth(me, it, goal, near);
                if (deep > 0f)
                {
                    Taken |= soon == null;
                    if (last) push = Vector3.Zero;
                }
                if (push.LengthSquared() > Tiny)
                {
                    if (first.Z * (place.X - at.X) - first.X * (place.Z - at.Z) <= 0f) right = true;
                    else left = true;
                    if (deep < Tiny && Bars(it, at, place, way, push) is > 0f and var much)
                    {
                        hinders = MathF.Max(hinders, much);
                        drift += it.Speed;
                    }
                }
            }
            all += push;
        }
        return hinders > 0f && (soon != null || all.LengthSquared() > Tiny) ? all + hinders * Aside(first, all, drift, left && right) : all;
    }

    private static Vector3 Force(Brawler me, in Hurdle it, Vector3 place, Vector3 way)
    {
        const float Felt = 5f, Straight = 0.9848f, Strength = 0.22f, Most = 0.8f;
        var off = me.Position - place;
        float distance = off.Length();
        if (distance < Tiny) return Vector3.Zero;
        off /= distance;
        float gap = MathF.Max(Tiny, distance - Reach(me, it, off));
        if (gap > Felt) return Vector3.Zero;
        if (-off.Dot(way) > Straight) gap *= 0.5f;
        if (!it.Fixed && it.Heading.LengthSquared() > 0.25f && it.Heading.Dot(off) > Straight) gap *= 0.5f;
        return off * MathF.Min(Most, (1f / gap - 1f / Felt) * Strength);
    }

    private static float Reach(Brawler me, in Hurdle it, Vector3 way)
    {
        if (it.Box is not var (a, a2, b, b2)) return me.Girth + it.Girth;
        float side = MathF.Min(Side(a, a2), Side(b, b2));
        return me.Girth + side + (it.Fixed ? 0.5f * Math.Clamp((side - 1f) / 0.5f, 0f, 1f) : 0.5f);

        float Side(Vector3 one, Vector3 other) => way.Dot(one) is > 0f and var along ? one.LengthSquared() / along
            : way.Dot(other) is > 0f and var back ? other.LengthSquared() / back : 999999f;
    }

    private static float Depth(Brawler me, in Hurdle it, Vector3 goal, float near)
    {
        const float Behind = 0.34f;
        var off = (goal - it.Centre) with { Y = 0f };
        float distance = off.Length();
        off = distance > Tiny ? off / distance : ((me.Position - it.Centre) with { Y = 0f }).Normalized();
        float deep = Reach(me, it, off) - distance;
        if (deep > 0f) return deep;
        return deep <= -near || (me.Position - goal).Normalized().Dot(off) <= Behind ? 0f : deep + near;
    }

    private static float Bars(in Hurdle it, Vector3 at, Vector3 place, Vector3 way, Vector3 push)
    {
        const float Head = -0.866f;
        float force = push.LengthSquared();
        if (it.Box is not var (a, a2, b, b2)) return push.Normalized().Dot(way) < Head ? MathF.Sqrt(force) : 0f;
        if (way.Dot(push) >= 0f) return 0f;
        bool left = false, right = false;
        foreach (var corner in (ReadOnlySpan<Vector3>)[a + b, a + b2, a2 + b, a2 + b2])
        {
            var to = place + corner - at;
            if (to.X * way.Z - to.Z * way.X <= 0f) right = true;
            else left = true;
        }
        return !left || !right ? 0f : force >= 0.25f ? MathF.Sqrt(force) : MathF.Sqrt(1f - force);
    }

    private static Vector3 Aside(Vector3 way, Vector3 push, Vector3 drift, bool between)
    {
        var side = new Vector3(way.Z, 0f, -way.X);
        float moves = drift.LengthSquared();
        if (between && moves <= 0.1f) return side;
        return (moves > 0.25f ? side.Dot(drift) > 0f : side.Dot(push) < 0f) ? -side : side;
    }
}
