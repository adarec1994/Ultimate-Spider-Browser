using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const int MostDecals = 30;
    private readonly List<(StoryEntity Mark, float Size, float Life)> _decals = [];

    private void AddDecals() => _library.Add("create_decal(str,vector3d,num,vector3d)", c =>
    {
        string name = c.Text();
        var at = c.Point();
        float time = c.Number();
        Mark(c.Thread.Instance.Module, name, at, time, c.Point());
    });

    private void Mark(ScriptModule owner, string name, Vector3 at, float time, Vector3 along)
    {
        if (Surface(at, 0.5f) is not var (point, normal)) return;
        uint hash = GameAssets.Hash(name);
        if (_assets.Find(Inside(Home(owner, hash)), 21, hash) is not { } mesh) return;
        var body = _assets.Build(mesh, out var bounds);
        var basis = Lying(normal, along);
        float size = Enumerable.Range(0, 8).Max(i => bounds.GetEndpoint(i).Length());
        _decals.RemoveAll(d => !d.Mark.Valid);
        bool fits = _decals.All(d => d.Mark.Place.DistanceTo(point) > size);
        for (int i = 0; fits && i < 4; ++i)
        {
            var corner = point + basis.X * ((i & 1) == 0 ? size : -size) + basis.Z * ((i & 2) == 0 ? size : -size);
            fits = Hit(corner + normal * 0.1f, corner - normal * 0.1f) != null;
        }
        if (!fits)
        {
            body.Free();
            return;
        }
        if (_decals.Count >= MostDecals)
        {
            var oldest = _decals.MinBy(d => d.Mark.Until ?? double.MaxValue);
            oldest.Mark.Destroy();
            _decals.Remove(oldest);
        }
        _things.AddChild(body);
        var made = new StoryEntity { Name = $"{name}_{++_count}", File = name, Body = body, Until = time < 0f ? null : _now + time, Spec = (NameOf(HomeOf(mesh) ?? Pack(Arena)!), "decal:" + name) };
        made.Pose = new Transform3D(basis, point + normal * 0.01f);
        _entities.Add(made);
        _decals.Add((made, size, time));
    }

    private void AgeDecals()
    {
        foreach (var (mark, _, life) in _decals)
        {
            if (life <= 0f || mark is not { Valid: true, Until: { } until }) continue;
            float spent = 1f - Math.Clamp((float)(until - _now) / life, 0f, 1f), alpha = 1f - spent * spent * spent * spent;
            if (MathF.Abs(alpha - mark.Alpha) > 0.004f) mark.Paint(null, alpha);
        }
    }

    private static Basis Lying(Vector3 normal, Vector3 along)
    {
        var back = -along.Slide(normal);
        if (back.LengthSquared() < 1e-4f) back = (MathF.Abs(normal.Z) > 0.99f ? Vector3.Up : Vector3.Back).Slide(normal);
        back = back.Normalized();
        return new Basis(normal.Cross(back), normal, back);
    }

    private (Vector3 Point, Vector3 Normal)? Surface(Vector3 at, float reach)
    {
        (Vector3 Point, Vector3 Normal)? best = null;
        foreach (var way in new[] { Vector3.Down, Vector3.Up, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
            if (Hit(at - way * 0.25f, at + way * reach) is { } hit && (best == null || hit.Point.DistanceTo(at) < best.Value.Point.DistanceTo(at) - 0.01f)) best = hit;
        return best;
    }
}
