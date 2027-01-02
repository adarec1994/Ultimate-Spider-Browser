using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SpiderBrowser.Player;

internal sealed class SoundTable(GameAssets assets, string[] banks)
{
    internal sealed record Choice(uint Sample, float Weight, float Variation);
    internal readonly record struct Clip(AudioStreamWav? Wave, Tone Tone);
    internal readonly record struct WebSounds(uint Shoot, uint Travel, uint Impact, float Speed);

    internal sealed class Group(string name, int repeat, Choice[] choices)
    {
        internal readonly string Name = name;
        internal readonly Choice[] Choices = choices;
        private readonly List<Choice> _left = [];
        internal Group With(Choice[] others) => new(Name, repeat, others);

        internal Choice? Pick(float roll)
        {
            if (_left.Count == 0 || (repeat > 0 && Choices.Length - _left.Count > repeat))
            {
                _left.Clear();
                _left.AddRange(Choices);
            }
            float target = roll * _left.Sum(c => c.Weight), total = 0f;
            foreach (var choice in _left)
            {
                total += choice.Weight;
                if (total < target) continue;
                if (repeat != 0) _left.Remove(choice);
                return choice;
            }
            return null;
        }
    }

    private static readonly ConditionalWeakTable<GameMount, Dictionary<uint, Clip>> Cache = new();
    private readonly Dictionary<uint, Clip> _clips = Cache.GetOrCreateValue(assets.Mount);
    private readonly GameMount mount = assets.Mount;
    private readonly Dictionary<uint, Group> _groups = [];
    private readonly Dictionary<(uint Surface, uint Type), uint> _foley = [];
    private readonly Dictionary<uint, WebSounds> _web = [];

    internal Group? Find(uint hash) => _groups.GetValueOrDefault(hash);
    internal Group? Find(string name) => Find(GameAssets.Hash(name));
    internal WebSounds? Web(string key) => _web.TryGetValue(GameAssets.Hash(key), out var web) ? web : null;

    internal Group? Foley(string type, string surface)
    {
        uint kind = GameAssets.Hash(type);
        return _foley.TryGetValue((GameAssets.Hash(surface), kind), out uint group)
            || _foley.TryGetValue((GameAssets.Hash("DEFAULT"), kind), out group) ? Find(group) : null;
    }

    internal void Read(byte[] data)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        int Count(int at) => BitConverter.ToUInt16(data, at);
        float Scalar(int at) => BitConverter.ToSingle(data, at);
        for (int header = 0; header <= data.Length - 72; header += 4)
        {
            int count = Count(header + 12), first = Align(header + 48);
            if (count is < 1 or > 256 || Word(header + 12) >> 16 != 0x0101 || first + count * 24 > data.Length - 16) continue;
            if (!Enumerable.Range(0, Math.Min(count, 3)).All(i => mount.HashNames.ContainsKey(Word(first + 24 * i)))) continue;
            int at = first + count * 24 + 16;
            for (int i = 0; i < count; i++)
            {
                int group = first + i * 24, size = Count(group + 16);
                if (size > 128 || at > data.Length - size * 20) throw new InvalidDataException("Invalid sound group.");
                var choices = new Choice[size];
                for (int j = 0; j < size; j++, at += 20)
                    choices[j] = new Choice(Word(at), Scalar(at + 4), Scalar(at + 12));
                uint key = Word(group);
                string name = mount.HashNames.GetValueOrDefault(key, $"{key:x8}").ToLowerInvariant();
                _groups[key] = new Group(name, (int)Word(group + 4), choices);
                at = Align(at) + 16;
            }
            ReadLinks(at, Count(header + 20), Count(header + 28));
            return;
        }

        static int Align(int at) => (at + 7) & ~7;

        void ReadLinks(int at, int foley, int web)
        {
            if (foley > 0)
            {
                int size = (int)Word(at - 12);
                if (size < foley * 16 || at > data.Length - size) throw new InvalidDataException("Invalid foley table.");
                for (int i = 0; i < foley; i++)
                    _foley[(Word(at + 16 * i), Word(at + 16 * i + 4))] = Word(at + 16 * i + 8);
                at = Align(at + size) + 16;
            }
            if (web == 0) return;
            if (at > data.Length - web * 32) throw new InvalidDataException("Invalid web sound table.");
            for (int i = 0; i < web; i++)
            {
                int p = at + 32 * i;
                _web[Word(p)] = new WebSounds(Word(p + 4), Word(p + 8), Word(p + 12), Scalar(p + 16));
            }
        }
    }

    internal void Adopt(byte[] data)
    {
        _foley.Clear();
        Read(data);
    }

    internal void Borrow(byte[] data)
    {
        var other = new SoundTable(assets, banks);
        other.Read(data);
        foreach (var (on, group) in other._foley)
            if (_foley.TryAdd(on, group) && other._groups.TryGetValue(group, out var sounds)) _groups.TryAdd(group, sounds);
    }

    internal void Take(byte[] data, string group)
    {
        var other = new SoundTable(assets, banks);
        other.Read(data);
        if (other._groups.TryGetValue(GameAssets.Hash(group), out var sounds)) _groups[GameAssets.Hash(group)] = sounds;
    }

    internal void Recast(Func<string, Choice[], Choice[]> cast)
    {
        foreach (var (key, group) in _groups.ToArray())
            if (cast(group.Name, group.Choices) is var choices && choices != group.Choices) _groups[key] = group.With(choices);
    }

    private readonly Dictionary<uint, Group?> _kept = [];

    internal void Lends(IReadOnlyDictionary<string, Choice[]>? own)
    {
        foreach (var (key, group) in _kept)
            if (group != null) _groups[key] = group;
            else _groups.Remove(key);
        _kept.Clear();
        foreach (var (name, choices) in own ?? new Dictionary<string, Choice[]>())
        {
            uint key = GameAssets.Hash(name);
            _kept[key] = _groups.GetValueOrDefault(key);
            _groups[key] = new Group(name, 1, choices);
        }
    }

    internal void Add(string name, params string[] samples) =>
        _groups[GameAssets.Hash(name)] = new Group(name, 1, Array.ConvertAll(samples, s => new Choice(GameAssets.Hash(s), 1f, 0.05f)));

    internal Clip Sample(uint hash)
    {
        if (_clips.TryGetValue(hash, out var clip)) return clip;
        var all = SoundBanks.Of(assets);
        uint sample = all.Behind(hash);
        AudioStreamWav? wave = null;
        foreach (string bank in banks) wave ??= MenuAudio.Read(mount, bank, sample, sample);
        return _clips[hash] = new Clip(wave ?? all.Read(sample), all.About(hash));
    }

    internal IEnumerable<string> Lines() =>
        from g in _groups.Values from c in g.Choices
        let name = mount.HashNames.GetValueOrDefault(c.Sample, SoundBanks.Of(assets).Lent(c.Sample))
        where SoundBanks.Of(assets).About(c.Sample).Kind != "SFX" && name != "" && !name.StartsWith("null", StringComparison.OrdinalIgnoreCase) select $"{g.Name}:{name}";

    internal bool Playable(Group group)
    {
        bool found = false;
        foreach (var choice in group.Choices) found |= Sample(choice.Sample).Wave != null;
        return found;
    }

    internal void Preload(IEnumerable<string> names)
    {
        var used = names.Select(GameAssets.Hash).Concat(_foley.Values)
            .Concat(_web.Values.SelectMany(w => new[] { w.Shoot, w.Travel, w.Impact })).ToHashSet();
        foreach (uint key in used)
            if (Find(key) is { } group) Playable(group);
    }
}
