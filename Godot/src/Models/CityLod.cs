using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

// CITY_ARENA type 40. USM.exe 550420/5274E0 resolve the two vectors.
// 540380 draws groups, 535450 draws boxes, 540250 draws named meshes.
internal static class CityLod
{
    internal static (int Boxes, int Landmarks) Build(Node3D root, WorldIndex index, GameAssets assets, int detail)
    {
        if (index.LowLods == null || detail == 1) return default;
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
        int boxes = 0;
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
                // Reflecting Z reverses yaw, while box extents stay positive.
                var axes = new Basis(Vector3.Up, Mathf.DegToRad(heading)) * Basis.FromScale(extent * 0.98f);
                var transform = new Transform3D(axes, Point(cursor) + Vector3.Up*height);
                Require(transform.IsFinite());
                batch.SetInstanceTransform(i, transform);
                batch.SetInstanceCustomData(i, new Color(center.X, center.Z, 0, 1));
                // USM 5629B0 unpacks the low five bits as red.
                batch.SetInstanceColor(i, new Color((color & 31)*8/255f,
                    (color >> 5 & 31)*8/255f, (color >> 10 & 31)*8/255f));
            }
            root.AddChild(new MultiMeshInstance3D { Name = $"Block_{group:00}", Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            boxes += count;
        }
        var landmarks = new WorldBatch(detail);
        int resolved = 0;
        for (int i=0; i<names; ++i)
        {
            uint hash = (uint)I32(keys + i*8);
            if (I32(keys + i*8 + 4) != 21 || !index.Landmarks.TryGetValue(hash, out var target)) continue;
            target.Pcm.Emit(landmarks, target.Part, 2);
            ++resolved;
        }
        foreach (var mesh in landmarks.Finish("Landmarks"))
            root.AddChild(new MeshInstance3D { Name = "Landmarks", Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }, true);
        if (resolved != names) GD.PushWarning($"[NYC] Resolved {resolved}/{names} landmark LODs.");
        return (boxes, resolved);
    }
}
