using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace SpiderBrowser.Models;

internal sealed class CityPatches
{
    private sealed record Strips(string Model, string Material, int Layer, Vector3 Center,
        Vector3[] Points, Vector2[] Uv, Color[] Colors, List<int> Triangles);
    private readonly Dictionary<string, List<Strips>> _districts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly (string District, Rect2 Area, float Height)[] Gaps =
        [("DI", new(-340.6f, 1199.6f, 2.6f, 1.5f), 0.2f), ("DI", new(-311.2f, 1199.6f, 1.3f, 1.1f), 0.2f)];

    public CityPatches()
    {
        using var packed = typeof(CityPatches).Assembly.GetManifestResourceStream("CityPatches.bin")
            ?? throw new InvalidDataException("CityPatches.bin is not in the build.");
        using var reader = new BinaryReader(new GZipStream(packed, CompressionMode.Decompress));
        for (int left = reader.ReadInt32(); left > 0; --left)
        {
            string district = reader.ReadString(), model = reader.ReadString(), material = reader.ReadString();
            int layer = reader.ReadSByte();
            var center = new Vector3(reader.ReadSingle(), 0, reader.ReadSingle());
            int corners = reader.ReadInt32(), indices = reader.ReadInt32();
            var points = new Vector3[corners];
            var uv = new Vector2[corners];
            var colors = new Color[corners];
            var triangles = new List<int>(indices);
            for (int i = 0; i < corners; ++i) points[i] = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < corners; ++i) uv[i] = new(reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < corners; ++i)
                colors[i] = Color.Color8(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            for (int i = 0; i < indices; ++i) triangles.Add(reader.ReadUInt16());
            if (!_districts.TryGetValue(district, out var list)) _districts[district] = list = [];
            list.Add(new(model, material, layer, center, points, uv, colors, triangles));
        }
    }

    public Vector3[] Floors(string district)
    {
        var corners = new List<Vector3>();
        if (_districts.TryGetValue(district, out var list))
            foreach (var strips in list)
                for (int i = 0; i < strips.Triangles.Count; i += 3)
                {
                    Vector3 a = strips.Points[strips.Triangles[i]], b = strips.Points[strips.Triangles[i + 1]], c = strips.Points[strips.Triangles[i + 2]];
                    if ((c - a).Cross(b - a).Normalized().Y > 0.7324f) corners.AddRange([a, b, c]);
                }
        foreach (var (_, area, height) in Array.FindAll(Gaps, g => g.District.Equals(district, StringComparison.OrdinalIgnoreCase)))
        {
            Vector3 Corner(int x, int y) => new(area.Position.X + area.Size.X * x, height, area.Position.Y + area.Size.Y * y);
            corners.AddRange([Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 0), Corner(1, 1), Corner(0, 1)]);
        }
        return corners.ToArray();
    }

    public void Append(WorldBatch batch, string district, PcmReader region, WorldIndex world)
    {
        if (!_districts.Remove(district, out var list)) return;
        foreach (var strips in list)
        {
            var source = strips.Model == "" ? region : world.Model(district, strips.Model);
            if (source?.WorldMaterial(strips.Material) is not { } material || material.Hidden) continue;
            var normals = new Vector3[strips.Points.Length];
            for (int i = 0; i < strips.Triangles.Count; i += 3)
            {
                int a = strips.Triangles[i], b = strips.Triangles[i + 1], c = strips.Triangles[i + 2];
                var normal = (strips.Points[c] - strips.Points[a]).Cross(strips.Points[b] - strips.Points[a]);
                normals[a] += normal;
                normals[b] += normal;
                normals[c] += normal;
            }
            for (int i = 0; i < normals.Length; ++i) normals[i] = normals[i].Normalized();
            float radius = 0f;
            if (strips.Layer == 1)
                foreach (int part in region.WorldParts)
                    if (region.Ball(part) is var ball && MathF.Abs(ball.Middle.X - strips.Center.X) < 0.1f && MathF.Abs(ball.Middle.Z - strips.Center.Z) < 0.1f) radius = MathF.Max(radius, ball.Radius);
            batch.Begin(strips.Layer, strips.Center, radius, default, region.Shaders, Transform3D.Identity);
            batch.Append(material, strips.Points, normals, strips.Uv, strips.Colors, strips.Triangles, solid: material.Solid);
            if (material.Over is { Crossed: false } over) batch.Append(over, strips.Points, normals, strips.Uv, strips.Colors, strips.Triangles, placed: true);
        }
    }
}
