using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Story;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

internal sealed partial class EffectNoise : Node3D
{
    private const uint Packed = 0xCDCDCD01, Fires = 1, Appears = 3;
    private const int Sources = 6, Whole = -1, Voice = 9;

    private readonly record struct Sound(uint Group, int Layer, int Most);
    private sealed record Voices(Sound[] Sounds, SoundBank Bank);
    private static readonly Dictionary<string, Voices?> Known = [];
    private readonly Random _random = new();
    private readonly Voices _voices;
    private readonly List<Speaker>[] _playing;
    private bool _on;

    public string Playing => string.Join(' ', _playing.SelectMany(p => p).Where(s => IsInstanceValid(s) && s.Playing).Select(s => s.Name));

    private EffectNoise(Voices voices)
    {
        (_voices, _playing) = (voices, [.. voices.Sounds.Select(_ => new List<Speaker>())]);
        Name = "Noise";
    }

    public static bool Has(GameAssets assets, GameEntry? entity) => Learn(assets, entity) != null;
    public static EffectNoise? Of(GameAssets assets, GameEntry? entity) => Learn(assets, entity) is { } voices ? new EffectNoise(voices) : null;

    private static Voices? Learn(GameAssets assets, GameEntry? entity)
    {
        if (entity == null || !entity.Name.StartsWith("FX", StringComparison.OrdinalIgnoreCase)) return null;
        if (Known.TryGetValue(entity.Path, out var voices)) return voices;
        byte[] data = entity.ReadBytes(4 << 20);
        if (Listen(data) is { Length: > 0 } sounds)
        {
            voices = new(sounds, new SoundBank(assets, "CITY_ARENA", "STREAMS_SFX"));
            voices.Bank.Read(data);
        }
        return Known[entity.Path] = voices;
    }

    private static Sound[] Listen(byte[] data)
    {
        const int First = 0xE0, Last = 0x400, Head = 24, Most = 32;
        var found = new List<Sound>();
        uint Word(int at) => at >= 0 && at <= data.Length - 4 ? BitConverter.ToUInt32(data, at) : 0;
        bool List(int at) => Word(at + 20) == Packed && Word(at + 4) == 0 && Word(at + 8) == Word(at + 16) && Word(at + 8) <= Most && Word(at) <= 8;
        int Take(int at, int body, int layer)
        {
            uint kind = Word(at), count = Word(at + 8);
            at = body + 4 * (int)count;
            for (; count > 0; --count)
            {
                at = (at + 7) & ~7;
                int size = Word(at) switch { 6 => 0x70, 8 => 0x98, Voice => 0x50, _ => 0 };
                if (size == 0) return -1;
                if (size == 0x50 && kind == (layer == Whole ? Appears : Fires)) found.Add(new(Word(at + 0x40), layer, Math.Max(1, (int)Word(at + 0x44))));
                at += size;
            }
            return at;
        }
        for (int at = First; at < Last; at += 4)
        {
            if (!List(at)) continue;
            if (Word(at + 28) == Sources && Word(at + 36) == Sources && Word(at + 40) == Packed)
            {
                int next = Take(at, at + 44, Whole);
                for (int i = 0; i < Sources && next > 0; ++i)
                {
                    if (i == 0) next += 4 * Sources;
                    if (!List(next + 4)) break;
                    next = Take(next + 4, next + 4 + Head, i);
                }
                break;
            }
            if (Word(at + 8) > 0 && Word(at) == Appears && Take(at, at + Head, Whole) > 0) break;
        }
        return [.. found];
    }

    public void Again()
    {
        End();
        _on = false;
    }

    public void Fired(int layer) => Sounds(layer);

    public override void _Process(double delta)
    {
        bool on = IsVisibleInTree();
        if (_on == on) return;
        _on = on;
        if (on) Sounds(Whole);
        else End();
    }

    private void Sounds(int layer)
    {
        for (int i = 0; i < _playing.Length; ++i)
        {
            var (sound, playing) = (_voices.Sounds[i], _playing[i]);
            if (sound.Layer != layer) continue;
            playing.RemoveAll(s => !IsInstanceValid(s) || !s.Playing);
            if (playing.Count >= sound.Most || _voices.Bank.Pick(sound.Group, _random) is not { } pick) continue;
            bool loops = pick.Wave.LoopMode != AudioStreamWav.LoopModeEnum.Disabled;
            if (!loops && !Speaker.Reaches(this, pick.Tone)) continue;
            var speaker = new Speaker { Once = !loops };
            Node home = loops ? this : GetTree().CurrentScene ?? GetTree().Root;
            home.AddChild(speaker);
            speaker.GlobalPosition = GlobalPosition;
            speaker.Play(pick.Wave, pick.Tone, pick.Pitch);
            playing.Add(speaker);
        }
    }

    private void End()
    {
        foreach (var playing in _playing)
        {
            foreach (var speaker in playing)
                if (IsInstanceValid(speaker) && !speaker.Once) speaker.QueueFree();
            playing.RemoveAll(s => !IsInstanceValid(s) || !s.Once);
        }
    }
}
