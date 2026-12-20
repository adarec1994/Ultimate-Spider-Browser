using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    internal void Emit(WorldBatch output, int part, int layer = 0, Vector2 range = default)
    {
        int n = Int(part + 8), table = Table(Int(part + 12), n, 8, 4096);
        string name = Name(Int(part));
        if (layer == -1)
        {
            int suffix = name.Length;
            while (suffix > 0 && char.IsDigit(name[suffix-1])) --suffix;
            layer = suffix > 0 && name[suffix-1] == 'c' ? 1 : 0;
        }
        output.Begin(layer, GameSpace.ToGodot(Vec(part + 32)), range, _assets.Materials);
        for (int i = 0; i < n; ++i)
            AddSection(null, Table(Int(table + 8*i + 4), 1, 76, 1), output);
    }
}

internal sealed class WorldBatch(int detail)
{
    private sealed class Surface
    {
        public readonly List<Vector3> Points = [], Normals = [];
        public readonly List<Vector2> Uv = [], Centers = [];
        public readonly List<Color> Colors = [];
        public readonly List<int> Indices = [];
    }
    private readonly Dictionary<(Material Source, int Layer, Vector2 Range), Surface> _surfaces = [];
    private int _layer;
    private Vector3 _center;
    private Vector2 _range;

    private PcmShader _materials = null!;

    internal void Begin(int layer, Vector3 center, Vector2 range, PcmShader materials)
    {
        _materials = materials;
        _layer = layer;
        _center = center;
        _range = range;
    }

    internal void Append(Material material, Vector3[] vertices, Vector3[] normals,
        Vector2[] uv, Color[] colors, List<int> indices)
    {
        if (material is ShaderMaterial sm && sm.GetShaderParameter("debug_volume").AsBool()) return;
        var key = (material, _layer, _range);
        if (!_surfaces.TryGetValue(key, out var dst)) _surfaces.Add(key, dst = new());
        int start = dst.Points.Count;
        dst.Points.AddRange(vertices);
        dst.Normals.AddRange(normals);
        dst.Colors.AddRange(colors);
        if (_layer is 1 or 2)
        {
            var xz = new Vector2(_center.X, _center.Z);
            for (int i = 0; i < vertices.Length; ++i)
            {
                dst.Centers.Add(xz);
                if (_layer == 2) uv[i].X = _center.Y;
            }
        }
        dst.Uv.AddRange(uv);
        foreach (var index in indices) dst.Indices.Add(start + index);
    }

    internal void ResolveGrass()
    {
        foreach (var key in _surfaces.Keys.Where(k => k.Layer == 0 &&
                     k.Source is ShaderMaterial sm && sm.ResourceName.Contains("grass", StringComparison.OrdinalIgnoreCase) &&
                     !sm.GetShaderParameter("has_texture").AsBool()).ToArray())
        {
            var flat = _surfaces[key];
            foreach (var ((source, layer, _), grass) in _surfaces)
            {
                if (layer != 0 || source is not ShaderMaterial shader ||
                    shader.GetShaderParameter("diffuse").AsGodotObject() is not Texture2D tex ||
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

    private static bool PhysicalSurface(Material material)
    {
        string name = material.ResourceName.ToLowerInvariant();
        if (name.StartsWith("fx_") || name.Contains("shdw") || name.Contains("shadow")
            || name.Contains("obj_flag") || name.Contains("obj_banners")) return false;
        if (material.HasMeta("solid")) return true;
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

    internal ArrayMesh? Shadows()
    {
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        foreach (var ((material, _, _), surface) in _surfaces)
        {
            if (!material.HasMeta("solid")) continue;
            int offset = vertices.Count;
            vertices.AddRange(surface.Points);
            foreach (int index in surface.Indices) indices.Add(offset + index);
        }
        if (indices.Count == 0) return null;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    internal ArrayMesh? Distant(Material material, bool upper = false)
    {
        var dst = new Surface();
        foreach (var ((source, layer, _), surface) in _surfaces)
        {
            if (layer != (upper ? 1 : 0) || source is not ShaderMaterial shader) continue;
            if (!shader.HasMeta("solid") || shader.HasMeta("scrolling")) continue;
            var paletteUv = _materials.DistantTint(shader);
            int offset = dst.Points.Count;
            dst.Points.AddRange(surface.Points);
            dst.Normals.AddRange(surface.Normals);
            if (upper) dst.Centers.AddRange(surface.Centers);
            dst.Colors.AddRange(surface.Colors);
            for (int i = 0; i < surface.Points.Count; ++i) dst.Uv.Add(paletteUv);
            foreach (int index in surface.Indices) dst.Indices.Add(offset + index);
        }
        if (dst.Indices.Count == 0) return null;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = dst.Points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = dst.Normals.ToArray();
        if (upper) arrays[(int)Mesh.ArrayType.TexUV2] = dst.Centers.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = dst.Colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = dst.Uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = dst.Indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    internal IEnumerable<ArrayMesh> Finish(string label, bool? scrolling = null)
    {
        ArrayMesh? mesh = null;
        foreach (var ((source, layer, range), s) in _surfaces)
        {
            if (scrolling.HasValue && source.HasMeta("scrolling") != scrolling.Value) continue;
            if (mesh == null)
            {
                mesh = new ArrayMesh { ResourceName = label };
                if (scrolling == true) mesh.SetMeta("scrolling", true);
            }
            using var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = s.Points.ToArray();
            a[(int)Mesh.ArrayType.Normal] = s.Normals.ToArray();
            a[(int)Mesh.ArrayType.TexUV] = s.Uv.ToArray();
            if (s.Centers.Count != 0) a[(int)Mesh.ArrayType.TexUV2] = s.Centers.ToArray();
            a[(int)Mesh.ArrayType.Color] = s.Colors.ToArray();
            a[(int)Mesh.ArrayType.Index] = s.Indices.ToArray();
            int index = mesh.GetSurfaceCount();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            Material material = source;
            if (layer != 0)
            {
                var variant = (ShaderMaterial)source.Duplicate();
                variant.SetShaderParameter("layer", layer);
                variant.SetShaderParameter("detail", detail);
                variant.SetShaderParameter("lod_range", range);
                material = variant;
            }
            _materials.Track(source, material);
            mesh.SurfaceSetMaterial(index, material);
            mesh.SurfaceSetName(index, source.ResourceName);
            if (index == 239)
            {
                yield return mesh;
                mesh = null;
            }
        }
        if (mesh != null) yield return mesh;
    }
}
