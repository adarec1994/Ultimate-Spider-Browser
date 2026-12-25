using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Physics;

internal sealed class Surroundings
{
    private const int Most = 96;
    private readonly record struct Box(Vector3 Centre, Vector3 X, Vector3 Y, Vector3 Z, Vector3 Half, bool Stands);
    private const uint Street = 4u;
    private readonly List<Box> _boxes = [];
    private readonly Godot.Collections.Array<Rid> _boxed = [];
    private readonly SphereShape3D _ball = new();
    private readonly PhysicsShapeQueryParameters3D _query;
    private readonly PhysicsRayQueryParameters3D _ray = new();
    private readonly PhysicsDirectSpaceState3D _space;
    private bool _others;
    public Rid Ignored { get; init; }

    public Surroundings(PhysicsDirectSpaceState3D space, uint mask = BoxWorld.Solid | Street)
    {
        _space = space;
        _query = new PhysicsShapeQueryParameters3D { Shape = _ball, CollisionMask = mask };
        _ray.CollisionMask = mask;
    }

    public void Gather(Vector3 centre, float radius)
    {
        _boxes.Clear();
        _boxed.Clear();
        _others = false;
        _ball.Radius = radius;
        _query.Transform = new Transform3D(Basis.Identity, GameSpace.ToGodot(centre));
        _query.Exclude = _boxed;
        var seen = new HashSet<Rid>();
        foreach (var hit in _space.IntersectShape(_query, Most))
        {
            using (hit)
            {
                if (hit["collider"].AsGodotObject() is CharacterBody3D) continue;
                var body = hit["rid"].AsRid();
                if (body == Ignored) continue;
                int index = hit["shape"].AsInt32();
                var shape = PhysicsServer3D.BodyGetShape(body, index);
                if (PhysicsServer3D.ShapeGetType(shape) != PhysicsServer3D.ShapeType.Box)
                {
                    _others = true;
                    continue;
                }
                if (seen.Add(body)) _boxed.Add(body);
                var pose = PhysicsServer3D.BodyGetState(body, PhysicsServer3D.BodyState.Transform).AsTransform3D() * PhysicsServer3D.BodyGetShapeTransform(body, index);
                var half = PhysicsServer3D.ShapeGetData(shape).AsVector3() * pose.Basis.Scale;
                var axes = pose.Basis.Orthonormalized();
                _boxes.Add(new(GameSpace.ToGodot(pose.Origin), GameSpace.ToGodot(axes.X), GameSpace.ToGodot(axes.Y), GameSpace.ToGodot(axes.Z), half,
                    (PhysicsServer3D.BodyGetCollisionLayer(body) & Street) != 0));
            }
        }
        _query.Exclude = _boxed;
        _ray.Exclude = _boxed;
    }

    public bool PushOut(ref Vector3 at, float radius)
    {
        var from = at;
        bool moved = PushOut(ref at, radius, true);
        if (moved && Cross(from, at, true) is { } wall) at = wall.Point + wall.Normal * radius;
        return PushOut(ref at, radius, false) | moved | PushOutOfOthers(ref at, radius);
    }

    private bool PushOut(ref Vector3 at, float radius, bool stands)
    {
        bool moved = false;
        foreach (var box in _boxes)
        {
            if (box.Stands != stands) continue;
            var way = at - box.Centre;
            var local = new Vector3(way.Dot(box.X), way.Dot(box.Y), way.Dot(box.Z));
            var near = local.Clamp(-box.Half, box.Half);
            float distance = near.DistanceSquaredTo(local);
            if (distance > radius * radius) continue;
            var up = stands ? new Vector3(box.X.Y, box.Y.Y, box.Z.Y) : Vector3.Zero;
            Vector3 normal;
            if (distance > 0f)
            {
                normal = (local - near) / MathF.Sqrt(distance);
                if (normal.Dot(up) < -0.5f) continue;
            }
            else
            {
                normal = Vector3.Zero;
                int side = 0;
                float turn = 1f, least = float.MaxValue;
                for (int i = 0; i < 3; ++i)
                {
                    float sign = local[i] < 0f ? -1f : 1f;
                    if (sign * up[i] < -0.5f) sign = -sign;
                    float depth = box.Half[i] - sign * local[i];
                    if (depth < least) (side, turn, least) = (i, sign, depth);
                }
                normal[side] = turn;
                near[side] = turn * box.Half[side];
            }
            near += normal * radius;
            at = box.Centre + box.X * near.X + box.Y * near.Y + box.Z * near.Z;
            moved = true;
        }
        return moved;
    }

    private bool PushOutOfOthers(ref Vector3 at, float radius)
    {
        if (!_others) return false;
        bool moved = false;
        _ball.Radius = radius;
        for (int i = 0; i < 4; ++i)
        {
            _query.Transform = new Transform3D(Basis.Identity, GameSpace.ToGodot(at));
            using var rest = _space.GetRestInfo(_query);
            if (rest.Count == 0) break;
            var point = GameSpace.ToGodot(rest["point"].AsVector3());
            var normal = GameSpace.ToGodot(rest["normal"].AsVector3());
            float deep = radius - (at - point).Dot(normal);
            if (deep <= 1e-4f) break;
            at += normal * deep;
            moved = true;
        }
        return moved;
    }

    public (Vector3 Point, Vector3 Normal)? Cross(Vector3 from, Vector3 to, bool city = false)
    {
        var way = to - from;
        float first = float.MaxValue;
        var normal = Vector3.Zero;
        foreach (var box in _boxes)
        {
            if (city && box.Stands) continue;
            var start = from - box.Centre;
            float enter = -1f, leave = 1f;
            int side = -1;
            for (int i = 0; i < 3; ++i)
            {
                var axis = i == 0 ? box.X : i == 1 ? box.Y : box.Z;
                float at = start.Dot(axis), step = way.Dot(axis);
                if (MathF.Abs(step) < 1e-9f)
                {
                    if (MathF.Abs(at) > box.Half[i]) leave = -2f;
                    continue;
                }
                float near = (-MathF.CopySign(box.Half[i], step) - at) / step, far = (MathF.CopySign(box.Half[i], step) - at) / step;
                if (near > enter) (enter, side) = (near, i);
                leave = MathF.Min(leave, far);
            }
            if (side < 0 || enter < 0f || enter > leave || enter >= first) continue;
            first = enter;
            var face = side == 0 ? box.X : side == 1 ? box.Y : box.Z;
            normal = way.Dot(face) > 0f ? -face : face;
        }
        if (_others)
        {
            (_ray.From, _ray.To) = (GameSpace.ToGodot(from), GameSpace.ToGodot(to));
            using var hit = _space.IntersectRay(_ray);
            if (hit.Count > 0)
            {
                var point = GameSpace.ToGodot(hit["position"].AsVector3());
                float share = from.DistanceTo(point) / MathF.Max(way.Length(), 1e-6f);
                if (share < first) return (point, GameSpace.ToGodot(hit["normal"].AsVector3()));
            }
        }
        return first <= 1f ? (from + way * first, normal) : null;
    }
}
