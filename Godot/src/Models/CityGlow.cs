using Godot;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class CityGlow : Node3D
{
    internal const int Cone = 256, Shines = 512;
    private const int MostCars = 48;
    private const float Hanging = 0.05f;
    private static readonly StringName Told = "usm_glow";
    private static readonly string[] Bright = ["win", "sgn", "sign", "neon", "lits", "light", "bulb", "lit", "christmas", "generic_white", "fx_grad", "lamp d", "trffc", "marq"];
    private static readonly string[] Cones = ["streetlamp_cone", "lamp d glow", "park lamp glow", "generic_white_add", "lightflare"];
    private static readonly Vector3 Sodium = new(1f, 0.70f, 0.38f), Warm = new(1f, 0.80f, 0.54f), Shop = new(1f, 0.88f, 0.70f), Beam = new(1f, 0.93f, 0.80f);
    private static float _told = -1f;

    private readonly record struct Light(Vector3 At, Vector3 Way, float Reach, Vector3 Tint, float Edge, float Inner, float Shaft, float Halo, float Bloom);
    private sealed record Hung(Light Light, Vector3 Foot, WorldIndex.Look? Look);

    private readonly List<Hung> _hung = [];
    private readonly List<(Vector3 At, Vector3 Way, int Axis)> _signals = [];
    private readonly Vector4[] _shown = new Vector4[2];
    private readonly List<(GeometryInstance3D Node, float Girth)> _blocks = [];
    private readonly Dictionary<int, (MultiMesh Many, int At)> _pools = [], _halos = [];
    private MultiMesh? _signs, _beams, _flares;
    private ShaderMaterial? _light, _halo;
    private int _fallen;
    private float _reach;
    private float _level;
    internal int Count => _hung.Count;
    internal int Standing { get; private set; }

    internal static int Marks(string model, string name, int blend)
    {
        name = name.ToLowerInvariant();
        int marks = Array.Exists(Bright, name.Contains) ? Shines : 0;
        return blend is 2 or 3 && Kind(model) != 0 && Array.Exists(Cones, name.Contains) ? marks | Cone : marks;
    }

    private static int Kind(string model)
    {
        if (model.StartsWith("STOR_", StringComparison.OrdinalIgnoreCase) || model.Contains("_STOR_", StringComparison.OrdinalIgnoreCase)) return 2;
        if (model.Contains("GROUND_LAMP", StringComparison.OrdinalIgnoreCase)) return 0;
        return model.Contains("LAMP", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    internal void Hang(string model, WorldBatch batch, List<Transform3D> poses, WorldIndex.Look? look)
    {
        var lights = batch.Shining().SelectMany(s => Of(Kind(model), s)).ToList();
        if (model.StartsWith("SPOTLIGHT", StringComparison.OrdinalIgnoreCase) || model.StartsWith("FLOODLIGHT", StringComparison.OrdinalIgnoreCase))
            lights.Add(new(new(0f, -0.2f, 0f), Vector3.Down, 0f, Warm, 0f, 0f, 0f, 0.55f, 0.55f));
        foreach (var light in lights)
            foreach (var pose in poses)
                _hung.Add(new(light with { At = pose * light.At, Way = (pose.Basis * light.Way).Normalized() }, pose.Origin, look));
    }

    private static IEnumerable<Light> Of(int kind, WorldBatch.Surface surface)
    {
        var lamps = Pieces(surface).Select(piece =>
        {
            float most = piece.Max(i => surface.Colors[i].A), least = piece.Min(i => surface.Colors[i].A);
            var bright = piece.Where(i => surface.Colors[i].A >= most - 0.01f).Select(i => surface.Points[i]).ToArray();
            var dim = piece.Where(i => surface.Colors[i].A <= least + 0.01f).Select(i => surface.Points[i]).ToArray();
            var all = piece.Select(i => surface.Points[i]).ToArray();
            return (All: all, Bright: bright, Dim: dim, Tall: all.Max(p => p.Y) - all.Min(p => p.Y));
        }).ToList();
        if (kind == 2)
        {
            foreach (var (all, bright, dim, tall) in lamps)
            {
                if (tall > 0.3f || bright.Length == 0 || dim.Length == all.Length) continue;
                Vector3 near = Middle(bright), far = Middle(dim), out_ = (far - near).Slide(Vector3.Up);
                float deep = out_.Length();
                if (deep < 0.8f) continue;
                var side = out_.Normalized().Cross(Vector3.Up);
                float wide = all.Max(p => p.Dot(side)) - all.Min(p => p.Dot(side));
                int parts = Math.Clamp(Mathf.RoundToInt(wide / 5f), 1, 4);
                for (int i = 0; i < parts; ++i)
                {
                    var at = near + side * (wide * ((i + 0.5f) / parts - 0.5f)) + Vector3.Up * 1.9f + out_.Normalized() * 0.25f;
                    yield return new(at, (out_.Normalized() + Vector3.Down * 0.55f).Normalized(), 3.2f + deep * 1.5f, Shop * 0.75f, -0.15f, 0.7f, 0f, 0f, 0f);
                }
            }
            yield break;
        }
        var hanging = lamps.Where(l => l.Tall > 3f && l.Bright.Length < l.All.Length && l.Dim.Max(p => (p - l.Dim[0]).Slide(Vector3.Up).Length()) > 2.5f).ToList();
        foreach (var lamp in hanging)
        {
            var top = lamp.Bright.OrderByDescending(p => p.Y).ToArray();
            var bulb = Middle([.. top.Where(p => p.Y > top[0].Y - 0.3f)]);
            float high = bulb.Y - lamp.All.Min(p => p.Y);
            yield return new(bulb, Vector3.Down, high * 2.1f, Sodium * 3f, Hanging, 0.85f, 0.10f, 2.4f, 1.1f);
        }
        if (hanging.Count > 0 || lamps.Count == 0) yield break;
        var points = lamps.SelectMany(l => l.All).ToArray();
        if (points.Max(p => p.Y) - points.Min(p => p.Y) < 0.05f) yield break;
        yield return new(Middle([.. lamps.SelectMany(l => l.Bright)]), Vector3.Down, 8.5f, Warm * 0.8f, -2f, -1.5f, 0.07f, 1.3f, 0.85f);
    }

    private static Vector3 Middle(Vector3[] points)
    {
        var sum = Vector3.Zero;
        foreach (var point in points) sum += point;
        return sum / Math.Max(points.Length, 1);
    }

    private static List<List<int>> Pieces(WorldBatch.Surface surface)
    {
        var owner = new int[surface.Points.Count];
        var first = new Dictionary<Vector3I, int>();
        for (int i = 0; i < owner.Length; ++i)
        {
            var p = surface.Points[i] * 100f;
            var key = new Vector3I(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z));
            owner[i] = first.TryGetValue(key, out int same) ? same : first[key] = i;
        }
        int Root(int i)
        {
            while (owner[i] != i) i = owner[i] = owner[owner[i]];
            return i;
        }
        for (int i = 0; i + 2 < surface.Indices.Count; i += 3)
        {
            int a = Root(surface.Indices[i]);
            owner[Root(surface.Indices[i + 1])] = a;
            owner[Root(surface.Indices[i + 2])] = a;
        }
        return [.. surface.Indices.Distinct().GroupBy(Root).Select(g => g.ToList())];
    }

    internal void Signal(Vector3 at, Vector3 way, int axis) => _signals.Add((at, way, axis));

    private void Build()
    {
        _light = new ShaderMaterial { ResourceName = "LampLight", Shader = GD.Load<Shader>("res://src/World/LampLight.gdshader"), RenderPriority = 1 };
        _halo = new ShaderMaterial { ResourceName = "LampHalo", Shader = GD.Load<Shader>("res://src/World/LampHalo.gdshader"), RenderPriority = 2 };
        var ball = new SphereMesh { Radius = 1.06f, Height = 2.12f, RadialSegments = 12, Rings = 6, Material = _light };
        var card = new QuadMesh { Material = _halo };
        _signs = Many("Signals", card, _signals.Count);
        _beams = Many("Headlights", ball, MostCars);
        _flares = Many("Flares", card, MostCars * 4);
        AddChild(new MeshInstance3D
        {
            Name = "Bloom", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true, CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f),
            Mesh = new QuadMesh { Material = new ShaderMaterial { ResourceName = "LampBloom", Shader = GD.Load<Shader>("res://src/World/LampBloom.gdshader"), RenderPriority = 3 } }
        });
        foreach (var block in Enumerable.Range(0, _hung.Count).GroupBy(i => new Vector2I(Mathf.FloorToInt(_hung[i].Light.At.X / Block), Mathf.FloorToInt(_hung[i].Light.At.Z / Block))))
        {
            Lay($"Pools{block.Key.X}_{block.Key.Y}", ball, [.. block.Where(i => _hung[i].Light.Reach > 0f)], _pools, l => l.Reach, l => Tone(l.Tint * Own(l)), l => new Color(l.Edge, l.Inner, l.Shaft), true);
            Lay($"Halos{block.Key.X}_{block.Key.Y}", card, [.. block.Where(i => _hung[i].Light.Halo > 0f)], _halos, l => l.Halo, l => Tone(l.Tint / MathF.Max(l.Tint.X, 0.01f) * l.Bloom * Own(l)), _ => new Color(0f, 0f, 0f), false);
        }
        for (int i = 0; i < _signals.Count; ++i)
        {
            var (at, way, axis) = _signals[i];
            _signs.SetInstanceTransform(i, new Transform3D(Facing(way).Scaled(Vector3.One * 1.1f), at));
            _signs.SetInstanceColor(i, Colors.White);
            _signs.SetInstanceCustomData(i, new Color(axis + 1f, 1f, 0f));
        }
        Place();
    }

    private const float Block = 130f;
    private static float Own(Light light) => 0.86f + 0.28f * Mathf.PosMod(light.At.X * 0.731f + light.At.Z * 0.417f, 1f);

    private void Lay(string name, Mesh mesh, int[] members, Dictionary<int, (MultiMesh, int)> known, Func<Light, float> size, Func<Light, Color> tint, Func<Light, Color> facts, bool ends)
    {
        if (members.Length == 0) return;
        var many = Many(name, mesh, members.Length, out var node);
        Aabb? room = null;
        for (int i = 0; i < members.Length; ++i)
        {
            var light = _hung[members[i]].Light;
            var own = new Aabb(light.At, Vector3.Zero).Grow(MathF.Max(size(light), 0.1f) * (ends ? 1.06f : 6f));
            room = room?.Merge(own) ?? own;
            many.SetInstanceColor(i, tint(light));
            many.SetInstanceCustomData(i, facts(light));
            known[members[i]] = (many, i);
        }
        many.CustomAabb = room!.Value;
        if (ends) _blocks.Add((node, room.Value.Size.Length() * 0.5f));
    }

    private static Color Tone(Vector3 tint) => new(tint.X, tint.Y, tint.Z);
    private static Basis Facing(Vector3 way) => MathF.Abs(way.Y) > 0.99f ? Basis.Identity : Basis.LookingAt(-way, Vector3.Up);
    private static Basis Pointing(Vector3 way) => new(new Quaternion(Vector3.Down, way.IsEqualApprox(Vector3.Up) ? new Vector3(0.001f, 1f, 0f).Normalized() : way));

    private MultiMesh Many(string name, Mesh mesh, int count) => Many(name, mesh, count, out _);

    private MultiMesh Many(string name, Mesh mesh, int count, out GeometryInstance3D node)
    {
        var many = new MultiMesh
        {
            Mesh = mesh, TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = count,
            CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f)
        };
        AddChild(node = new MultiMeshInstance3D { Name = name, Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true });
        return many;
    }

    private Func<WorldIndex.Look?, Vector3, bool>? _stands;

    internal void Stand(Func<WorldIndex.Look?, Vector3, bool> stands)
    {
        _stands = stands;
        if (_light != null) Place();
    }

    private void Place()
    {
        var none = new Transform3D(Basis.FromScale(Vector3.One * 0.0001f), Vector3.Zero);
        Standing = 0;
        for (int i = 0; i < _hung.Count; ++i)
        {
            var (light, foot, look) = _hung[i];
            bool stands = _stands?.Invoke(look, foot) != false;
            if (stands) ++Standing;
            if (_pools.TryGetValue(i, out var pool)) pool.Many.SetInstanceTransform(pool.At, stands ? new Transform3D(Pointing(light.Way).Scaled(Vector3.One * light.Reach), light.At) : none);
            if (_halos.TryGetValue(i, out var halo)) halo.Many.SetInstanceTransform(halo.At, stands ? new Transform3D(Basis.FromScale(Vector3.One * light.Halo), light.At) : none);
        }
    }

    internal static void Tell(float level)
    {
        if (_told == level) return;
        RenderingServer.GlobalShaderParameterSet(Told, _told = level);
    }

    internal void Show(bool lit, bool seen, bool cut, float far, int changes, float dt)
    {
        _level = cut ? lit ? 1f : 0f : Mathf.MoveToward(_level, lit ? 1f : 0f, dt / 2.5f);
        Tell(Mathf.SmoothStep(0f, 1f, _level));
        Visible = _level > 0f && seen;
        if (!Visible) return;
        if (_light == null) Build();
        else if (changes != _fallen) Place();
        _fallen = changes;
        float reach = 180f * MathF.Sqrt(MathF.Max(1f, far));
        if (_reach != reach)
        {
            _light!.SetShaderParameter("reach", _reach = reach);
            foreach (var (node, girth) in _blocks) node.VisibilityRangeEnd = reach + girth;
        }
        _halo!.SetShaderParameter("reach", 1100f * MathF.Sqrt(MathF.Max(1f, far)));
        Drive();
    }

    internal void Turn(int axis, int light)
    {
        var color = light switch { 2 => new Vector4(0.15f, 1f, 0.45f, -0.42f), 1 => new Vector4(1f, 0.62f, 0.08f, 0f), _ => new Vector4(1f, 0.10f, 0.06f, 0.42f) };
        if (_halo == null || _shown[axis] == color) return;
        _shown[axis] = color;
        _halo.SetShaderParameter("signals", (Vector4[])[_shown[0], _shown[1]]);
    }

    private void Drive()
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var eye = camera.GlobalPosition;
        int cars = 0, flares = 0;
        foreach (var car in CarView.Driving.Where(c => c.Shines && c.IsInsideTree() && c.GetWorld3D() == GetWorld3D()).OrderBy(c => c.GlobalPosition.DistanceSquaredTo(eye)).Take(MostCars))
        {
            var pose = car.GlobalTransform;
            var (front, back, half) = car.Lights;
            Vector3 ahead = -pose.Basis.Z.Normalized(), way = (ahead + 0.16f * Vector3.Down).Normalized();
            _beams!.SetInstanceTransform(cars, new Transform3D(Pointing(way).Scaled(Vector3.One * 17f), pose * (front + new Vector3(0f, 0.05f, -0.1f))));
            _beams.SetInstanceColor(cars, Tone(Beam));
            _beams.SetInstanceCustomData(cars++, new Color(0.80f, 0.97f, 0.035f));
            foreach (float side in (ReadOnlySpan<float>)[-half, half])
            {
                Flare(pose * (front + Vector3.Right * side), ahead, 0.62f, Beam * 0.8f);
                Flare(pose * (back + Vector3.Right * side), -ahead, 0.40f, new Vector3(1f, 0.07f, 0.04f) * 0.7f);
            }
        }
        (_beams!.VisibleInstanceCount, _flares!.VisibleInstanceCount) = (cars, flares);

        void Flare(Vector3 at, Vector3 way, float size, Vector3 tint)
        {
            _flares!.SetInstanceTransform(flares, new Transform3D(Facing(way).Scaled(Vector3.One * size), at));
            _flares.SetInstanceColor(flares, Tone(tint));
            _flares.SetInstanceCustomData(flares++, new Color(0f, 1f, 0f));
        }
    }
}
