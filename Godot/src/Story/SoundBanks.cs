using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace SpiderBrowser.Story;

internal readonly record struct Tone(float Volume, float Pitch, float Near, float Far, bool Placed, string Kind, float Shift = 1f)
{
    public static readonly Tone Plain = new(1f, 1f, 10f, 30f, false, "SFX");

    public float At(float distance) => distance >= Far ? 0f : Near / (Near + 2f * MathF.Max(0f, distance - Near));
}

internal sealed class SoundBanks
{
    internal readonly record struct Clip(Task<AudioStreamWav?> Loading, Tone Tone);
    private readonly record struct Sample(GameEntry Bank, long Offset, int Length, int Rate, int Flags, Tone Tone);
    private readonly record struct Alias(uint Sample, float Volume, float Pitch, float Shift, float Near, float Far);

    private static readonly ConditionalWeakTable<GameMount, SoundBanks> Known = new();
    private readonly Dictionary<uint, Sample> _samples = [];
    private readonly Dictionary<uint, Alias> _aliases = [];
    private readonly Dictionary<uint, (string Name, AudioStreamWav Wave, Tone Tone)> _lent = [];
    public int Count => _samples.Count;

    internal uint Lend(string name, AudioStreamWav wave, Tone tone)
    {
        uint hash = GameAssets.Hash(name);
        _lent[hash] = (name, wave, tone);
        return hash;
    }

    internal string Lent(uint hash) => _lent.TryGetValue(hash, out var line) ? line.Name : "";

    public static SoundBanks Of(GameAssets assets) => Of(assets.Mount);

    public static SoundBanks Of(GameMount mount)
    {
        if (Known.TryGetValue(mount, out var banks)) return banks;
        banks = new SoundBanks(mount);
        Known.AddOrUpdate(mount, banks);
        return banks;
    }

    private SoundBanks(GameMount mount)
    {
        if (mount.TryGet("game://sound/pc", out var folder))
            foreach (var group in folder.Children.Where(c => c.Kind == GameKind.Directory))
                foreach (var bank in group.Children.Where(c => c.Name.EndsWith(".wbk", StringComparison.OrdinalIgnoreCase)))
                {
                    try { Read(bank, !group.Name.Equals("streams", StringComparison.OrdinalIgnoreCase)); }
                    catch (Exception e) when (e is IOException or ArgumentException) { GD.PushWarning($"[Sound] {bank.Name}: {e.Message}"); }
                }
        if (mount.TryGet("game://packs/pc/GAME.PCPACK", out var pack) && pack.Children.FirstOrDefault(e => e.Type == 60) is { } entry)
        {
            var data = entry.ReadBytes(4 << 20);
            int count = data.Length < 20 ? 0 : BitConverter.ToInt32(data, 4), first = 20 + 4 * count;
            float Scalar(int at) => BitConverter.ToSingle(data, at);
            for (int at = first; at + 32 <= Math.Min(data.Length, first + 32 * count); at += 32)
                _aliases[BitConverter.ToUInt32(data, at)] = new Alias(BitConverter.ToUInt32(data, at + 4), Scalar(at + 8), Scalar(at + 12), Scalar(at + 16), Scalar(at + 20), Scalar(at + 24));
        }
    }

    private void Read(GameEntry bank, bool resident)
    {
        var head = bank.ReadPrefix(104);
        if (head.Length < 104 || !head.AsSpan().StartsWith("WAVEBK11"u8)) return;
        int Head(int at) => BitConverter.ToInt32(head, at);
        int count = Head(64), table = Head(68), tones = Head(84), kinds = Head(100);
        if (count is < 1 or > 65536 || table < 0 || table + 40L * count > bank.Size) return;
        int size = table + 40 * count;
        if (tones > 0) size = Math.Max(size, tones + Head(80) + 40);
        if (kinds > 0) size = Math.Max(size, kinds + Head(96));
        var data = bank.ReadPrefix((int)Math.Min(size, bank.Size));
        int Word(int at) => at >= 0 && at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : 0;
        for (int i = 0; i < count; ++i)
        {
            int p = table + 40 * i, flags = Word(p + 4);
            _samples.TryAdd((uint)Word(p), new Sample(bank, Word(p + 28) + (resident ? Head(16) : 0L), Word(p + 8), Word(p + 32), flags,
                Settings(Word(p + 20) is var at and > 0 && tones > 0 ? tones + at : 0, (flags & 0x100) != 0, Named(kinds + Word(p + 16)))));
        }

        Tone Settings(int at, bool placed, string kind)
        {
            var tone = Tone.Plain with { Placed = placed, Kind = kind };
            if (at <= 0) return tone;
            ulong which = (uint)Word(at) | (ulong)(uint)Word(at + 4) << 32;
            at += 8;
            for (int setting = 0; setting < 46; ++setting)
            {
                if ((which >> setting & 1) == 0) continue;
                float value = BitConverter.Int32BitsToSingle(Word(at));
                at += 4;
                tone = setting switch { 0 => tone with { Volume = value }, 1 => tone with { Pitch = value }, 25 => tone with { Near = value }, 26 => tone with { Far = value }, 27 => tone with { Shift = value }, _ => tone };
            }
            return tone;
        }

        string Named(int at)
        {
            if (kinds <= 0 || at < 0 || at >= data.Length) return "SFX";
            int end = Array.IndexOf(data, (byte)0, at);
            return end < 0 ? "SFX" : string.Intern(System.Text.Encoding.Latin1.GetString(data, at, end - at));
        }
    }

    public bool Has(string name) => Look(name) != null || _lent.ContainsKey(GameAssets.Hash(name));

    private Sample? Look(string name)
    {
        name = name[(name.LastIndexOfAny(['\\', '/']) + 1)..];
        return Look(GameAssets.Hash(name)) ?? (_samples.TryGetValue(GameAssets.Hash("aliased_sound_" + name), out var sample) ? sample : null);
    }

    private Sample? Look(uint hash)
    {
        if (_samples.TryGetValue(hash, out var sample)) return sample;
        if (!_aliases.TryGetValue(hash, out var alias) || !_samples.TryGetValue(alias.Sample, out sample)) return null;
        var own = sample.Tone;
        return sample with { Tone = own with { Volume = own.Volume * alias.Volume, Pitch = own.Pitch * alias.Pitch, Shift = own.Shift * alias.Shift, Near = alias.Near, Far = alias.Far } };
    }

    internal Tone About(string name) => Look(name)?.Tone ?? Tone.Plain;
    internal Tone About(uint hash) => _lent.TryGetValue(hash, out var line) ? line.Tone : Look(hash)?.Tone ?? Tone.Plain;
    internal bool Loops(uint hash) => Look(hash) is { } sample && (sample.Flags & 0x800) != 0;
    internal uint Behind(uint hash) => _samples.ContainsKey(hash) || !_aliases.TryGetValue(hash, out var alias) ? hash : alias.Sample;

    public Clip? Open(string name, bool loop = false) => _lent.TryGetValue(GameAssets.Hash(name), out var line) ? new Clip(Task.FromResult<AudioStreamWav?>(line.Wave), line.Tone) : Look(name) is { } sample ? new Clip(Task.Run(() => Decode(sample, loop)), sample.Tone) : null;

    public Clip? Open(uint hash) => Look(hash) is { } sample ? new Clip(Task.Run(() => Decode(sample, false)), sample.Tone) : null;

    internal AudioStreamWav? Read(uint hash) => _lent.TryGetValue(hash, out var line) ? line.Wave : _samples.TryGetValue(hash, out var sample) ? Decode(sample, false) : null;

    private static AudioStreamWav? Decode(Sample sample, bool loop)
    {
        if ((sample.Flags & 255) != 7 || sample.Rate is < 8000 or > 96000 || sample.Length <= 0 || sample.Offset < 0 || sample.Offset + sample.Length > sample.Bank.Size) return null;
        var bytes = new byte[sample.Length];
        using (var stream = File.OpenRead(sample.Bank.Source))
        {
            stream.Position = sample.Bank.Offset + sample.Offset;
            stream.ReadExactly(bytes);
        }
        bool stereo = MenuAudio.Stereo(sample.Flags);
        return MenuAudio.Wave(MenuAudio.Decode(bytes, stereo), sample.Rate, stereo, loop || (sample.Flags & 0x800) != 0);
    }
}
