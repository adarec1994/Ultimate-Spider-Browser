using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Scenes;

internal sealed class SceneLips
{
    private readonly float[] _weights;
    private readonly int _channels, _frames, _rate;

    private SceneLips(float[] weights, int channels, int frames, int rate) => (_weights, _channels, _frames, _rate) = (weights, channels, frames, rate);

    public static SceneLips? Read(byte[] data)
    {
        const int Head = 24;
        if (data.Length < Head) return null;
        int channels = 15, frames = BitConverter.ToInt32(data, 8), rate = BitConverter.ToInt32(data, 12);
        if (frames <= 0 || rate <= 0 || Head + (long)frames * channels * 4 > data.Length) return null;
        var weights = new float[frames * channels];
        Buffer.BlockCopy(data, Head, weights, 0, weights.Length * 4);
        return new SceneLips(weights, channels, frames, rate);
    }

    public bool At(float time, List<(int Shape, float Weight)> shapes)
    {
        int frame = (int)(_rate * time);
        if (frame >= _frames) return false;
        for (int channel = 0; channel < _channels; ++channel)
            if (_weights[frame * _channels + channel] is not 0f and var weight) shapes.Add((channel + 1, weight));
        return true;
    }
}

internal sealed class FaceShapes
{
    internal readonly record struct Run(int First, Vector3[] Moves);

    internal sealed record Section(Vector3[] Rest, Run[][] Shapes);

    public Section[] Sections { get; }

    private FaceShapes(Section[] sections) => Sections = sections;

    public static FaceShapes Read(GameEntry entry)
    {
        const int Record = 136;
        var data = entry.ReadBytes(16 << 20);
        int I(int at) => at >= 0 && at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : throw new InvalidDataException($"{entry.Name} is cut short");
        if (I(0) != 0x204D4350) throw new InvalidDataException($"{entry.Name} holds no shapes");
        var sections = new List<Section>();
        for (int item = 0; item < I(8); ++item)
        {
            int record = I(12) + 12 * item;
            if (I(record) >> 24 != 3) continue;
            int set = I(record + 4), count = I(set + 4), shapes = I(set + 8);
            if (count < 2) continue;
            for (int section = 0; section < I(shapes + 4); ++section)
            {
                Run[] Runs(int shape)
                {
                    int at = I(shapes + 12 * shape + 8) + Record * section;
                    return (I(at + 4) & 1) == 0 ? [] : Unpack(data, I(at + 8), I(at));
                }
                if (Runs(0) is not [var rest]) continue;
                sections.Add(new Section(rest.Moves, [.. Enumerable.Range(0, count).Select(shape => shape == 0 ? [] : Runs(shape))]));
            }
        }
        return new FaceShapes([.. sections]);
    }

    private static Run[] Unpack(byte[] data, int at, int points)
    {
        var runs = new List<Run>();
        for (int point = 0; ;)
        {
            if (at < 0 || at + 4 > data.Length) throw new InvalidDataException("a shape is cut short");
            int changed = BitConverter.ToUInt16(data, at), left = BitConverter.ToUInt16(data, at + 2);
            at += 4;
            if (point + changed > points || at + 12 * changed > data.Length) throw new InvalidDataException("a shape is cut short");
            if (changed > 0)
            {
                var moves = MemoryMarshal.Cast<byte, Vector3>(data.AsSpan(at, 12 * changed)).ToArray();
                for (int i = 0; i < changed; ++i) moves[i] = GameSpace.ToGodot(moves[i]);
                runs.Add(new Run(point, moves));
            }
            at += 12 * changed;
            point += changed + left;
            if (left == 0) return [.. runs];
        }
    }
}

internal sealed class SceneFace
{
    private sealed class Patch(int surface, int from, Vector3[] rest, FaceShapes.Run[][] shapes)
    {
        public readonly int Surface = surface, From = from;
        public readonly Vector3[] Rest = rest, Now = [.. rest];
        public readonly FaceShapes.Run[][] Shapes = shapes;
        public bool Moved;
    }

    private readonly MeshInstance3D _geometry;
    private readonly Mesh _before;
    private readonly ArrayMesh _mesh;
    private readonly List<Patch> _patches;

    private SceneFace(MeshInstance3D geometry, ArrayMesh mesh, List<Patch> patches)
    {
        (_geometry, _before, _mesh, _patches) = (geometry, geometry.Mesh, mesh, patches);
        geometry.Mesh = mesh;
    }

    public static SceneFace? On(Node body, FaceShapes shapes)
    {
        foreach (var geometry in body is MeshInstance3D self ? [self] : body.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            if (geometry.Mesh is not ArrayMesh mesh) continue;
            var patches = new List<Patch>();
            var points = Enumerable.Range(0, mesh.GetSurfaceCount())
                .Select(i => shapes.Sections.Any(s => s.Rest.Length <= mesh.SurfaceGetArrayLen(i)) ? mesh.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array() : []).ToArray();
            foreach (var section in shapes.Sections)
                for (int surface = 0; surface < points.Length; ++surface)
                    if (Find(points[surface], section.Rest) is >= 0 and var at && !patches.Any(p => p.Surface == surface && p.From == at))
                    {
                        patches.Add(new Patch(surface, at, points[surface][at..(at + section.Rest.Length)], section.Shapes));
                        break;
                    }
            if (patches.Count > 0) return new SceneFace(geometry, (ArrayMesh)mesh.Duplicate(), patches);
        }
        return null;
    }

    private static int Find(Vector3[] points, Vector3[] rest)
    {
        const float Near = 0.015f * 0.015f;
        for (int at = 0; at + rest.Length <= points.Length; ++at)
        {
            var place = points[at] - rest[0];
            int same = 1;
            while (same < rest.Length && points[at + same].DistanceSquaredTo(rest[same] + place) <= Near) ++same;
            if (same == rest.Length) return at;
        }
        return -1;
    }

    public void Show(List<(int Shape, float Weight)> shapes)
    {
        foreach (var patch in _patches)
        {
            bool moved = false;
            foreach (var (shape, weight) in shapes)
            {
                if (shape <= 0 || shape >= patch.Shapes.Length || patch.Shapes[shape].Length == 0) continue;
                if (!moved) patch.Rest.CopyTo(patch.Now, 0);
                moved = true;
                foreach (var run in patch.Shapes[shape])
                    for (int i = 0; i < run.Moves.Length; ++i) patch.Now[run.First + i] += run.Moves[i] * weight;
            }
            if (!moved && !patch.Moved) continue;
            patch.Moved = moved;
            _mesh.SurfaceUpdateVertexRegion(patch.Surface, 12 * patch.From, MemoryMarshal.AsBytes(moved ? patch.Now.AsSpan() : patch.Rest).ToArray());
        }
    }

    public void Off()
    {
        if (GodotObject.IsInstanceValid(_geometry) && _geometry.Mesh == _mesh) _geometry.Mesh = _before;
    }
}
