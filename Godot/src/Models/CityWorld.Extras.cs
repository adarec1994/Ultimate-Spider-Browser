using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    // PackEntities.cpp ParseTokenDefList and Tokens.cpp LoadGameTokenMeshes.
    private int AddTokens(Node3D root, GameAssets assets, WorldIndex world)
    {
        if (!world.Shared.TryGetValue("TOKENS", out var pcm) ||
            assets.Find(pcm.Entry, 44, GameAssets.Hash(WorldIndex.Arena)) is not { } entry) return 0;
        string[] types = ["landmark", "comic", "secret", "mission", "race", "venom", "combat", "health", "js_race"];
        var groups = types.Select(_ => new List<Transform3D>()).ToArray();
        var data = entry.ReadBytes(1024 * 1024);
        int count = BitConverter.ToInt32(data, 4);
        if (count < 0 || count > 2000) throw new InvalidDataException("Invalid token list size.");
        int at = 56 + count * 4;
        for (int i=0; i<count; ++i)
        {
            if (at > data.Length-48) throw new InvalidDataException("Truncated token list.");
            int size = BitConverter.ToInt32(data, at+4);
            int type = BitConverter.ToInt32(data, at+28);
            var point = new Vector3(BitConverter.ToSingle(data, at+16),
                BitConverter.ToSingle(data, at+20), BitConverter.ToSingle(data, at+24));
            if ((uint)type < groups.Length && point.IsFinite())
                groups[type].Add(new Transform3D(Basis.Identity, GameSpace.ToGodot(point)));
            at += 48;
            if (size > 0 && size <= data.Length-at-1) at = (at+size+4) & ~3;
        }
        for (int i=0; i<groups.Length; ++i)
        {
            if (groups[i].Count == 0) continue;
            var batch = new WorldBatch((int)Detail);
            pcm.Emit(batch, pcm.WorldParts[0], 3, new Vector2(0, 140));
            string name = "token_" + types[i];
            foreach (var mesh in batch.Finish(name))
            {
                var image = assets.ResolveTexture(pcm.Entry, name);
                for (int j=0; j<mesh.GetSurfaceCount(); ++j)
                {
                    if (mesh.SurfaceGetName(j) != "image" || image == null) continue;
                    var mat = (ShaderMaterial)mesh.SurfaceGetMaterial(j);
                    mat.SetShaderParameter("diffuse", image);
                    mat.SetShaderParameter("has_texture", true);
                }
                AddInstances(root, mesh, name, groups[i]);
            }
        }
        return groups.Sum(g => g.Count);
    }

    // USM.exe 57AFC0 / 5CA780 / 5D14E0. The first 52 bytes of each
    // BVH node are bounds. Only leaves point to collision faces, using
    // a 24-bit offset relative to the node, with its high byte first.
    internal static ConcavePolygonShape3D? ReadCollision(byte[] data)
    {
        if (data.Length < 16 || !data.AsSpan().StartsWith("COLL"u8)) return null;
        int U16(int p) => BitConverter.ToUInt16(data, p);
        int count = BitConverter.ToInt32(data, 12);
        if (count <= 0 || count > (data.Length - 16) / 56) return null;
        int end = 16 + count * 56;
        var faces = new List<Vector3>();
        for (int p = 16; p < end; p += 56)
        {
            if (data[p + 52] == 0) continue;
            int leaf = p + (data[p + 53] << 16) + U16(p + 54);
            if (leaf < end || leaf > data.Length - 4) return null;
            int vertices = U16(leaf), triangles = U16(leaf + 2);
            int indices = leaf + 4 + vertices * 12;
            if (indices > data.Length - triangles * 6) return null;
            for (int i = 0; i < triangles * 3; ++i)
            {
                int index = U16(indices + i * 2);
                if (index >= vertices) return null;
                int at = leaf + 4 + index * 12;
                var point = new Vector3(BitConverter.ToSingle(data, at),
                    BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
                if (!point.IsFinite()) return null;
                // COLL triangle order is opposite to the rendered PCM order.
                faces.Add(GameSpace.ToGodot(point));
            }
        }
        if (faces.Count == 0) return null;
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces.ToArray());
        return shape;
    }

    private static int AddPropCollision(Node3D root, GameAssets assets, WorldIndex world)
    {
        int count = 0;
        var shapes = new Dictionary<GameEntry, ConcavePolygonShape3D?>();
        foreach (var ((pcm, part, _), poses) in world.Props)
        {
            if (assets.Find(pcm.Entry, 24, pcm.MeshHash(part)) is not { } entry) continue;
            if (!shapes.TryGetValue(entry, out var shape))
            {
                shapes[entry] = shape = ReadCollision(entry.ReadBytes(16 * 1024 * 1024));
                if (shape == null) GD.PushWarning($"[NYC] Invalid COLL data for {entry.Name}.");
            }
            if (shape == null) continue;
            foreach (var pose in poses)
            {
                var body = new StaticBody3D { Transform = pose };
                body.AddChild(new CollisionShape3D { Shape = shape });
                root.AddChild(body);
                ++count;
            }
        }
        return count;
    }
}
