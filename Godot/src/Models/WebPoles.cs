using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal static class WebPoles
{
    private const uint EntityTag = 0x7ACE5BAD, Pole = 0x8080;
    private const int Group = 5, Members = 0x130, Placed = 0xD4, Hung = 0xDC, LineSize = 144, LineIndex = 66, LineEnds = 104, PoseSize = 64;

    internal readonly record struct Arm(Vector3 Tip, Vector3 Stem, Vector3 Foot);

    public static List<Arm> Read(IEnumerable<byte[]> scenes)
    {
        var arms = new List<Arm>();
        foreach (byte[] data in scenes)
            foreach (var (start, end, body) in Groups(data))
            {
                int last = 0;
                var lines = new List<(Vector3 Tip, Vector3 Stem)>();
                int poses = body + Members + PoseSize * BitConverter.ToUInt16(data, body + Placed), count = BitConverter.ToUInt16(data, body + Hung);
                for (int at = body + 16; at <= end - LineSize; at += 16)
                {
                    if (BitConverter.ToUInt32(data, at) != EntityTag || BitConverter.ToUInt32(data, at + 4) != Pole) continue;
                    int index = BitConverter.ToUInt16(data, at + LineIndex);
                    if (index >= count || Pose(data, poses + PoseSize * index) is not { } member) continue;
                    lines.Add((member * Point(data, at + LineEnds), member * Point(data, at + LineEnds + 12)));
                    last = at + LineSize;
                }
                if (lines.Count == 0) continue;
                Transform3D? found = null;
                for (int at = end - PoseSize; found == null && at >= last; at -= 4) found = Pose(data, at);
                if (found is not { } place) continue;
                foreach (var (tip, stem) in lines)
                    arms.Add(new Arm(GameSpace.ToGodot(place * tip), GameSpace.ToGodot(place * stem), GameSpace.ToGodot(place.Origin)));
            }
        return arms;
    }

    private static Vector3 Point(byte[] data, int at) =>
        new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));

    private static Transform3D? Pose(byte[] data, int at)
    {
        for (int row = 0; row < 4; ++row)
            if (MathF.Abs(BitConverter.ToSingle(data, at + 16 * row + 12) - (row == 3 ? 1f : 0f)) > 0.01f) return null;
        var pose = new Transform3D(Point(data, at), Point(data, at + 16), Point(data, at + 32), Point(data, at + 48));
        bool straight = MathF.Abs(pose.Basis.X.Length() - 1f) < 0.1f && MathF.Abs(pose.Basis.Y.Length() - 1f) < 0.1f && MathF.Abs(pose.Basis.Z.Length() - 1f) < 0.1f;
        return straight && pose.Origin.LengthSquared() < 1e10f ? pose : null;
    }

    private static IEnumerable<(int Start, int End, int Body)> Groups(byte[] data)
    {
        uint Word(int at) => at >= 0 && at <= data.Length - 4 ? BitConverter.ToUInt32(data, at) : uint.MaxValue;
        static int Align(int at, int to) => (at + to - 1) & -to;
        int next = 4;
        uint kind = Word(0);
        if (kind == 13)
        {
            if (Word(4) > 100000) yield break;
            next = Align(8, 16) + (int)Word(4) * 0x30;
            kind = Word(next);
            next += 4;
        }
        if (kind != 0) yield break;
        uint runs = Word(next + 4);
        next += 8;
        for (uint run = 0; run < runs && runs <= 10000; ++run)
        {
            uint entities = Word(next);
            next += 4;
            if (entities > 100000) yield break;
            int head = 0;
            for (uint i = 0; i < entities; ++i)
            {
                uint size = Word(next);
                next = Align(next + 4, 16);
                if (size == 0 || size > data.Length - next) yield break;
                if (i == 0) head = next;
                int body = i == 0 ? next + 16 : next, end = next + (int)size;
                if (BitConverter.ToUInt16(data, head + 12) == Group && body + Members < end) yield return (next, end, body);
                next = Align(end, 4);
                uint regions = Word(next);
                if (regions > 100000) yield break;
                next = Align(next + 4, 8) + (int)regions * 32;
            }
        }
    }
}
