using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const uint Bulky = BoxWorld.Solid | BoxWorld.Fixture | BoxWorld.Made, Breakable = 8;
    private readonly BoxShape3D _reach = new();
    private PhysicsShapeQueryParameters3D? _about;
    private readonly Dictionary<ulong, Aabb> _hulls = [];

    private readonly Godot.Collections.Array<Rid> _own = [];

    (Vector3 Point, Vector3 Normal)? IBrawlWorld.Barred(Brawler who, Vector3 from, Vector3 to)
    {
        const float Big = 1.5f;
        if (!_city.BuildCollision) return null;
        uint mask = _ray.CollisionMask;
        var through = _ray.Exclude;
        _ray.CollisionMask = who.Stature < Big ? Bulky : BoxWorld.Solid | BoxWorld.Made;
        if (who.Mind?.Carried is Ride ride)
        {
            _own.Clear();
            _own.AddRange(through);
            _own.Add(ride.View.GetRid());
            _ray.Exclude = _own;
        }
        (_ray.From, _ray.To) = (GameSpace.ToGodot(from), GameSpace.ToGodot(to));
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        (_ray.CollisionMask, _ray.Exclude) = (mask, through);
        return hit.Count == 0 ? null : (GameSpace.ToGodot(hit["position"].AsVector3()), GameSpace.ToGodot(hit["normal"].AsVector3()));
    }

    void IBrawlWorld.Near(Brawler who, Vector3 centre, float radius, List<Hurdle> into)
    {
        var me = Whose(who);
        foreach (var other in _people)
        {
            if (!other.Active || other == me || other.InsideCar || other.Hidden || other.Fight.Falling != null || other.Fight.Team == who.Team ||
                me?.Ignores.Contains(other) == true || !Close(other.Position)) continue;
            into.Add(new(other.Position, other.Position.Y, other.Fight.Speed, other.Fight.Speed) { Girth = other.Fight.Girth });
        }
        if (_hero is { } hero && _city.ActiveHero is { Mounted: false, Limp: false } player && who.Team != HeroTeam && me?.Ignores.Contains(CarPerson.Hero) != true && Close(hero))
            into.Add(new(hero, hero.Y, GameSpace.ToGodot(player.Velocity), GameSpace.ToGodot(player.Velocity)) { Girth = player.Slimness });
        foreach (var walker in _walkers)
            if (walker is { Active: true, Mood: not (Mood.Down or Mood.Fed) } && Close(walker.Position))
                into.Add(new(walker.Position, walker.Position.Y, walker.Forward * walker.Speed, walker.Forward * walker.Speed));
        if (!_city.BuildCollision) return;
        _reach.Size = 2f * radius * Vector3.One;
        _about ??= new PhysicsShapeQueryParameters3D { Shape = _reach, CollisionMask = Bulky };
        _about.Transform = new(Basis.Identity, GameSpace.ToGodot(centre));
        _about.Exclude = me?.Through ?? [];
        foreach (var found in GetWorld3D().DirectSpaceState.IntersectShape(_about, 48))
            using (found)
                if (found["collider"].AsGodotObject() is PhysicsBody3D body and not CharacterBody3D && Hull(body, found["shape"].AsInt32()) is var (pose, half, built) &&
                    !(who.Mind?.Carried is Ride held && held.View == body)) into.Add(Boxed(body, pose, half, built));

        bool Close(Vector3 at) => MathF.Abs(at.X - centre.X) < radius + Detour.Slim && MathF.Abs(at.Z - centre.Z) < radius + Detour.Slim && MathF.Abs(at.Y - centre.Y) < radius + 1f;
    }

    private (Transform3D Pose, Vector3 Half, bool Built)? Hull(PhysicsBody3D body, int index)
    {
        const float Street = 30f;
        var rid = body.GetRid();
        var shape = PhysicsServer3D.BodyGetShape(rid, index);
        var pose = body.GlobalTransform * PhysicsServer3D.BodyGetShapeTransform(rid, index);
        if (PhysicsServer3D.ShapeGetType(shape) == PhysicsServer3D.ShapeType.Box)
            return (pose, PhysicsServer3D.ShapeGetData(shape).AsVector3(), _city.Boxes?.Built(body) == true);
        if (body.ShapeOwnerGetShape(body.ShapeFindOwner(index), 0) is not { } mesh) return null;
        if (!_hulls.TryGetValue(mesh.GetInstanceId(), out var box))
        {
            var points = mesh switch { ConcavePolygonShape3D faces => faces.GetFaces(), ConvexPolygonShape3D solid => solid.Points, _ => [] };
            box = points.Length == 0 ? default : points.Aggregate(new Aabb(points[0], Vector3.Zero), (b, p) => b.Expand(p));
            _hulls[mesh.GetInstanceId()] = box;
        }
        return box.Size.IsZeroApprox() || MathF.Max(box.Size.X, box.Size.Z) > Street ? null : (pose * new Transform3D(Basis.Identity, box.GetCenter()), 0.5f * box.Size, false);
    }

    private Hurdle Boxed(PhysicsBody3D body, Transform3D pose, Vector3 half, bool built)
    {
        var axes = new[] { GameSpace.ToGodot(pose.Basis.X * half.X), GameSpace.ToGodot(pose.Basis.Y * half.Y), GameSpace.ToGodot(pose.Basis.Z * half.Z) };
        int up = Array.IndexOf(axes, axes.MaxBy(a => MathF.Abs(a.Normalized().Y)));
        Vector3 a = axes[(up + 1) % 3] with { Y = 0f }, b = axes[(up + 2) % 3] with { Y = 0f }, centre = GameSpace.ToGodot(pose.Origin);
        var off = built ? Vector3.Zero : (centre - GameSpace.ToGodot(body.GlobalPosition)) with { Y = 0f };
        var speed = body is CarView view && _cars.Find(c => c.View == view) is { } ride ? ride.Car.Forward * ride.Car.Speed : Vector3.Zero;
        var ahead = body is CarView ? speed : GameSpace.ToGodot(body.GlobalBasis.Z).Normalized();
        return new(centre, centre.Y + axes.Max(x => MathF.Abs(x.Y)), speed, ahead)
        {
            Box = (off + a, off - a, off + b, off - b), Fixed = built, Breaks = body is CarView || (body.CollisionLayer & Breakable) != 0
        };
    }
}
