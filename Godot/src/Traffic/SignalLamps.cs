using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Traffic;

internal sealed class SignalLamps
{
    private const string Pole = "TRAFFICLIGHTA";
    private const uint EntityTag = 0x7ACE5BAD;
    private const int PoseAt = 1760, AxisAt = PoseAt + 76, Size = AxisAt + 4;
    private static readonly Vector3 Bulb = new(6.18f, 8.02f, 0.15f);

    private readonly GameAssets _assets;
    private readonly List<(Transform3D Pose, int Axis)> _poles = [];
    private readonly List<(ShaderMaterial Material, Texture2D?[] Frames, int Axis)> _bulbs = [];
    private readonly Light?[] _shown = new Light?[2];
    public int Count => _poles.Count;
    public (Vector3 Position, int Axis) Overhead(int pole) =>
        (_poles[pole].Pose * GameSpace.ToGodot(Bulb), _poles[pole].Axis);
    public Vector3 Facing(int pole) => -_poles[pole].Pose.Basis.Z.Normalized();
    public int Materials => _bulbs.Count;

    public SignalLamps(GameAssets assets, IEnumerable<byte[]> scenes)
    {
        _assets = assets;
        foreach (byte[] data in scenes)
            for (int p = 0; p <= data.Length - Size; p += 16)
            {
                if (BitConverter.ToUInt32(data, p) != EntityTag || data[p + 8] != 0x66 || data[p + 11] is not (0x80 or 0x90)) continue;
                int axis = BitConverter.ToInt32(data, p + AxisAt);
                Vector3 Row(int r)
                {
                    int at = p + PoseAt + 16 * r;
                    return new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
                }
                var pose = new Transform3D(Row(0), Row(1), Row(2), Row(3));
                if (axis is not (0 or 1) || !pose.IsFinite()) continue;
                _poles.Add((GameSpace.ToGodot(pose), axis));
            }
    }

    public static bool IsBulb(string model, ArrayMesh mesh)
    {
        if (!model.Equals(Pole, StringComparison.OrdinalIgnoreCase)) return false;
        for (int i = 0; i < mesh.GetSurfaceCount(); ++i)
            if (Sequence(mesh.SurfaceGetName(i)) != null) return true;
        return false;
    }

    private static string? Sequence(string surface)
    {
        string name = surface.ToLowerInvariant();
        return name.Contains("trffc_signal") ? "obj_trffc_signal" : name.Contains("trffc_walk") ? "obj_trffc_walk" : null;
    }

    public IEnumerable<(ArrayMesh Mesh, List<Transform3D> Poses)> Split(GameEntry entry, ArrayMesh mesh, List<Transform3D> poses)
    {
        foreach (var group in poses.GroupBy(p => AxisOf(p.Origin)))
        {
            var copy = (ArrayMesh)mesh.Duplicate();
            for (int i = 0; i < copy.GetSurfaceCount(); ++i)
            {
                if (Sequence(mesh.SurfaceGetName(i)) is not { } name || copy.SurfaceGetMaterial(i) is not ShaderMaterial source) continue;
                if (_assets.Find(entry, 8, GameAssets.Hash(name)) is not { } list) continue;
                var frames = Encoding.ASCII.GetString(list.ReadPrefix(4096))
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Select(frame => _assets.ResolveTexture(entry, frame)).ToArray();
                if (frames.Length < 3) continue;
                var material = _assets.Materials.Clone(source);
                copy.SurfaceSetMaterial(i, material);
                _bulbs.Add((material, frames, group.Key));
            }
            yield return (copy, group.ToList());
        }
    }

    private int AxisOf(Vector3 foot)
    {
        int axis = 0;
        float best = float.MaxValue;
        foreach (var (pose, facing) in _poles)
        {
            float distance = pose.Origin.DistanceSquaredTo(foot);
            if (distance < best) (best, axis) = (distance, facing);
        }
        return axis;
    }

    public void Show(TrafficSignals signals)
    {
        for (int axis = 0; axis < 2; ++axis)
        {
            var light = signals.For(axis);
            if (_shown[axis] == light) continue;
            _shown[axis] = light;
            int frame = light switch { Light.Green => 2, Light.Amber => 1, _ => 0 };
            foreach (var (material, frames, facing) in _bulbs)
                if (facing == axis && frames[frame] is { } texture) material.SetShaderParameter("diffuse", texture);
        }
    }
}
