using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal readonly record struct Steering(float Most, float Gains, float Loses, float Bends, float Looks, float Turns, bool Strafes, float Sinks = 0f)
{
    public static Steering? Of(uint kind) => kind switch
    {
        0x1FA => new(50f, 20f, 30f, 0.3f, 0.3f, 10f, true),
        0x1EC => new(50f, 16f, 10f, 0.3f, 0.3f, 10f, true, 3f),
        0x1EF => new(1000f, 32f, 64f, 0.15f, 0.25f, 10f, true),
        0x1FE => new(1000f, 8f, 8f, 0.15f, 0.15f, 10f, true),
        _ => null
    };

    public Steering With(string name, float value) => name.ToLowerInvariant() switch
    {
        "move_speed_max" => this with { Most = value },
        "move_acceleration" => this with { Gains = value },
        "move_deceleration" => this with { Loses = value },
        "move_turn_percent" => this with { Bends = value },
        "face_turn_percent" => this with { Looks = value },
        "turn_rate" => this with { Turns = value },
        "allow_strafe" => this with { Strafes = value != 0f },
        "falling_speed" => this with { Sinks = value },
        _ => this
    };
}

internal sealed record Flight(string State, Steering Steering, Flight.Rule[] Rules)
{
    internal readonly record struct Rule(string To, (uint What, float From, float To)[] When);

    public static Dictionary<string, Flight> Read(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        const uint State = 0x212, Filled = 0xCDCDCD01;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        var starts = new List<int>();
        for (int at = 0; at <= data.Length - 24; at += 4)
            if (Word(at) == State && Word(at + 4) > 0xFFFF && names.ContainsKey(Word(at + 4))) starts.Add(at);
        var states = starts.Select(s => Word(s + 4)).ToHashSet();
        var numbers = new MoveNumbers(data, names);
        var found = new Dictionary<string, Flight>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < starts.Count; ++i)
        {
            int start = starts[i], end = i + 1 < starts.Count ? starts[i + 1] : Math.Min(data.Length, start + 2000);
            if (end < start + 88 || Steering.Of(Word(start + 84)) is not { } steering) continue;
            var own = numbers.At(start, out int at);
            foreach (var (name, value) in numbers.Of(Word(start + 8)).Concat(own)) steering = steering.With(name, value);
            var rules = new List<Rule>();
            while (at <= end - 44 && rules.Count < Word(start + 44))
            {
                uint count = Word(at);
                if (count is 0 or > 8 || Word(at + 8) != count || Word(at + 12) != Filled || !states.Contains(Word(at + 24)))
                {
                    at += 4;
                    continue;
                }
                int first = at + 32 + 4 * (int)count;
                rules.Add(new(names[Word(at + 24)], [.. Enumerable.Range(0, (int)count).Select(k => (Word(first + 12 * k), Real(first + 12 * k + 4), Real(first + 12 * k + 8)))]));
                at = first + 12 * (int)count;
            }
            found.TryAdd(names[Word(start + 4)], new(names[Word(start + 4)], steering, [.. rules]));
        }
        return found;
    }
}

internal sealed class MoveNumbers
{
    private const uint Kind = 0x213, Block = 0x1C001ACE;
    private readonly byte[] _data;
    private readonly IReadOnlyDictionary<uint, string> _names;
    private readonly Dictionary<uint, (string, float)[]> _kinds = [];

    public MoveNumbers(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        (_data, _names) = (data, names);
        for (int at = 0; at <= data.Length - 148; at += 4)
            if (Word(at) == Kind && Word(at + 4) > 0xFFFF && names.ContainsKey(Word(at + 4)) && Read(at + 128, out _) is { Length: > 0 } all) _kinds.TryAdd(Word(at + 4), all);
    }

    private uint Word(int at) => BitConverter.ToUInt32(_data, at);

    public (string Name, float Value)[] Of(uint category) => _kinds.GetValueOrDefault(category, []);

    public (string Name, float Value)[] At(int state, out int rest) => Read(state + 92, out rest);

    public float? Find(int state, string name)
    {
        foreach (var numbers in new[] { At(state, out _), Of(Word(state + 8)) })
            foreach (var (what, value) in numbers)
                if (what.Equals(name, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }

    private (string, float)[] Read(int at, out int rest)
    {
        rest = at - 4;
        if (at > _data.Length - 20 || Word(at) != Block || Word(at + 12) is not (> 0 and < 64 and var count) || at + 32 + 16 * (int)count > _data.Length) return [];
        var found = new List<(string, float)>();
        rest = at + 32 + 4 * (int)count;
        for (int k = 0; k < count; ++k, rest += 12)
            if (_names.TryGetValue(Word(rest + 8), out var name)) found.Add((name, Word(rest + 4) == 0 ? BitConverter.ToSingle(_data, rest) : (int)Word(rest)));
        return [.. found];
    }
}
