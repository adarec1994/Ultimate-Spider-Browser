using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal sealed class MoveRules
{
    public const uint Plight = 0x36, Since = 0x5B, Moment = 0x5C, Share = 0x5D, Left = 0x68, Upward = 0x77, Height = 0x79, Soon = 0x7A, Rests = 0x81, Aside = 0x20, Fists = 0x34,
        Speed = 0, Leans = 0x70, Climbs = 0x74, Off = 0x7E;

    private readonly record struct Rule(string To, uint Asked, (uint What, float From, float To)[] When)
    {
        public bool Holds(Func<uint, float> reading) => Array.TrueForAll(When, w => reading(w.What) is var now && now >= w.From && now <= w.To);
    }

    private sealed record Ways(Rule[] Alone, Rule[] Asked, Rule[] First, Ways[] Shared);

    private readonly Dictionary<uint, Ways> _states = [], _kinds = [];

    public MoveRules() { }

    public MoveRules(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        const uint Layer = 0x1E4, State = 0x212, Kind = 0x213, Group = 0x215, Filled = 0xCDCDCD01;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        var starts = new List<int>();
        var states = new HashSet<uint>();
        for (int at = 0; at <= data.Length - 60; at += 4)
        {
            bool named = Word(at + 4) > 0xFFFF && names.ContainsKey(Word(at + 4));
            bool layer = Word(at) == Layer && Word(at + 4) == 0 && Word(at + 8) == Word(at + 16) && Word(at + 20) == Filled && Word(at + 24) == 0 && Word(at + 28) == Word(at + 36);
            if (!layer && !(named && Word(at) is State or Kind) && !(Word(at) == Group && starts.Count > 0 && Word(at + 4) == 0)) continue;
            starts.Add(at);
            if (Word(at) == State) states.Add(Word(at + 4));
        }
        for (int i = 0; i < starts.Count; ++i)
        {
            if (Word(starts[i]) != Layer) continue;
            int next = i + 1;
            while (next < starts.Count && Word(starts[next]) != Layer) ++next;
            var groups = new List<Ways>();
            for (int k = i + 1; k < next; ++k)
                if (Word(starts[k]) == Group) groups.Add(Read(k, groups));
            for (int k = i + 1; k < next; ++k)
                if (Word(starts[k]) is State or Kind) (Word(starts[k]) == State ? _states : _kinds).TryAdd(Word(starts[k] + 4), Read(k, groups));
        }

        Ways Read(int number, List<Ways> groups)
        {
            int start = starts[number], end = number + 1 < starts.Count ? starts[number + 1] : Math.Min(data.Length, start + 2000);
            uint what = Word(start);
            int place = start + (what == State ? 28 : what == Kind ? 48 : 8), shares = (int)Word(place), more = 16;
            uint alone = Word(place + more), asked = Word(place + more + 20), first = what == Kind ? Word(place + more + 40) : 0;
            place = start + (what == State ? 88 : what == Kind ? 124 : 64);
            if (what != Group && place + 24 < end && Word(place + 4) == 0x1C001ACE) place += 36 + 16 * (int)Word(place + 16);
            var shared = new List<Ways>();
            for (int k = 0; k < shares && k < 16 && place < end; ++k, place += 4)
                if (Word(place) < groups.Count) shared.Add(groups[(int)Word(place)]);
            return new(Some(alone, 32), Some(asked, what == Kind ? 40 : 36), Some(first, 40), [.. shared]);

            Rule[] Some(uint count, int head)
            {
                var found = new List<Rule>();
                while (found.Count < count && count <= 64 && place <= end - 32)
                {
                    int many = (int)Word(place), conditions = place + head + 4 * many;
                    if (many is < 0 or > 8 || Word(place + 8) != many || Word(place + 12) != Filled || Word(place + 16) != 0 || Word(place + 20) != 0 ||
                        !states.Contains(Word(place + 24)) || many == 0 && Word(place + 4) != 0 || conditions + 12 * many > data.Length)
                    {
                        place += 4;
                        continue;
                    }
                    var when = new (uint, float, float)[many];
                    for (int k = 0; k < many; ++k) when[k] = (Word(conditions + 12 * k), Real(conditions + 12 * k + 4), Real(conditions + 12 * k + 8));
                    found.Add(new(names[Word(place + 24)], head > 32 ? Word(place + 32) : 0u, when));
                    place = conditions + 12 * many;
                }
                return [.. found];
            }
        }
    }

    public MoveRules With(MoveRules other, Func<uint, bool> wanted)
    {
        foreach (var (mine, theirs) in new[] { (_states, other._states), (_kinds, other._kinds) })
            foreach (var (name, ways) in theirs)
                if (wanted(name)) mine.TryAdd(name, ways);
        return this;
    }

    public string? Next(Move move, Func<uint, float> reading) => Next(Models.GameAssets.Hash(move.State), move.Kind, reading);

    public string? Next(uint state, uint kind, Func<uint, float> reading)
    {
        foreach (var leads in Of(state, kind))
            if (Among(leads, l => l.Alone, r => r.When.Length > 0 && r.Holds(reading)) is { } to) return to;
        return null;
    }

    private static string? Among(Ways leads, Func<Ways, Rule[]> which, Func<Rule, bool> holds)
    {
        foreach (var rule in which(leads)) if (holds(rule)) return rule.To;
        for (int i = leads.Shared.Length - 1; i >= 0; --i)
            if (Among(leads.Shared[i], which, holds) is { } to) return to;
        return null;
    }

    public string? Asked(Move move, uint category, Func<uint, float> reading) => Asked(Models.GameAssets.Hash(move.State), move.Kind, category, reading);

    public string? Asked(uint state, uint kind, uint category, Func<uint, float> reading)
    {
        foreach (var leads in Of(state, kind))
            if (Among(leads, l => l.Asked, r => r.Asked == category && r.Holds(reading)) is { } to) return to;
        return null;
    }

    public string? First(uint category, Func<uint, float> reading)
    {
        if (_kinds.TryGetValue(category, out var leads))
            foreach (var rule in leads.First)
                if (rule.Holds(reading)) return rule.To;
        return null;
    }

    public string? First(uint category, uint from, Func<uint, float> reading)
    {
        if (_kinds.TryGetValue(category, out var leads))
            foreach (var rule in leads.First)
                if ((rule.Asked == 0 || rule.Asked == from) && rule.Holds(reading)) return rule.To;
        return null;
    }

    public string? Begins(uint category) => First(category, _ => float.NaN);

    public IEnumerable<string> Onward(string state) =>
        _states.TryGetValue(Models.GameAssets.Hash(state), out var own) ? Array.ConvertAll(Array.FindAll(own.Alone, r => r.When.Length > 0), r => r.To) : [];

    public IEnumerable<string> Asking(string state, params uint[] numbers) =>
        _states.TryGetValue(Models.GameAssets.Hash(state), out var own) ? Array.ConvertAll(Array.FindAll(own.Alone, r => Array.Exists(r.When, w => Array.IndexOf(numbers, w.What) >= 0)), r => r.To) : [];

    public bool Leads(Move move)
    {
        foreach (var leads in Of(Models.GameAssets.Hash(move.State), move.Kind)) if (Among(leads, l => l.Alone, _ => true) != null) return true;
        return false;
    }

    private IEnumerable<Ways> Of(uint state, uint kind)
    {
        if (_states.TryGetValue(state, out var own)) yield return own;
        if (_kinds.TryGetValue(kind, out var all)) yield return all;
    }

    internal string Tell(string name)
    {
        uint hash = Models.GameAssets.Hash(name);
        static string Of(Rule[] rules) => string.Join(" | ", Array.ConvertAll(rules, r => $"{r.To}{(r.Asked != 0 ? $" for {r.Asked:X}" : "")} {string.Join(" & ", Array.ConvertAll(r.When, w => $"{w.What:X} {w.From:0.##}..{w.To:0.##}"))}"));
        var found = _states.GetValueOrDefault(hash) ?? _kinds.GetValueOrDefault(hash);
        return found == null ? "" : $"{name}: {Of(found.Alone)} / {Of(found.Asked)} / {Of(found.First)}" + string.Concat(Array.ConvertAll(found.Shared, g => $" + {Of(g.Alone)} / {Of(g.Asked)}"));
    }
}
