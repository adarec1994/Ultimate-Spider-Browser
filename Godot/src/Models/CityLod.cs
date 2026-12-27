using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class CityLod
{
    private const float Plates = 1.25f, Alike = 0.1f, Small = 5f;

    private readonly List<(PcmReader Pcm, int Part)> _landmarks = [];

    internal static bool Closes(string model, Vector3 at) => Closing.Contains(Place(model, at));

    internal static uint Place(string model, Vector3 at)
    {
        uint place = GameAssets.Hash(model);
        for (int i = 0; i < 3; ++i) place = unchecked((place ^ (uint)Mathf.FloorToInt(at[i] + 0.37f)) * 16777619u);
        return place;
    }

    internal int Boxes { get; }
    internal int Landmarks => _landmarks.Count;

    internal CityLod(Node3D root, WorldIndex index, GameAssets assets, int detail)
    {
        if (index.LowLods == null || detail == 1) return;
        byte[] bytes = index.LowLods.ReadBytes(16 * 1024 * 1024);
        int U16(int p) => BitConverter.ToUInt16(bytes, p);
        int I32(int p) => BitConverter.ToInt32(bytes, p);
        float F32(int p) => BitConverter.ToSingle(bytes, p);
        Vector3 Point(int p) => GameSpace.ToGodot(new Vector3(F32(p), F32(p+4), F32(p+8)));
        void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid CITY_ARENA low LOD table.");
        }
        Require(bytes.Length >= 40);
        int keys = I32(8), groups = U16(28), names = U16(36), cursor = 40 + 72*groups;
        Require(cursor <= keys && keys <= bytes.Length - names*8);
        var box = assets.Resources.First(e => e.Type == 21 && e.Hash == GameAssets.Hash("bldg_box"));
        var reader = new PcmReader(box, assets, true);
        var source = new WorldBatch(detail);
        reader.Emit(source, reader.WorldParts[0], 5);
        var cube = source.Finish("BLDG_BOX").Single();
        for (int group = 0; group < groups; ++group)
        {
            int g = 40 + 72*group, count = U16(g+8);
            Require(cursor <= keys - count * 24);
            if (count == 0) continue;
            var center = (Point(g+12) + Point(g+24) + Point(g+36) + Point(g+48)) * 0.25f;
            var batch = new MultiMesh
            {
                Mesh = cube, TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true, UseCustomData = true, InstanceCount = count
            };
            for (int i=0; i<count; ++i, cursor+=24)
            {
                int color = U16(cursor+12);
                float height = U16(cursor+14) * 0.5f;
                var extent = new Vector3(bytes[cursor+16]*0.5f, height, bytes[cursor+17]*0.5f);
                int heading = bytes[cursor+19] + ((bytes[cursor+18] & 16) << 4);
                var axes = new Basis(Vector3.Up, Mathf.DegToRad(heading)) * Basis.FromScale(extent * 0.98f);
                var transform = new Transform3D(axes, Point(cursor) + Vector3.Up*height);
                Require(transform.IsFinite());
                batch.SetInstanceTransform(i, transform);
                batch.SetInstanceCustomData(i, new Color(center.X, center.Z, 0, 1));
                batch.SetInstanceColor(i, new Color((color & 31)*8/255f,
                    (color >> 5 & 31)*8/255f, (color >> 10 & 31)*8/255f));
            }
            root.AddChild(new MultiMeshInstance3D { Name = $"Block_{group:00}", Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            Boxes += count;
        }
        for (int i=0; i<names; ++i)
            if (I32(keys + i*8 + 4) == 21 && index.Landmarks.TryGetValue((uint)I32(keys + i*8), out var target)) _landmarks.Add(target);
        if (Landmarks != names) GD.PushWarning($"[NYC] Resolved {Landmarks}/{names} landmark LODs.");
    }

    internal void AddLandmarks(Node3D root, WorldIndex index, int detail, float near, float far, Func<int, float> ends)
    {
        if (Landmarks == 0) return;
        var real = new List<(Vector3 Middle, float Radius, float End)>();
        if (detail == 0)
            foreach (var (key, poses) in index.Props)
            {
                float end = ends(key.Reach);
                var (middle, radius) = key.Pcm.Ball(key.Part);
                if (!key.Visible || key.Room || end <= near || radius <= Small) continue;
                foreach (var pose in poses)
                {
                    var place = pose * key.Mount;
                    real.Add((place * middle, radius * place.Basis.Scale.X, end));
                }
            }
        var batch = new WorldBatch(detail);
        foreach (var (pcm, part) in _landmarks)
        {
            uint name = pcm.MeshHash(part);
            if (detail == 0 && BuiltIntoStreets.Contains(name)) continue;
            var (middle, radius) = pcm.Ball(part);
            float slack = Alike * radius;
            batch.From = near;
            foreach (var one in real)
                if (MathF.Abs(one.Radius - radius) < slack && one.Middle.DistanceSquaredTo(middle) < slack * slack) batch.From = MathF.Max(batch.From, one.End);
            string?[] ranges = detail == 0 && StandingFaces.TryGetValue(name, out var told) ? told.Split('/') : [null];
            foreach (string? faces in ranges)
            {
                batch.Keep(faces == null ? null : Convert.FromHexString(faces));
                if (faces != "") pcm.Emit(batch, part, 2);
                batch.From = MathF.Max(batch.From, far);
            }
        }
        batch.DropGround(Plates);
        foreach (var mesh in batch.Finish("Landmarks", merge: true))
            root.AddChild(new MeshInstance3D { Name = "Landmarks", Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }, true);
    }
}
