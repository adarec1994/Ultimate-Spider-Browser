using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Combat;

[Flags]
internal enum Manner : uint
{
    None = 0,
    Bounces = 0x400,
    Ends = 0x1000,
    Struck = 0x2000,
    Driven = 0x4000,
    Follows = 0x10000,
    Bounds = 0x80000,
    Wary = 0x800000,
    Blast = 0x40000000,
    Placed = 0x80000000
}

internal sealed record Missile(Manner Flags, float Damage, float Direct, float Radius, float Life, float LifeStray, float Arming, float Bounce, float Rub,
    string Burst, string Flash, string Look, float Speed, float Weight, float Steering, float Lead, float Stray, float Turn, float Thrust, float SteerAfter,
    float ThrustAfter, float Near, string OnBurst, string OnThrow, string OnFly)
{
    private const int Words = 16, Tail = 214;

    public static Missile? Read(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        if (data.Length < 16 + 4 * Tail || BitConverter.ToUInt32(data, 8) is not (0x410 or 0x420)) return null;
        uint Word(int i) => BitConverter.ToUInt32(data, 16 + 4 * i) is var word && word == 0xCDCDCDCD ? 0 : word;
        float Real(int i) => BitConverter.UInt32BitsToSingle(Word(i));
        string Name(int i) => names.GetValueOrDefault(Word(i), "");
        var functions = new Queue<string>(Texts(data).Where(t => t.EndsWith("(item,entity,vector3d,vector3d)", StringComparison.Ordinal)));
        string Called(int block) => (Word(block + Words - 1) & 1) != 0 && functions.TryDequeue(out var name) ? name : "";
        string burst = Called(80);
        Called(96);
        string thrown = Called(112), fly = Word(209) is > 0 and < 64 ? Texts(data).LastOrDefault(t => !t.Contains('(')) ?? "" : "";
        return new Missile((Manner)Word(67), Word(69), Real(70), Real(71), Real(75), Real(76), Real(77), Real(78), Real(79), Name(82), Name(114), Name(174), Real(163), Real(164),
            Real(178), Real(179), Real(180), Real(181) * MathF.PI, Real(182), Real(184), Real(185), Real(197), burst, thrown, fly == "" ? "" : fly + "(entity,entity)");
    }

    private static IEnumerable<string> Texts(byte[] data)
    {
        int from = 16 + 4 * Tail;
        while (from < data.Length)
        {
            int end = from;
            while (end < data.Length && data[end] is >= 0x20 and < 0x7F) end++;
            if (end - from >= 6) yield return Encoding.ASCII.GetString(data, from, end - from);
            from = end + 1;
        }
    }

    public Vector3 Aim(Vector3 from, Vector3 to)
    {
        var way = to - from;
        float speed = MathF.Max(Speed, 0.01f), pull = 9.8f * Weight;
        if (pull <= 0f || Flags.HasFlag(Manner.Driven)) return way.IsZeroApprox() ? Vector3.Zero : way.Normalized() * speed;
        var flat = new Vector3(way.X, 0f, way.Z);
        float along = flat.Length();
        if (along < 0.01f) return Vector3.Up * MathF.CopySign(speed, way.Y);
        float square = speed * speed, root = square * square - pull * (pull * along * along + 2f * way.Y * square);
        float slope = root < 0f ? 1f : (square - MathF.Sqrt(root)) / (pull * along), level = speed / MathF.Sqrt(1f + slope * slope);
        return flat / along * level + Vector3.Up * level * slope;
    }
}
