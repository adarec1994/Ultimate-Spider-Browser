using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed partial class PcmReader
{
    internal List<int> WorldParts { get; } = [];
    internal GameEntry Entry => _entry;
    internal uint MeshHash(int part) => (uint)Int(Table(Int(part), 1, 32, 1));

    internal IEnumerable<(int Part, float Begin)> Levels(int part)
    {
        yield return (part, 0f);
        int count = Int(part + 24);
        if (count == 0) yield break;
        int table = Table(Int(part + 28), count, 8, 32);
        float last = 0;
        for (int k = 0; k < count; ++k)
        {
            int at = table + k * 8;
            uint hash = (uint)Int(Table(Int(at), 1, 32, 1));
            float distance = Float(at + 4);
            int target = WorldParts.Find(p => MeshHash(p) == hash);
            if (target == 0 || !float.IsFinite(distance) || distance <= last) continue;
            yield return (target, distance);
            last = distance;
        }
    }

    internal sealed class Plan(PcmReader reader)
    {
        private readonly Dictionary<int, PcmShader.CityBinding> _paints = new(reader._materials.Count);

        public void Include(int part)
        {
            int n = reader.Int(part + 8), table = reader.Table(reader.Int(part + 12), n, 8, 4096);
            for (int i = 0; i < n; ++i)
            {
                int key = reader.Int(reader.Table(reader.Int(table + 8*i + 4), 1, 76, 1));
                if (!_paints.ContainsKey(key)) _paints.Add(key, reader.WorldMaterial(key, true));
            }
        }

        public void Add(WorldBatch batch, int part, int layer, Vector2 range = default, Transform3D? mount = null) =>
            reader.Emit(batch, part, layer, range, mount, _paints);
    }

    internal Task<(string District, PcmReader Reader, WorldBatch Batch)> PrepareDistrict(string district, int layer, int detail, bool walls = false)
    {
        var plan = new Plan(this);
        foreach (int part in WorldParts) plan.Include(part);
        return Task.Run(() =>
        {
            var output = new WorldBatch(detail);
            foreach (int part in WorldParts) plan.Add(output, part, layer);
            if (walls) output.FindWalls();
            return (district, this, output);
        });
    }

    internal void Emit(WorldBatch output, int part, int layer = 0, Vector2 range = default, Transform3D? mount = null)
        => Emit(output, part, layer, range, mount, null);

    private void Emit(WorldBatch output, int part, int layer, Vector2 range, Transform3D? mount, Dictionary<int, PcmShader.CityBinding>? paints)
    {
        int n = Int(part + 8), table = Table(Int(part + 12), n, 8, 4096);
        if (layer == -1) layer = IsHouse(part) ? 1 : 0;
        output.Begin(layer, GameSpace.ToGodot(Vec(part + 32)), Float(part + 48), range, _assets.Materials, mount ?? Transform3D.Identity);
        for (int i = 0; i < n; ++i)
            AddSection(null, Table(Int(table + 8*i + 4), 1, 76, 1), output, paints);
    }

    internal bool IsHouse(int part)
    {
        string name = Name(Int(part)).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return name.EndsWith('c');
    }

    internal PcmShader.CityBinding? WorldMaterial(string name)
    {
        foreach (int key in _materials.Keys)
            if (Name(key).Equals(name, StringComparison.OrdinalIgnoreCase)) return WorldMaterial(key);
        return null;
    }

    internal PcmShader Shaders => _assets.Materials;
}

internal sealed class WorldBatch(int detail)
{
    internal sealed class Surface(Surface? source = null)
    {
        public bool Solid;

        public void Clear()
        {
            Points.Clear();
            Normals.Clear();
            Uv.Clear();
            Centers.Clear();
            Colors.Clear();
            Indices.Clear();
        }

        public void Reserve(int points, int indices, bool centers = true)
        {
            Points.EnsureCapacity(points);
            Normals.EnsureCapacity(points);
            Uv.EnsureCapacity(points);
            Colors.EnsureCapacity(points);
            if (centers) Centers.EnsureCapacity(points);
            Indices.EnsureCapacity(indices);
        }

        public static Span<T> Extend<T>(List<T> values, int length)
        {
            int start = values.Count;
            CollectionsMarshal.SetCount(values, start + length);
            return CollectionsMarshal.AsSpan(values)[start..];
        }

        public void Connect(List<int> source, int offset)
        {
            var from = CollectionsMarshal.AsSpan(source);
            var to = Extend(Indices, from.Length);
            for (int i = 0; i < from.Length; ++i) to[i] = from[i] + offset;
        }

        public void Into(ArrayMesh mesh, Material? material)
        {
            using var a = Pack();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            if (material != null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }

        public Godot.Collections.Array Pack()
        {
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            Set(Mesh.ArrayType.Vertex, CollectionsMarshal.AsSpan(Points));
            Set(Mesh.ArrayType.Normal, CollectionsMarshal.AsSpan(Normals));
            Set(Mesh.ArrayType.TexUV, CollectionsMarshal.AsSpan(Uv));
            if (Centers.Count != 0) Set(Mesh.ArrayType.TexUV2, CollectionsMarshal.AsSpan(Centers));
            Set(Mesh.ArrayType.Color, CollectionsMarshal.AsSpan(Colors));
            Set(Mesh.ArrayType.Index, CollectionsMarshal.AsSpan(Indices));
            return a;

            void Set(Mesh.ArrayType slot, Variant values)
            {
                using (values) a[(int)slot] = values;
            }
        }

        public readonly List<Vector3> Points = source?.Points ?? [], Normals = source?.Normals ?? [];
        public readonly List<Vector2> Uv = source?.Uv ?? [], Centers = [];
        public readonly List<Color> Colors = source?.Colors ?? [];
        public readonly List<int> Indices = source?.Indices ?? [];
    }
    internal sealed class Buffers
    {
        public readonly Surface Skyline = new();
        private readonly List<Surface> _groups = [];

        public Surface Group(int index)
        {
            if (index == _groups.Count) _groups.Add(new());
            var group = _groups[index];
            group.Clear();
            return group;
        }
    }

    private readonly Dictionary<(PcmShader.CityBinding Source, int Layer, Vector2 Range), Surface> _surfaces = [];

    internal IEnumerable<(Material Material, Surface Data)> Parts()
    {
        foreach (var ((source, _, _), surface) in _surfaces)
            yield return (_materials.Resolve(source), surface);
    }

    internal IEnumerable<Surface> Shining()
    {
        foreach (var ((source, _, _), surface) in _surfaces)
            if ((source.Room & CityGlow.Cone) != 0 && !source.Name.Contains("_grnd") && !source.Name.Contains("_zbias")) yield return surface;
    }

    internal float From { get; set; }
    internal void Keep(byte[]? faces) => (_kept, _face) = (faces, 0);
    private byte[]? _kept;
    private int _face;
    private int _layer;
    private Vector3 _center;
    private float _reach, _girth;
    private Vector2 _range;
    private Transform3D _mount = Transform3D.Identity;

    private PcmShader _materials = null!;

    internal void Begin(int layer, Vector3 center, float radius, Vector2 range, PcmShader materials, Transform3D mount)
    {
        _reach = Mathf.Clamp(layer == 2 ? From : radius + MathF.Min(CityWorld.Seen(radius), 157f) * materials.DetailScale, 0f, 2047f) / 2048f;
        _girth = Mathf.Clamp(radius, 0f, 2047f) / 2048f;
        _materials = materials;
        _layer = layer;
        _center = center;
        _range = range;
        _mount = mount;
    }

    internal void Append(PcmShader.CityBinding material, Span<Vector3> vertices, Span<Vector3> normals,
        Span<Vector2> uv, ReadOnlySpan<Color> colors, List<int> indices, Vector2[]? second = null, bool solid = false, bool placed = false)
    {
        var key = (material, _layer, _range);
        if (!_surfaces.TryGetValue(key, out var dst)) _surfaces.Add(key, dst = new Surface { Solid = solid });
        if (!placed && _mount != Transform3D.Identity)
            for (int i = 0; i < vertices.Length; ++i)
            {
                vertices[i] = _mount * vertices[i];
                normals[i] = _mount.Basis * normals[i];
            }
        int start = dst.Points.Count;
        dst.Points.AddRange(vertices);
        dst.Normals.AddRange(normals);
        dst.Colors.AddRange(colors);
        if (_layer is 1 or 2)
        {
            var xz = new Vector2(MathF.Round(_center.X) + _reach, _layer == 1 ? _center.Z : MathF.Round(_center.Z) + _girth);
            Surface.Extend(dst.Centers, vertices.Length).Fill(xz);
            if (_layer == 2)
                for (int i = 0; i < uv.Length; ++i) uv[i].X = _center.Y;
        }
        else if (second != null) dst.Centers.AddRange(second);
        dst.Uv.AddRange(uv);
        if (_kept == null) dst.Connect(indices, start);
        else for (int i = 0; i + 2 < indices.Count; i += 3, ++_face)
            if ((_kept[_face >> 3] >> (7 - (_face & 7)) & 1) != 0)
                dst.Indices.AddRange([start + indices[i], start + indices[i + 1], start + indices[i + 2]]);
    }

    internal readonly record struct Panel(Vector2 A, Vector2 B, float Bottom, float Top, Vector2 Origin, float ReachSquared, bool Cull);
    internal List<Panel>? Panels { get; private set; }

    internal void FindWalls()
    {
        var edges = new Dictionary<(int, int), int>();
        foreach (var ((source, layer, _), surface) in _surfaces)
        {
            if (!surface.Solid || layer > 1 || source.Scrolling || source.Program == null) continue;
            edges.Clear();
            var points = surface.Points;
            var faces = surface.Indices;
            for (int i = 0; i < faces.Count; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                float low = MathF.Min(points[a].Y, MathF.Min(points[b].Y, points[c].Y));
                float high = MathF.Max(points[a].Y, MathF.Max(points[b].Y, points[c].Y));
                if (high - low < 3f) continue;
                Pair(a, b, c);
                Pair(b, c, a);
                Pair(c, a, b);
            }

            void Pair(int x, int y, int z)
            {
                var a = points[x];
                var b = points[y];
                if (MathF.Abs(a.Y - b.Y) < 3f) return;
                static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
                var left = Flat(a);
                var right = Flat(b);
                if (left.DistanceSquaredTo(right) < 16f) return;
                if (!edges.TryGetValue((y, x), out int other))
                {
                    edges[(x, y)] = z;
                    return;
                }
                var third = points[z];
                var fourth = points[other];
                if (Flat(third).DistanceSquaredTo(left) > Flat(fourth).DistanceSquaredTo(left)) (third, fourth) = (fourth, third);
                if (Flat(third).DistanceSquaredTo(left) > 0.0001f || Flat(fourth).DistanceSquaredTo(right) > 0.0001f) return;
                if (MathF.Abs(third.Y - b.Y) > 0.03f || MathF.Abs(fourth.Y - a.Y) > 0.03f) return;
                var origin = Vector2.Zero;
                float reach = float.PositiveInfinity;
                if (layer == 1)
                {
                    var center = surface.Centers[x];
                    if (center != surface.Centers[y] || center != surface.Centers[z] || center != surface.Centers[other]) return;
                    origin = new(MathF.Floor(center.X), center.Y);
                    reach = (center.X - origin.X) * 2048f - 3f;
                    if (reach <= 0f) return;
                }
                var normal = (points[z] - a).Cross(b - a);
                if (normal.X * (right.Y - left.Y) < normal.Z * (right.X - left.X)) (left, right) = (right, left);
                var inset = (right - left).Normalized() * 0.05f;
                Panels ??= [];
                Panels.Add(new(left + inset, right - inset, MathF.Min(a.Y, b.Y) + 0.1f, MathF.Max(a.Y, b.Y) - 0.1f, origin, reach * reach, source.CullBack));
            }
        }
    }

    internal void ResolveGrass()
    {
        foreach (var key in _surfaces.Keys.Where(k => k.Layer == 0 &&
                     k.Source.Name.Contains("grass", StringComparison.OrdinalIgnoreCase) &&
                     PcmShader.Picture(k.Source) == null).ToArray())
        {
            var flat = _surfaces[key];
            foreach (var ((source, layer, _), grass) in _surfaces)
            {
                if (layer != 0 || PcmShader.Picture(source) is not { } tex ||
                    !tex.ResourceName.Equals("NAT_GRASS_A.dds", StringComparison.OrdinalIgnoreCase)) continue;

                int[] remap = flat.Points.Select(p =>
                    grass.Points.FindIndex(q => p.DistanceSquaredTo(q) < 0.000001f)).ToArray();
                if (remap.Contains(-1)) continue;
                var faces = new HashSet<(int, int, int)>();
                static (int, int, int) Face(int a, int b, int c)
                    => (Math.Min(a, Math.Min(b, c)), a + b + c, Math.Max(a, Math.Max(b, c)));
                for (int i = 0; i < grass.Indices.Count; i += 3)
                    faces.Add(Face(grass.Indices[i], grass.Indices[i+1], grass.Indices[i+2]));
                for (int i = 0; i < flat.Indices.Count; i += 3)
                {
                    int a = remap[flat.Indices[i]], b = remap[flat.Indices[i+1]], c = remap[flat.Indices[i+2]];
                    if (faces.Add(Face(a, b, c))) grass.Indices.AddRange([a, b, c]);
                }
                _surfaces.Remove(key);
                break;
            }
        }
    }

    internal void DropGround(float height)
    {
        foreach (var (key, surface) in _surfaces.ToArray())
        {
            var (points, indices) = (surface.Points, surface.Indices);
            int kept = 0;
            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                float a = points[indices[i]].Y, b = points[indices[i + 1]].Y, c = points[indices[i + 2]].Y;
                float top = MathF.Max(a, MathF.Max(b, c));
                if (top <= height && top - MathF.Min(a, MathF.Min(b, c)) < 0.02f) continue;
                (indices[kept], indices[kept + 1], indices[kept + 2]) = (indices[i], indices[i + 1], indices[i + 2]);
                kept += 3;
            }
            indices.RemoveRange(kept, indices.Count - kept);
            if (kept == 0) _surfaces.Remove(key);
        }
    }

    private static bool PhysicalSurface(PcmShader.CityBinding material)
    {
        string name = material.Name.ToLowerInvariant();
        if (name.StartsWith("fx_") || name.Contains("shdw") || name.Contains("shadow")
            || name.Contains("obj_flag") || name.Contains("obj_banners")) return false;
        if (material.Solid) return true;
        return name.Contains("fireescape") || name.Contains("fence") || name.Contains("truss")
            || name.Contains("rail") || name.Contains("ladder") || name.Contains("gate_bar")
            || name.StartsWith("gate bar") || name is "gate" or "blg_security_gate" or "obj_rf_watertowerfloor";
    }

    internal ConcavePolygonShape3D? PropShape(string model)
    {
        if (model.EndsWith("_INTSKY", StringComparison.OrdinalIgnoreCase)
            || model.Contains("BUSH", StringComparison.OrdinalIgnoreCase)) return null;
        var faces = new List<Vector3>();
        foreach (var ((material, _, _), surface) in _surfaces)
        {
            if (!PhysicalSurface(material)) continue;
            foreach (int index in surface.Indices) faces.Add(surface.Points[index]);
        }
        if (faces.Count == 0) return null;
        var shape = new ConcavePolygonShape3D { ResourceName = model, BackfaceCollision = true };
        shape.SetFaces(faces.ToArray());
        return shape;
    }

    internal Aabb Extent(out float size)
    {
        Aabb? all = null;
        var low = Vector3.Inf;
        var high = -Vector3.Inf;
        foreach (var surface in _surfaces.Values)
        {
            foreach (var point in surface.Points)
            {
                low = low.Min(point);
                high = high.Max(point);
                if (surface.Solid) all = all?.Expand(point) ?? new Aabb(point, Vector3.Zero);
            }
        }
        size = low.IsFinite() ? (high - low).Length() : 0f;
        return all ?? default;
    }

    internal float Level(float top)
    {
        float area = 0f;
        foreach (var surface in _surfaces.Values)
        {
            if (!surface.Solid) continue;
            var (points, indices) = (surface.Points, surface.Indices);
            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                var (a, b, c) = (points[indices[i]], points[indices[i + 1]], points[indices[i + 2]]);
                if (MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) > top) continue;
                var across = (b - a).Cross(c - a);
                if (MathF.Abs(across.Y) > 0.6f * across.Length()) area += 0.5f * MathF.Abs(across.Y);
            }
        }
        return area;
    }

    internal ArrayMesh? Shadows(Surface buffer)
    {
        buffer.Clear();
        var vertices = buffer.Points;
        var indices = buffer.Indices;
        foreach (var surface in _surfaces.Values)
        {
            if (!surface.Solid) continue;
            int offset = vertices.Count;
            vertices.AddRange(surface.Points);
            buffer.Connect(surface.Indices, offset);
        }
        if (indices.Count == 0) return null;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = CollectionsMarshal.AsSpan(vertices);
        arrays[(int)Mesh.ArrayType.Index] = CollectionsMarshal.AsSpan(indices);
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    internal ArrayMesh? Distant(Surface dst, Material material, bool upper = false)
    {
        var parts = new List<(Surface Source, Vector2 Tint, float Lift)>();
        int points = 0, indices = 0;
        foreach (var ((source, layer, _), surface) in _surfaces)
        {
            if (layer != (upper ? 1 : 0)) continue;
            if (!surface.Solid || source.Scrolling) continue;
            parts.Add((surface, _materials.DistantTint(source), source.Bias < 0f ? -1.5f : MathF.Min(source.Bias, 1f) * 0.35f));
            points += surface.Points.Count;
            indices += surface.Indices.Count;
        }
        if (indices == 0) return null;
        dst.Clear();
        dst.Reserve(points, indices, upper);
        foreach (var (surface, paletteUv, lift) in parts)
        {
            int offset = dst.Points.Count;
            if (lift == 0f) dst.Points.AddRange(surface.Points);
            else for (int i = 0; i < surface.Points.Count; ++i) dst.Points.Add(surface.Points[i] + surface.Normals[i] * lift);
            dst.Normals.AddRange(surface.Normals);
            if (upper) dst.Centers.AddRange(surface.Centers);
            dst.Colors.AddRange(surface.Colors);
            Surface.Extend(dst.Uv, surface.Points.Count).Fill(paletteUv);
            dst.Connect(surface.Indices, offset);
        }
        var mesh = new ArrayMesh();
        dst.Into(mesh, material);
        return mesh;
    }

    private static readonly string[] Known = ["shadow", "tree gate", "grass edge"];

    private List<(CityAtlas.Look Look, int Layer, Vector2 Range, Surface Surface, string Name)>? _together;
    private List<(PcmShader.CityBinding Source, int Layer, Vector2 Range, Surface Surface)>? _apart;
    private bool? _mergedScrolling;

    internal bool DirectCutouts => _surfaces.Count <= 8 && _together?.Any(p => !p.Look.Blended && !p.Look.Solid) == true;

    internal bool CanBake()
    {
        Merge(null);
        return _apart!.Count == 0 && _together!.Count is > 0 and <= 240;
    }

    private void Merge(bool? scrolling, Buffers? buffers = null)
    {
        if (_together != null && scrolling == _mergedScrolling) return;
        _mergedScrolling = scrolling;
        (_together, _apart) = ([], []);
        var places = new List<(Surface Source, int Group, int Layer, int Row)>(_surfaces.Count);
        var sizes = new List<(int Points, int Indices, int Count)>();
        foreach (var ((source, layer, range), s) in _surfaces)
        {
            if (scrolling.HasValue && source.Scrolling != scrolling.Value) continue;
            string name = source.Name;
            if (layer is < 0 or > 3 || name.Contains("trffc", StringComparison.OrdinalIgnoreCase) || _materials.Placed(source) is not { } place)
            {
                _apart.Add((source, layer, range, s));
                continue;
            }
            string label = "city";
            foreach (var special in Known)
                if (name.Contains(special, StringComparison.OrdinalIgnoreCase)) { label = special; break; }
            int at = 0;
            foreach (ref readonly var group in CollectionsMarshal.AsSpan(_together))
            {
                if (group.Layer == layer && group.Range == range && group.Name == label && group.Look == place.Look) break;
                ++at;
            }
            if (at == _together.Count)
            {
                _together.Add((place.Look, layer, range, s, label));
                sizes.Add(default);
            }
            var size = sizes[at];
            sizes[at] = (size.Points + s.Points.Count, size.Indices + s.Indices.Count, size.Count + 1);
            places.Add((s, at, layer, place.Row));
        }
        int shared = 0;
        for (int i = 0; i < sizes.Count; ++i)
        {
            var group = _together[i];
            group.Surface = sizes[i].Count == 1 ? new Surface(group.Surface) : buffers?.Group(shared++) ?? new Surface();
            group.Surface.Reserve(sizes[i].Points, sizes[i].Indices);
            _together[i] = group;
        }
        foreach (var (s, group, layer, row) in places)
        {
            var all = _together[group].Surface;
            if (sizes[group].Count > 1)
            {
                all.Connect(s.Indices, all.Points.Count);
                all.Points.AddRange(s.Points);
                all.Normals.AddRange(s.Normals);
                all.Uv.AddRange(s.Uv);
                all.Colors.AddRange(s.Colors);
            }
            var centers = Surface.Extend(all.Centers, s.Points.Count);
            if (layer is 1 or 2)
            {
                var last = Vector3.Zero;
                int center = 0;
                for (int i = 0; i < centers.Length; ++i)
                {
                    var middle = new Vector3(s.Centers[i].X, layer == 2 ? s.Uv[i].X : 0f, s.Centers[i].Y);
                    if (i == 0 || last != middle) center = _materials.Atlas.Center(last = middle);
                    centers[i] = new Vector2(row, center);
                }
            }
            else centers.Fill(new Vector2(row, 0));
        }
    }

    private (Material, Surface, string) Draw(PcmShader.CityBinding source, int layer, Vector2 range, Surface surface) =>
        (_materials.Variant(source, layer, detail, range), surface, source.Name);

    private IEnumerable<(Material, Surface, string)> Merged(bool? scrolling, Buffers? buffers)
    {
        Merge(scrolling, buffers);
        foreach (var part in _together!)
            yield return (_materials.Atlas.Worn(part.Look, part.Layer, detail, part.Range), part.Surface, part.Name);
        foreach (var (source, layer, range, surface) in _apart!)
            yield return Draw(source, layer, range, surface);
        if (buffers != null) _together = null;
    }

    internal List<(CityAtlas.Look Look, Surface Surface)> Ready(bool blended)
    {
        var ready = new List<(CityAtlas.Look, Surface)>();
        if (_together == null) return ready;
        foreach (var part in _together)
            if (part.Look.Blended == blended) ready.Add((part.Look, part.Surface));
        return ready;
    }

    internal ArrayMesh? Veil(string label, Vector2 range) => Build(label, _together!.Where(t => t.Look.Blended)
        .Select(t => ((Material)_materials.Atlas.Worn(t.Look, t.Layer, detail, range), t.Surface, t.Name)), null).FirstOrDefault();

    internal ArrayMesh? Rest(string label) => _apart!.Count == 0 ? null : Build(label, _apart.Select(a => Draw(a.Source, a.Layer, a.Range, a.Surface)), null).FirstOrDefault();

    internal IEnumerable<ArrayMesh> Finish(string label, bool? scrolling = null, bool merge = false, Buffers? buffers = null)
    {
        if (merge) return Build(label, Merged(scrolling, buffers), scrolling);
        return Build(label, _surfaces.Where(p => !scrolling.HasValue || p.Key.Source.Scrolling == scrolling.Value)
            .Select(p => Draw(p.Key.Source, p.Key.Layer, p.Key.Range, p.Value)), scrolling);
    }

    private static IEnumerable<ArrayMesh> Build(string label, IEnumerable<(Material Material, Surface Surface, string Name)> surfaces, bool? scrolling)
    {
        ArrayMesh? mesh = null;
        foreach (var (material, surface, name) in surfaces)
        {
            if (mesh == null)
            {
                mesh = new ArrayMesh { ResourceName = label };
                if (scrolling == true) mesh.SetMeta("scrolling", true);
            }
            int index = mesh.GetSurfaceCount();
            surface.Into(mesh, material);
            mesh.SurfaceSetName(index, name);
            if (index == 239)
            {
                yield return mesh;
                mesh = null;
            }
        }
        if (mesh != null) yield return mesh;
    }
}
