using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Combat;

internal sealed record MindState(string Name, bool Answers, int Kind, IReadOnlyDictionary<string, object> Settings)
{
    public string Text(string name) => Settings.GetValueOrDefault(name) as string ?? "";
    public float Number(string name, float fallback = 0f) => Coop.Sooner(name, Settings.GetValueOrDefault(name) switch
    {
        float real => real,
        int whole => whole,
        _ => fallback
    });
    public bool Has(string name) => Settings.ContainsKey(name);
}

internal sealed class MindGraphs(GameAssets assets)
{
    private readonly Dictionary<string, MindGraph?> _known = new(StringComparer.OrdinalIgnoreCase);

    public MindGraph? Find(string name)
    {
        if (_known.TryGetValue(name, out var known)) return known;
        uint hash = GameAssets.Hash(name);
        var entry = assets.Resources.FirstOrDefault(e => e.Type == 55 && e.Hash == hash);
        return _known[name] = entry == null ? null : MindGraph.Read(name, entry.ReadBytes(1 << 20), assets.Mount.HashNames);
    }
}

internal sealed class MindGraph
{
    private const uint Mark = 0x1C001ACE;

    public string Name { get; }
    public MindState First { get; }
    public IReadOnlyDictionary<string, MindState> States { get; }

    private MindGraph(string name, MindState first, Dictionary<string, MindState> states) => (Name, First, States) = (name, first, states);

    public static MindGraph? Read(string machine, byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var states = new Dictionary<string, MindState>(StringComparer.OrdinalIgnoreCase);
        MindState? first = null;
        for (int at = 8; at <= data.Length - 16; at += 4)
        {
            uint before = Word(at - 4), kind = Word(at + 8);
            if (before != 0xCDCDCD00 && (before != 0xCDCDCD01 || Word(at - 8) != Mark)) continue;
            if (Word(at) < 0x10000 || Word(at + 4) > 1 || kind is 0 or > 0x400 || Word(at + 12) != 0 || !names.TryGetValue(Word(at), out var name)) continue;
            var state = new MindState(name, Word(at + 4) == 1, (int)kind, Settings(data, at + 16, names));
            if (states.TryAdd(name, state) && !state.Answers) first ??= state;
        }
        return first == null ? null : new MindGraph(machine, Opening(data, names, states) ?? first, states);
    }

    private static MindState? Opening(byte[] data, IReadOnlyDictionary<uint, string> names, Dictionary<string, MindState> states)
    {
        for (int at = data.Length - 16; at >= 8; at -= 4)
            if (BitConverter.ToUInt32(data, at - 8) == Mark && BitConverter.ToUInt32(data, at - 4) == 0xCDCDCD01 &&
                names.TryGetValue(BitConverter.ToUInt32(data, at), out var name) && states.TryGetValue(name, out var state))
                return state.Answers ? null : state;
        return null;
    }

    internal static Dictionary<string, object> Settings(byte[] data, int at, IReadOnlyDictionary<uint, string> names)
    {
        var found = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (at + 16 > data.Length) return found;
        uint count = BitConverter.ToUInt32(data, at);
        if (count is 0 or > 100 || BitConverter.ToUInt32(data, at + 8) != count || data[at + 12] != 1) return found;
        at += 20 + 4 * (int)count;
        for (int i = 0; i < count && at <= data.Length - 12; ++i)
        {
            uint value = BitConverter.ToUInt32(data, at), type = BitConverter.ToUInt32(data, at + 4), hash = BitConverter.ToUInt32(data, at + 8);
            string name = names.GetValueOrDefault(hash, $"{hash:X8}");
            object setting = type switch
            {
                0 => BitConverter.ToSingle(data, at),
                2 => names.GetValueOrDefault(value, ""),
                3 => Encoding.ASCII.GetString(data, at + 12, Math.Min(32, data.Length - at - 12)).Split('\0')[0],
                _ => (int)value
            };
            found[name] = setting;
            at += type == 3 ? 44 : 12;
        }
        return found;
    }
}
