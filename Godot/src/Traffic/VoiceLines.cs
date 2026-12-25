using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SpiderBrowser.Traffic;

internal sealed class VoiceLines
{
    internal static readonly string[] Women = ["FW1", "FB1", "FW2"], Men = ["MB1", "MW1", "MW2"];
    internal static readonly string[] Drivers = ["FW1", "FB1", "FW2", "MB1", "MW1", "MW2"];
    private sealed record Cue(float Pause, uint[] Lines);

    private readonly Dictionary<string, Dictionary<uint, Cue>> _speakers = [];
    private readonly Dictionary<(string, string), double> _ready = [];
    private readonly Dictionary<(string, string), uint> _last = [];
    private readonly SoundBanks _banks;
    private readonly Random _random;
    private double _clock;
    public int Speakers => _speakers.Count;
    public int Count { get; private set; }

    private VoiceLines(SoundBanks banks, Random random) => (_banks, _random) = (banks, random);

    public static VoiceLines? Load(GameAssets assets, Random random)
    {
        if (!assets.TryGet("game://packs/pc/GAME.PCPACK", out var pack) ||
            pack.Children.FirstOrDefault(e => e.Type == 59) is not { } entry) return null;
        var voices = new VoiceLines(SoundBanks.Of(assets), random);
        try { voices.Read(entry.ReadBytes(4 << 20)); }
        catch (ArgumentException)
        {
            GD.PushWarning("[Traffic] The voice database is damaged.");
            return null;
        }
        return voices;
    }

    private void Read(byte[] data)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        int speakers = (int)Word(4), at = 20 + 4 * speakers;
        for (int i = 0; i < speakers; ++i)
        {
            string name = new([(char)data[at], (char)data[at + 1], (char)data[at + 2]]);
            int cues = (int)Word(at + 8);
            at += 24 + 4 * cues;
            var known = _speakers[name] = [];
            for (int k = 0; k < cues; ++k)
            {
                int lines = (int)Word(at + 12);
                var files = new uint[lines];
                for (int n = 0; n < lines; ++n) files[n] = Word(at + 28 + 8 * n);
                known[Word(at)] = new Cue(BitConverter.ToSingle(data, at + 4), files);
                Count += lines;
                at += 24 + 8 * lines;
            }
        }
        if (at != data.Length) throw new ArgumentException("size");
    }

    public void Advance(double dt) => _clock += dt;

    public bool Knows(string speaker, string cue) =>
        _speakers.TryGetValue(speaker, out var cues) && cues.ContainsKey(GameAssets.Hash(cue));

    public SoundBanks.Clip? Pick(string speaker, string cue)
    {
        if (!_speakers.TryGetValue(speaker, out var cues) || !cues.TryGetValue(GameAssets.Hash(cue), out var known) || known.Lines.Length == 0) return null;
        if (_ready.TryGetValue((speaker, cue), out double ready) && _clock < ready) return null;
        uint line = known.Lines[_random.Next(known.Lines.Length)];
        if (known.Lines.Length > 1)
            while (_last.TryGetValue((speaker, cue), out uint last) && last == line) line = known.Lines[_random.Next(known.Lines.Length)];
        _last[(speaker, cue)] = line;
        _ready[(speaker, cue)] = _clock + known.Pause;
        return _banks.Open(line);
    }
}

internal sealed partial class VoiceBox : Speaker
{
    private SoundBanks.Clip? _loading;
    public string Speaker { get; set; } = "";
    public bool Busy => Playing || _loading != null;

    public bool Say(VoiceLines? lines, string cue, bool interrupt = false)
    {
        if (lines == null || (Busy && !interrupt) || lines.Pick(Speaker, cue) is not { } loading) return false;
        Stop();
        _loading = loading;
        return true;
    }

    public void Silence()
    {
        _loading = null;
        Stop();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_loading is not { Loading: { IsCompleted: true } done } clip) return;
        _loading = null;
        if (done.IsCompletedSuccessfully && done.Result is { } wave) Play(wave, clip.Tone, clip.Tone.Pitch);
    }
}
