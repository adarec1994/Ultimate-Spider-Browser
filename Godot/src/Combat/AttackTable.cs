using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal enum Approach { None = 0, Aim = 2, Range = 3, Step = 4, Leap = 5, Bounce = 6, Pole = 7, Reel = 8, Steer = 9 }

internal enum Style { Blow = 0, Heavy = 2, Web = 4, Bounce = 13, Timed = 16, Pose = 17 }

internal readonly record struct Link(uint Kind, bool Timed, float From, float To);

internal sealed record Cue(uint Push, uint Button, int Wants, float Near, float Far, float Low, float High, int Level, Link[] After);

internal sealed record Habit(string Name, float Reach, float Weight, float Pause)
{
    public Attack? Attack { get; set; }
}

internal sealed record Chain(string Name, Attack[] Hits, float Near, float Far, float From, float Upto, float Weight, float Pause)
{
    public (float From, float To)[] Warnings { get; init; } = [];
}

internal sealed record Attack(uint Category, string Name, string Reaction, string Dodge, float Damage, Style Style, Approach Approach, float Apart,
    float Radius, float Slack, bool Keeps, Cue Cue, string Script = "", int With = 0)
{
    public int[] Arms => With is >= 3 and <= 12 ? [With - 3] : With == 16 ? [0, 1] : [];
    public bool Grips => Name is "Fd_Feed" or "Feed_Loop" or "Feed_Loop_Hack";
    public float Lasts => Style == Style.Timed ? Damage : 0f;
    public bool Harms => Style is not (Style.Timed or Style.Pose) && Damage > 0f || Reaction is not ("" or "INVALID");
    public float Rise { get; init; }
    public float Flings { get; init; }

    private const uint Mark = 0x15badbad, Unset = 0xcdcdcdcd, Record = 0x5E, After = 0x60;

    public static List<Attack> Read(byte[] data, IReadOnlyDictionary<uint, string> names, List<Attack?>? numbered = null)
    {
        var found = new List<Attack>();
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        for (int at = 0; at <= data.Length - 200; at += 4)
        {
            if (Word(at + 24) != Mark) continue;
            if (at >= 4 && Word(at - 4) == Record) numbered?.Add(null);
            if (Word(at + 4) == 0) continue;
            bool poses = Word(at + 32) == Unset;
            float damage = poses ? 0f : Real(at + 32), apart = Real(at + 48), radius = Real(at + 60);
            if (!(damage is >= 0f and <= 10000f) || !(apart is >= 0f and <= 1000f) || !(radius is >= 0f and <= 10f)) continue;
            int count = (int)Math.Min(Word(at + 176), 64);
            var after = new List<Link>(count);
            for (int next = at + 196; after.Count < count && next <= data.Length - 20 && Word(next) != Record;)
            {
                if (Word(next) != After)
                {
                    next += 4;
                    continue;
                }
                after.Add(new Link(Word(next + 4), Word(next + 8) != 0, Real(next + 12), Real(next + 16)));
                next += 20;
            }
            found.Add(new Attack(Word(at + 4), names.GetValueOrDefault(Word(at + 4), ""), poses ? "" : names.GetValueOrDefault(Word(at + 8), ""),
                names.GetValueOrDefault(Word(at + 12), ""), damage, poses ? Style.Pose : (Style)Word(at + 36), (Approach)Word(at + 44), apart, radius, Real(at + 120),
                data[at + 104] == 1, new Cue(Word(at + 132), Word(at + 136), (int)Word(at + 144), Real(at + 156), Real(at + 160), Real(at + 164), Real(at + 168),
                    (int)Word(at + 192), [.. after]), Written(data, at + 196), (int)Word(at + 40)) { Rise = Real(at + 52) is >= -20f and <= 20f and var rise ? rise : 0f });
            if (numbered?.Count > 0 && Word(at - 4) == Record) numbered[^1] = found[^1];
        }
        return found;
    }

    private static string Written(byte[] data, int at)
    {
        int end = at;
        while (end < data.Length && end < at + 48 && (char.IsAsciiLetterOrDigit((char)data[end]) || data[end] == '_')) end++;
        return end >= at + 4 && end < data.Length && data[end] == 0 ? System.Text.Encoding.ASCII.GetString(data, at, end - at) : "";
    }

    public static List<Chain> Chains(byte[] data, IReadOnlyDictionary<uint, string> names, Func<int, Attack?> at)
    {
        var found = new List<Chain>();
        uint Word(int i) => BitConverter.ToUInt32(data, i);
        float Real(int i) => BitConverter.ToSingle(data, i);
        for (int i = 20; i <= data.Length - 48; i += 4)
        {
            uint count = Word(i + 12);
            if (count is 0 or > 200 || Word(i + 20) != count || Word(i + 8) != 0 || (Word(i - 4) & 0xFF) != 1 || Word(i + 36) != 0x7F7FFFFF ||
                !names.TryGetValue(Word(i), out var name) || Word(i) < 0x10000) continue;
            int warnings = (int)Word(i - 16);
            if (warnings != Word(i - 8) || warnings > 200) warnings = 0;
            int start = i + 48 + 16 * warnings;
            if (start + 4 * count > data.Length) continue;
            var hits = new List<Attack>();
            for (int k = 0; k < count; ++k)
                if (at((int)Word(start + 4 * k)) is { } hit) hits.Add(hit);
            if (hits.Count == 0) continue;
            var felt = new (float, float)[warnings];
            for (int k = 0; k < warnings; ++k) felt[k] = (Real(i + 56 + 16 * k), Real(i + 60 + 16 * k));
            found.Add(new Chain(name, [.. hits], Real(i + 24), Real(i + 28), Real(i + 32), Real(i + 36), Real(i + 40), Real(i + 44)) { Warnings = felt });
        }
        return found;
    }

    public static (string Team, string Machine, string Speaker) Belongs(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        const uint StateGraph = 55;
        string team = "", machine = "", speaker = "";
        uint side = GameAssets.Hash("team"), voice = GameAssets.Hash("speaker_id");
        for (int at = 8; at <= data.Length - 8; at += 4)
        {
            uint word = BitConverter.ToUInt32(data, at), before = BitConverter.ToUInt32(data, at - 4);
            if (word == side && before == 2 && team == "") team = names.GetValueOrDefault(BitConverter.ToUInt32(data, at - 8), "");
            else if (word == voice && before == 3 && speaker == "")
            {
                int end = at + 4;
                while (end < data.Length && end < at + 12 && data[end] is >= 0x30 and < 0x7F) end++;
                speaker = System.Text.Encoding.ASCII.GetString(data, at + 4, end - at - 4);
            }
            else if (word == StateGraph && before > 0xFFFF && machine == "") machine = names.GetValueOrDefault(before, "");
        }
        return (team, machine, speaker);
    }

    public static uint Part(byte[] data, string part)
    {
        uint name = GameAssets.Hash(part);
        for (int at = 4; at <= data.Length - 8; at += 4)
            if (BitConverter.ToUInt32(data, at) == name && BitConverter.ToUInt32(data, at + 4) == 0 && BitConverter.ToUInt32(data, at - 4) is > 0 and < 0x400 and var kind) return kind;
        return 0;
    }

    public static HashSet<uint> Blocked(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        const uint Filled = 0xcdcdcd01;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        bool Entry(int at) => Word(at) == 0 && Word(at + 4) < 200 && Word(at + 4) == Word(at + 12) && Word(at + 16) == Filled;
        bool Named(int at) => Word(at) is > 0xFFFF and var word && names.ContainsKey(word);
        for (int at = 0; at <= data.Length - 80; at += 4)
        {
            if (!Entry(at) || Word(at + 4) == 0 || !Entry(at + 20) || !Entry(at + 40) || !Entry(at + 60)) continue;
            int count = (int)Word(at + 64);
            for (int end = at + 80 + 4 * count; count > 0 && end <= data.Length - 4; end += 4)
            {
                if (Word(end) is <= 0x100 or >= 0x10000) continue;
                var found = new HashSet<uint>();
                for (int i = 1; i <= count && Named(end - 4 * i); ++i) found.Add(Word(end - 4 * i));
                if (found.Count == count) return found;
            }
            return [];
        }
        return [];
    }

    public static List<Habit> Habits(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var found = new List<Habit>();
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        float Real(int at) => BitConverter.ToSingle(data, at);
        for (int at = 0; at <= data.Length - 48; at += 4)
        {
            if (Word(at + 4) != 0 || Word(at + 8) != 0 || Word(at + 12) != 1 || Word(at + 20) != 1 || Word(at + 36) != 0x7F7FFFFF) continue;
            if (!names.TryGetValue(Word(at), out var name) || Real(at + 28) is not (> 0f and <= 100f) || Real(at + 40) is not (> 0f and <= 1f)) continue;
            found.Add(new Habit(name, Real(at + 28), Real(at + 40), Real(at + 44)));
        }
        return found;
    }

    public static HashSet<uint> Unfelt(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        var found = new HashSet<uint>();
        for (int i = 1; Text(data, names, $"ignore_hit_react_category{i}") is { Length: > 0 } name; ++i) found.Add(GameAssets.Hash(name));
        return found;
    }

    public static string Text(byte[] data, IReadOnlyDictionary<uint, string> names, string name)
    {
        uint hash = GameAssets.Hash(name);
        for (int at = 8; at <= data.Length - 4; at += 4)
        {
            if (BitConverter.ToUInt32(data, at) != hash) continue;
            switch (BitConverter.ToUInt32(data, at - 4))
            {
                case 2: return names.GetValueOrDefault(BitConverter.ToUInt32(data, at - 8), "");
                case 3 when Array.IndexOf(data, (byte)0, at + 4) is var end && end > at + 4 && end <= at + 36: return System.Text.Encoding.ASCII.GetString(data, at + 4, end - at - 4);
            }
        }
        return "";
    }

    public static bool Flagged(byte[] data, string name)
    {
        uint hash = GameAssets.Hash(name);
        for (int at = 8; at <= data.Length - 4; at += 4)
            if (BitConverter.ToUInt32(data, at) == hash && BitConverter.ToUInt32(data, at - 4) == 1 && BitConverter.ToUInt32(data, at - 8) == 1) return true;
        return false;
    }

    public static float Number(byte[] data, string name, float fallback)
    {
        uint hash = GameAssets.Hash(name);
        for (int at = 8; at <= data.Length - 4; at += 4)
        {
            if (BitConverter.ToUInt32(data, at) != hash) continue;
            switch (BitConverter.ToUInt32(data, at - 4))
            {
                case 0 when BitConverter.ToSingle(data, at - 8) is var value && float.IsFinite(value): return value;
                case 1: return BitConverter.ToInt32(data, at - 8);
            }
        }
        return fallback;
    }
}
