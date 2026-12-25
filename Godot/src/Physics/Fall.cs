using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Physics;

internal sealed record Fall(string State, uint Category, string Clip, float Force, float Rise, float Keep, float Aside, bool Cold, Fall.Exit[] Exits)
{
    internal readonly record struct Now(float Age, float Hips, bool Rests, float Plight, float Played = 0f)
    {
        internal float? this[int question] => question switch
        {
            0x36 => Plight,
            0x5B => Age,
            0x5D => Played,
            0x79 => Hips - 0.25f,
            0x81 => Rests ? 1f : 0f,
            _ => null
        };
    }

    internal sealed record Exit(string Target, (int Question, float Low, float High)[] When);

    public string? Next(in Now now)
    {
        foreach (var exit in Exits)
        {
            bool met = exit.When.Length > 0;
            foreach (var (question, low, high) in exit.When)
                if (now[question] is not { } value || value < low || value > high) met = false;
            if (met) return exit.Target;
        }
        return null;
    }

    public Vector3 Push(Vector3 way)
    {
        var push = way.IsZeroApprox() ? Vector3.Zero : way.Normalized() * Force;
        if (Rise != 0f) push.Y = Rise;
        return Aside == 0f ? push : push.Rotated(Vector3.Up, Aside);
    }

    public static Dictionary<uint, Fall> Read(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var falls = new Dictionary<uint, Fall>();
        foreach (var fall in States(data, names).Values) falls.TryAdd(fall.Category, fall);
        return falls;
    }

    public static Dictionary<string, Fall> States(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        const float Usual = 10f;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Number(int at) => BitConverter.ToSingle(data, at);
        bool Record(int at) => Word(at) is 0x212 or 0x213 && Word(at + 4) > 0xFFFF && names.ContainsKey(Word(at + 4));
        var starts = new List<int>();
        for (int at = 0; at <= data.Length - 24; at += 4)
            if (Record(at)) starts.Add(at);
        int End(int i, int most) => i + 1 < starts.Count ? starts[i + 1] : Math.Min(data.Length - 12, starts[i] + most);
        var states = starts.Where(at => Word(at) == 0x212).Select(at => Word(at + 4)).ToHashSet();
        var numbers = new Dictionary<uint, Dictionary<uint, float>>();
        for (int i = 0; i < starts.Count; ++i)
            if (Word(starts[i]) == 0x213) numbers.TryAdd(Word(starts[i] + 4), Numbers(data, starts[i], End(i, 800)));
        var falls = new Dictionary<string, Fall>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < starts.Count; ++i)
        {
            int start = starts[i], end = End(i, 400);
            if (Word(start) != 0x212 || (Word(start + 12) & 0x800) == 0) continue;
            uint kind = Word(start + 8);
            var exits = new List<Exit>();
            for (int at = start + 24; at < end - 12; at += 4)
            {
                if (!states.Contains(Word(at))) continue;
                var when = new List<(int, float, float)>();
                int next = at + 4;
                for (; next <= end - 12 && !states.Contains(Word(next)); )
                {
                    if (Word(next) is > 0 and < 200 && Word(next + 4) is 0 or > 0xFFFF && Word(next + 8) is 0 or > 0xFFFF && Word(next + 8) != 0xCDCDCD01 && Number(next + 4) <= Number(next + 8))
                    {
                        when.Add(((int)Word(next), Number(next + 4), Number(next + 8)));
                        next += 12;
                    }
                    else if (when.Count > 0) break;
                    else next += 4;
                }
                exits.Add(new(names[Word(at)], [.. when]));
                at = next - 4;
            }
            Dictionary<uint, float> own = Numbers(data, start, end), all = numbers.GetValueOrDefault(kind) ?? [];
            float Given(string name, float usual) => GameAssets.Hash(name) is var key && own.TryGetValue(key, out float mine) ? mine : all.GetValueOrDefault(key, usual);
            falls.TryAdd(names[Word(start + 4)], new(names[Word(start + 4)], kind, names.GetValueOrDefault(Word(start + 20), ""), Given("force_scale", 0f), Given("force_y", Usual),
                Given("velocity_left_c", 1f), Mathf.DegToRad(Given("rotate_xz_ang", 0f)), (Word(start + 12) & 0x2000) != 0, [.. exits]));
        }
        return falls;
    }

    private static Dictionary<uint, float> Numbers(byte[] data, int from, int end)
    {
        const uint Block = 0x1C001ACE, Filled = 0xCDCDCD01;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var found = new Dictionary<uint, float>();
        for (int at = from; at <= end - 32; at += 4)
        {
            if (Word(at) != Block || Word(at + 4) != Filled || Word(at + 12) is 0 or > 16 || Word(at + 20) != Word(at + 12)) continue;
            int count = (int)Word(at + 12), first = at + 32 + 4 * count;
            for (int k = 0; k < count && first + 12 * k <= end - 12; ++k)
                found.TryAdd(Word(first + 12 * k + 8), Word(first + 12 * k + 4) == 0 ? BitConverter.ToSingle(data, first + 12 * k) : (int)Word(first + 12 * k));
            break;
        }
        return found;
    }
}
