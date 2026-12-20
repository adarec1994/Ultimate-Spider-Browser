using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Models;

internal enum GateKind { Enter = 1, WallJump, Land, Grab, Platform, Hoop }
internal record struct Gate(GateKind Kind, Vector3 Center, float Radius, Vector3 Normal);
internal record Course(int Id, int Tier, Vector3 Spawn, Gate[] Gates, float[] Times, Vector3[] Rival, float RivalSpeed = 0)
{
    internal bool Storm => Rival.Length > 0;
    internal int Medal(float seconds) => seconds <= 0 ? 0 : Times.Count(limit => seconds <= limit);
}

internal static class CityCourses
{
    internal static (Dictionary<int, Course> Tricks, Dictionary<int, Course> Storm) Read(GameAssets assets)
    {
        Dictionary<int, Course> tricks = [], storm = [];
        float[] speeds = StormSpeeds(assets);
        foreach (var entry in assets.Resources)
        {
            if (entry.Type != 16 || !assets.Mount.HashNames.TryGetValue(entry.Hash, out string? name)) continue;
            bool trick = name.Length == 15 && name.EndsWith("_TRICK_RACE00", StringComparison.OrdinalIgnoreCase);
            if (!trick && !name.StartsWith("STORM_RACE0", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                byte[] bytes = entry.ReadBytes(64 * 1024);
                var course = trick ? ReadTrick(bytes) : ReadStorm(assets, entry, name, bytes, speeds);
                if (course != null && course.Gates.Length != 0)
                    (trick ? tricks : storm).TryAdd(course.Id, course);
            }
            catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException)
            {
                GD.PushWarning($"Skipping {name}: {e.Message}");
            }
        }
        GD.Print($"[NYC] {tricks.Count} trick courses ({tricks.Values.Sum(c => c.Gates.Length)} gates), {storm.Count} Storm courses.");
        return (tricks, storm);
    }

    private static Vector3 Point(byte[] b, int p) => GameSpace.ToGodot(new Vector3(
        BitConverter.ToSingle(b, p), BitConverter.ToSingle(b, p+4), BitConverter.ToSingle(b, p+8)));

    private static Course? ReadTrick(byte[] b)
    {
        int end = b.AsSpan().IndexOf("trick_race_data"u8);
        if (end is not (1628 or 1576 or 1256)) return null;
        float F(int p) => BitConverter.ToSingle(b, p);
        int stride = end == 1256 ? 24 : 36;
        int first = end - 16 * stride;
        int data = first - (end == 1628 ? 72 : 44);
        int tier = (int)F(data + (end == 1628 ? 20 : 16));
        if (tier is < 0 or > 3) return null;
        List<Gate> gates = [];
        for (int p = first; p < end; p += stride)
        {
            int kind = (int)F(p);
            if (kind == 0) continue;
            float radius = F(p + stride - 4);
            Vector3 center = Point(b, p + 4);
            if (kind is < 1 or > 6 || !center.IsFinite() || !(radius > 0)) return null;
            Vector3 normal = kind == 6 ? (Point(b, p + 16) - center).Normalized() : Vector3.Zero;
            gates.Add(new((GateKind)kind, center, radius, normal));
        }
        return new((int)F(data), tier, Point(b, data + 4), gates.ToArray(),
            [F(first-20), F(first-16), F(first-12), F(first-8)], []);
    }

    private static float[] StormSpeeds(GameAssets assets)
    {
        float[] defaults = [19, 22, 27, 32, 38];
        uint hash = GameAssets.Hash("LM_STORM_RACES");
        var script = assets.Resources.FirstOrDefault(e => e.Type == 15 && e.Hash == hash);
        if (script == null) return defaults;
        var b = script.ReadBytes(1024 * 1024);
        float Number(int at) => BitConverter.Int32BitsToSingle(
            (BitConverter.ToUInt16(b, at) << 16) | BitConverter.ToUInt16(b, at + 2));
        ReadOnlySpan<byte> store = [4, 57, 4, 0, 8, 28, 8, 0, 20, 0];
        for (int first = 0; first <= b.Length - 110; first += 2)
        {
            if (b[first] != 1 || b[first+1] != 29 || !b.AsSpan(first + 12, 10).SequenceEqual(store)) continue;
            float[] values = new float[5];
            for (int i = 0; i < values.Length; ++i)
            {
                int p = first + i * 22;
                if (BitConverter.ToUInt16(b, p) != 0x1d01 || BitConverter.ToUInt16(b, p+6) != 0x1d01 ||
                    Number(p+8) != i || !b.AsSpan(p+12, 10).SequenceEqual(store)) break;
                values[i] = Number(p+2);
                if (i == 4 && values.All(x => x is > 0 and < 100)) return values;
            }
        }
        return defaults;
    }

    private static Course? ReadStorm(GameAssets assets, GameEntry entry, string name, byte[] b, float[] speeds)
    {
        int stage = name == "STORM_RACE000" ? 0 : name[^1] - '0' + 1;
        int key = b.AsSpan().IndexOf("lm_storm_races_data"u8);
        if (stage is < 0 or > 4 || key < 1084) return null;
        int start = key + "lm_storm_races_data".Length + 1;
        int stop = Array.IndexOf(b, (byte)0, start);
        if (stop <= start) return null;
        string path = Encoding.ASCII.GetString(b, start, stop - start);
        if (assets.Find(entry, 46, GameAssets.Hash(path)) is not { } route) return null;
        byte[] graph = route.ReadBytes(1024 * 1024);
        int I(int p) => BitConverter.ToInt32(graph, p);
        int count = I(12);
        if (count is < 2 or > 4096) return null;
        List<Vector3> rival = [Point(b, 720)];
        for (int p = 52 + count * 4; p <= graph.Length-52 && rival.Count <= count; p += 4)
        {
            if (I(p+28) is not (1 or 2) || I(p+36) != I(p+28) || I(p+44) != -1) continue;
            rival.Add(Point(graph, p));
            p += 48;
        }
        if (rival.Count != count + 1) return null;
        List<Gate> gates = [];
        for (int p = 764; p < 1084; p += 20)
            if (BitConverter.ToSingle(b, p) == 1)
                gates.Add(new(GateKind.Enter, Point(b, p+4), BitConverter.ToSingle(b, p+16), Vector3.Zero));
        return new(stage, Math.Max(stage-1, 0), Point(b, 704), gates.ToArray(), [], rival.ToArray(), speeds[stage]);
    }
}
