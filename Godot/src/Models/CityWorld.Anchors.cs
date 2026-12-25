using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    public Vector3[] WebSurfaces(Vector3 origin, Vector3 target, uint mask)
    {
        float radius = Math.Min(origin.DistanceTo(target), 25f);
        using var sphere = new SphereShape3D { Radius = radius };
        using var query = new PhysicsShapeQueryParameters3D
        {
            Transform = new Transform3D(Basis.Identity, target),
            Shape = sphere, CollisionMask = mask
        };
        var results = GetWorld3D().DirectSpaceState.IntersectShape(query, 128);
        var seen = new HashSet<ulong>();
        var points = new Dictionary<(Vector3I, Vector3I), (float Score, Vector3 Point, Vector3 Normal)>();
        var direction = (target - origin).Normalized();
        foreach (var hit in results)
        {
            if (hit["collider"].AsGodotObject() is not StaticBody3D body || !seen.Add(body.GetInstanceId()))
                continue;
            foreach (var child in body.GetChildren())
            {
                if (child is not CollisionShape3D { Disabled: false, Shape: ConcavePolygonShape3D mesh } shape)
                    continue;
                var xform = shape.GlobalTransform;
                var local = xform.AffineInverse() * target;
                var scale = xform.Basis.Scale.Abs();
                float bound = radius / Math.Max(0.001f, Math.Min(scale.X, Math.Min(scale.Y, scale.Z)));
                var lo = local - Vector3.One * bound;
                var hi = local + Vector3.One * bound;
                var corners = mesh.GetFaces();
                for (int i = 0; i + 2 < corners.Length; i += 3)
                {
                    var a = corners[i];
                    var b = corners[i + 1];
                    var c = corners[i + 2];
                    var min = a.Min(b).Min(c);
                    var max = a.Max(b).Max(c);
                    if (min.X > hi.X || min.Y > hi.Y || min.Z > hi.Z ||
                        max.X < lo.X || max.Y < lo.Y || max.Z < lo.Z) continue;
                    a = xform * a;
                    b = xform * b;
                    c = xform * c;
                    var normal = (b - a).Cross(c - a);
                    if (normal.LengthSquared() < 1e-8f) continue;
                    normal = normal.Normalized();
                    var point = ClosestOnFace(target, a, b, c, normal);
                    var delta = point - target;
                    float distance = delta.LengthSquared();
                    if (distance > radius * radius) continue;
                    if (normal.Dot(origin - point) < 0f) normal = -normal;
                    float score = distance * (2f - direction.Dot(delta.Normalized()));
                    var cell = ((Vector3I)(point * 4f).Round(), (Vector3I)(normal * 4f).Round());
                    if (!points.TryGetValue(cell, out var old) || score < old.Score)
                        points[cell] = (score, point, normal);
                }
            }
        }
        var faces = new List<(Vector3 Point, Vector3 Normal)>();
        Boxes?.Faces(target, radius, origin, origin.Y + 5f, faces);
        foreach (var (point, normal) in faces)
        {
            var delta = point - target;
            float score = delta.LengthSquared() * (2f - direction.Dot(delta.Normalized()));
            var cell = ((Vector3I)(point * 4f).Round(), (Vector3I)(normal * 4f).Round());
            if (!points.TryGetValue(cell, out var old) || score < old.Score) points[cell] = (score, point, normal);
        }
        var ranked = new List<(float Score, Vector3 Point, Vector3 Normal)>(points.Values);
        ranked.Sort((a, b) => a.Score.CompareTo(b.Score));
        var pairs = new Vector3[2 * Math.Min(100, ranked.Count)];
        for (int i = 0; i < pairs.Length / 2; ++i)
        {
            pairs[2 * i] = ranked[i].Point;
            pairs[2 * i + 1] = ranked[i].Normal;
        }
        return pairs;
    }

    private static Vector3 ClosestOnFace(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
    {
        var q = p - normal * normal.Dot(p - a);
        if ((b - a).Cross(q - a).Dot(normal) >= 0f &&
            (c - b).Cross(q - b).Dot(normal) >= 0f &&
            (a - c).Cross(q - c).Dot(normal) >= 0f)
            return q;
        static Vector3 Edge(Vector3 p, Vector3 v, Vector3 e) =>
            v + e * Math.Clamp((p - v).Dot(e) / e.LengthSquared(), 0f, 1f);
        var ab = Edge(q, a, b - a);
        var bc = Edge(q, b, c - b);
        var ca = Edge(q, c, a - c);
        var closest = q.DistanceSquaredTo(ab) < q.DistanceSquaredTo(bc) ? ab : bc;
        return q.DistanceSquaredTo(closest) < q.DistanceSquaredTo(ca) ? closest : ca;
    }
}
