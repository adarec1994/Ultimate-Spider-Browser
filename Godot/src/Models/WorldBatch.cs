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

    // Individual props use a counted array of {name offset, distance}.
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

    // A district PCM contains hundreds of independent meshes. R sections
    // include streets and lower floors. C sections have distant stand-ins.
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
        output.Begin(layer, GameSpace.ToGodot(Vec(part + 32)), range);
        for (int i = 0; i < n; ++i)
            AddSection(null, Table(Int(table + 8*i + 4), 1, 76, 1), output);
    }
}

// Merge sections by material before reaching RenderingServer. Keeping the
// original submesh origin in UV2 lets the vertex pass switch whole buildings
// without creating a node or a draw call for every facade.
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

    internal void Begin(int layer, Vector3 center, Vector2 range)
    {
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

    // Shadow cascades need the district silhouette only. Submit all solid
    // architecture together, without rebinding every facade texture.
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

    // The far street pass retains the source silhouettes and vertex tint but
    // replaces hundreds of district texture binds with one surface.
    internal ArrayMesh? Distant(Material material, bool upper = false)
    {
        var dst = new Surface();
        foreach (var ((source, layer, _), surface) in _surfaces)
        {
            if (layer != (upper ? 1 : 0) || source is not ShaderMaterial shader) continue;
            // Never bake cutouts, additive light or moving water into a
            // solid average-color silhouette when a district goes distant.
            if (!shader.HasMeta("solid") || shader.HasMeta("scrolling")) continue;
            var texture = shader.GetShaderParameter("diffuse").AsGodotObject() as Texture2D;
            var tint = texture?.GetMeta("_average", Colors.Gray).AsColor() ?? Colors.Gray;
            if (shader.GetShaderParameter("lod_color").VariantType == Variant.Type.Vector3)
            {
                var color = shader.GetShaderParameter("lod_color").AsVector3();
                tint *= new Color(color.X, color.Y, color.Z);
            }
            tint.A = 1f;
            int offset = dst.Points.Count;
            dst.Points.AddRange(surface.Points);
            dst.Normals.AddRange(surface.Normals);
            if (upper) dst.Centers.AddRange(surface.Centers);
            foreach (Color color in surface.Colors) dst.Colors.Add(color * tint);
            foreach (int index in surface.Indices) dst.Indices.Add(offset + index);
        }
        if (dst.Indices.Count == 0) return null;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = dst.Points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = dst.Normals.ToArray();
        if (upper) arrays[(int)Mesh.ArrayType.TexUV2] = dst.Centers.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = dst.Colors.ToArray();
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
