using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal TokenGame? Tokens { get; private set; }
    internal bool FreshTokens { get; set; }
    public bool RaceInput(string command) => Tokens?.Command(command) == true;
    public void RaceWallJump(Vector3 position) => Tokens?.WallJump(position);

    private int AddTokens(Node3D root, GameAssets assets, WorldIndex world)
    {
        if (!world.Shared.TryGetValue("TOKENS", out var pcm) ||
            assets.Find(pcm.Entry, 44, GameAssets.Hash(WorldIndex.Arena)) is not { } entry) return 0;
        string[] types = ["landmark", "comic", "secret", "mission", "race", "venom", "combat", "health", "js_race"];
        var groups = types.Select(_ => new List<TokenSite>()).ToArray();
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
                groups[type].Add(new TokenSite(BitConverter.ToUInt16(data, at+36), type,
                    BitConverter.ToInt32(data, at+32), GameSpace.ToGodot(point),
                    size > 0 && size < data.Length-at-48 ? System.Text.Encoding.ASCII.GetString(data, at+48, size) : ""));
            at += 48;
            if (size < 0 || size > data.Length-at) throw new InvalidDataException("Invalid token name.");
            if (size > 0) at = (at+size+4) & ~3;
        }
        if (!Engine.IsEditorHint() && PlayAsSpiderMan && BuildCollision)
        {
            Tokens = new TokenGame { Name = "Activity", ProcessPhysicsPriority = 10 };
            root.AddChild(Tokens);
            Tokens.Setup(assets, pcm.Entry, groups.SelectMany(g => g), FreshTokens);
            FreshTokens = false;
        }
        for (int i=0; i<groups.Length; ++i)
        {
            if (groups[i].Count == 0) continue;
            string name = "token_" + types[i];
            foreach (var mesh in TokenArt(assets, pcm, name, (int)Detail))
            {
                if (Tokens != null) Tokens.AddIcons(i, mesh);
                else AddInstances(root, mesh, name, groups[i].Select(site =>
                    new Transform3D(Basis.Identity, site.Position)).ToList());
            }
        }
        return groups.Sum(g => g.Count);
    }

    internal static List<ArrayMesh> TokenArt(GameAssets assets, PcmReader pcm, string name, int detail)
    {
        var batch = new WorldBatch(detail);
        pcm.Emit(batch, pcm.WorldParts[0], 3, new Vector2(0, CityWorld.TokenRange));
        var meshes = batch.Finish(name);
        var image = assets.ResolveTexture(pcm.Entry, name);
        foreach (var mesh in meshes)
            for (int j=0; j<mesh.GetSurfaceCount(); ++j)
            {
                if (mesh.SurfaceGetName(j) != "image" || image == null) continue;
                var mat = (ShaderMaterial)mesh.SurfaceGetMaterial(j).Duplicate();
                mesh.SurfaceSetMaterial(j, mat);
                mat.SetShaderParameter("diffuse", image);
                mat.SetShaderParameter("has_texture", true);
            }
        return meshes.ToList();
    }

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
                faces.Add(GameSpace.ToGodot(point));
            }
        }
        if (faces.Count == 0) return null;
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces.ToArray());
        return shape;
    }

    private static ConcavePolygonShape3D? PropCollision(GameAssets assets, PcmReader pcm, int part,
        Transform3D mount, Dictionary<GameEntry, ConcavePolygonShape3D?> cache)
    {
        if (assets.Find(pcm.Entry, 24, pcm.MeshHash(part)) is not { } entry) return null;
        if (cache.TryGetValue(entry, out var shape)) return shape;
        shape = ReadCollision(entry.ReadBytes(16 * 1024 * 1024));
        if (shape == null) GD.PushWarning($"[NYC] Invalid COLL data for {entry.Name}.");
        else
        {
            shape.ResourceName = entry.Name;
            if (mount != Transform3D.Identity)
                shape.SetFaces(shape.GetFaces().Select(p => mount * p).ToArray());
        }
        cache[entry] = shape;
        return shape;
    }

    private int PlaceCollision(Node3D root, ConcavePolygonShape3D shape, List<Transform3D> poses, string? source, uint more = 0,
        WorldIndex.Look? look = null, (PcmReader Pcm, int Part)? piece = null)
    {
        string model = shape.ResourceName;
        bool fixture = model.Contains("TRAFFICLIGHT", StringComparison.OrdinalIgnoreCase)
            || model.Contains("STREETLAMP", StringComparison.OrdinalIgnoreCase)
            || model is "LAMPA" or "LAMPC" or "LAMPD" or "LAMPE";
        foreach (var pose in poses)
        {
            var body = new StaticBody3D { Transform = pose, CollisionLayer = (fixture ? 4u : BoxWorld.Solid) | more };
            body.AddChild(new CollisionShape3D { Shape = shape });
            root.AddChild(body);
            if (source != null) _damage?.Register(source, pose, body, shape, look);
            if (piece is { } named) Stands(named, look, pose, body);
        }
        return poses.Count;
    }
}
