using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public partial class HeroSounds : Node
{
    private sealed class Grunt(HeroSounds home, SoundTable.Group group) : Story.ILine
    {
        private (AudioStreamPlayer Output, long Id)? _voice;
        public bool Speaks => _voice is var (output, id) && IsInstanceValid(output) && output.Playing && Mixer(output).IsStreamPlaying(id);

        public bool Begin() => IsInstanceValid(home) && home.IsInsideTree() && (_voice = home.Emit(group, 1f)) != null;

        public void Stop()
        {
            if (Speaks) Mixer(_voice!.Value.Output).StopStream(_voice.Value.Id);
        }
    }

    internal SoundTable Table { get; set; } = null!;
    internal bool Afar { get; set; }
    internal event Action<uint, float>? Heard;
    public Map Played { get; } = new();
    private readonly Dictionary<string, AudioStreamPlayer> _outputs = [];
    internal Story.Tongue Tongue { get; set; } = new();
    private SoundTable.Group? _impact;
    private float _impactDelay;
    private const float Fades = 0.09f;
    private readonly Dictionary<AudioStreamWav, AudioStreamWav> _once = [];
    private readonly Dictionary<string, Queue<(AudioStreamPlayer Output, long Id)>> _recent = [];
    private readonly List<(AudioStreamPlayer Output, long Id, float Pitch)> _live = [];
    private float _pace = 1f;
    private (AudioStreamPlayer Output, long Id, string Group, float Gain)? _held;
    private float _heldLeft, _heldVolume;
    public bool Holding => _held != null;
    public int Voices
    {
        get
        {
            int voices = 0;
            foreach (var queue in _recent.Values)
                foreach (var (output, id) in queue)
                    if (output.Playing && Mixer(output).IsStreamPlaying(id)) ++voices;
            return voices;
        }
    }

    public override void _Ready()
    {
        foreach (string kind in new[] { "SFX", "CINEMATIC", "INTERFACE" })
        {
            string bus = Story.Mixer.For(kind);
            var output = new AudioStreamPlayer { Name = bus, Bus = bus, Stream = new AudioStreamPolyphonic { Polyphony = 24 } };
            output.SetMeta("gain", 1f);
            AddChild(Story.Mixer.Join(output));
            _outputs[bus] = output;
        }
    }

    private static AudioStreamPlaybackPolyphonic Mixer(AudioStreamPlayer output)
    {
        if (!output.Playing) output.Play();
        return (AudioStreamPlaybackPolyphonic)output.GetStreamPlayback();
    }

    public string[] Lines() => [.. Table.Lines()];
    public bool Has(string group) => Table.Find(group) != null;
    public bool HasSamples(string group) => Table.Find(group) is { } found && Table.Playable(found);
    public int Count(string group) => Played.TryGetValue(group.ToLowerInvariant(), out var count) ? count.AsInt32() : 0;
    public void Play(string group, float volume) => Emit(Table.Find(group), volume);
    internal void Play(uint group, float volume) => Emit(Table.Find(group), volume);

    internal void Play(string group, float volume, int most)
    {
        if (Emit(Table.Find(group), volume) is not { } voice) return;
        if (!_recent.TryGetValue(group, out var queue)) _recent[group] = queue = new();
        queue.Enqueue(voice);
        while (queue.Count > most)
        {
            var (output, id) = queue.Dequeue();
            if (output.Playing) Mixer(output).StopStream(id);
        }
    }

    internal void Hold(string group, float volume, float pitch)
    {
        (_heldLeft, _heldVolume) = (0.1f, volume);
        if (_held is { } old && (old.Group != group || !old.Output.Playing)) Drop();
        if (_held is not { } held)
        {
            if (Table.Find(group) is not { } found || found.Pick(0f) is not { } choice || Table.Sample(choice.Sample) is not { Wave: { } wave } clip) return;
            if (!_outputs.TryGetValue(Story.Mixer.For(clip.Tone.Kind), out var output)) return;
            long id = Mixer(output).PlayStream(wave, 0f, Mathf.LinearToDb(MathF.Max(0.001f, volume * clip.Tone.Volume)), pitch);
            if (id == AudioStreamPlaybackPolyphonic.InvalidId) return;
            held = (output, id, group, clip.Tone.Volume);
            _held = held;
            Played[found.Name] = Count(found.Name) + 1;
            Heard?.Invoke(GameAssets.Hash(found.Name), volume);
        }
        Mixer(held.Output).SetStreamVolume(held.Id, Mathf.LinearToDb(MathF.Max(0.001f, volume * held.Gain)));
        Mixer(held.Output).SetStreamPitchScale(held.Id, pitch);
    }

    private void Drop()
    {
        if (_held is { } held && held.Output.Playing) Mixer(held.Output).StopStream(held.Id);
        _held = null;
    }

    private AudioStreamWav Once(AudioStreamWav wave)
    {
        if (wave.LoopMode == AudioStreamWav.LoopModeEnum.Disabled) return wave;
        if (_once.TryGetValue(wave, out var once)) return once;
        once = (AudioStreamWav)wave.Duplicate();
        once.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        return _once[wave] = once;
    }

    private (AudioStreamPlayer Output, long Id)? Emit(SoundTable.Group? group, float volume)
    {
        if (group == null || volume <= 0f) return null;
        Played[group.Name] = Count(group.Name) + 1;
        Heard?.Invoke(GameAssets.Hash(group.Name), volume);
        if (group.Pick(GD.Randf()) is not { } choice || Table.Sample(choice.Sample) is not { Wave: { } wave } clip)
            return null;
        float pitch = clip.Tone.Pitch * (1f + (2f * GD.Randf() - 1f) * choice.Variation);
        if ((clip.Tone.Placed || Afar) && GetParent() is Node3D body && GetViewport()?.GetCamera3D() is { } ear) volume *= clip.Tone.At(ear.GlobalPosition.DistanceTo(body.GlobalPosition));
        if (volume <= 0f || !_outputs.TryGetValue(Story.Mixer.For(clip.Tone.Kind), out var output)) return null;
        long id = Mixer(output).PlayStream(Once(wave), 0f, Mathf.LinearToDb(volume * clip.Tone.Volume), pitch * _pace);
        if (id == AudioStreamPlaybackPolyphonic.InvalidId) return null;
        _live.Add((output, id, pitch));
        return (output, id);
    }

    internal void Foley(string type, string surface, float volume, string fallback = "") =>
        Emit(Table.Foley(type, surface) ?? (fallback != "" ? Table.Find(fallback) : null), volume);

    internal void Web(string kind, float distance)
    {
        if (Table.Web(kind) is not { } web) return;
        Emit(Table.Find(web.Shoot), 1f);
        Emit(Table.Find(web.Travel), 1f);
        _impact = Table.Find(web.Impact);
        _impactDelay = web.Speed / MathF.Max(distance, 1f);
    }

    internal void Say(string group, string cuts, string rank)
    {
        if (Table.Find(group) is { } found) Tongue.Ask(new Grunt(this, found), Story.Tongue.How(cuts), Story.Tongue.Worth(rank));
    }

    private void Tune(float pace)
    {
        pace = MathF.Max(pace, 0.0001f);
        if (_live.Count > 48) _live.RemoveAll(v => !v.Output.Playing || !Mixer(v.Output).IsStreamPlaying(v.Id));
        if (pace == _pace) return;
        _pace = pace;
        foreach (var (output, id, pitch) in _live) Mixer(output).SetStreamPitchScale(id, pitch * _pace);
    }

    public override void _PhysicsProcess(double delta)
    {
        Tongue.Advance();
        if (GetParent() is SpiderMan body) Tune(body.Pace);
        if (_held is { } held && (_heldLeft -= (float)delta) <= 0f)
        {
            float left = 1f + _heldLeft / Fades;
            if (left <= 0f || !held.Output.Playing) Drop();
            else Mixer(held.Output).SetStreamVolume(held.Id, Mathf.LinearToDb(MathF.Max(0.001f, _heldVolume * left * held.Gain)));
        }
        if (_impact == null || (_impactDelay -= (float)delta) > 0f) return;
        Emit(_impact, 1f);
        _impact = null;
    }

    public void Stop()
    {
        Tongue.Forget(line => line is Grunt);
        (_impact, _held) = (null, null);
        _recent.Clear();
        _live.Clear();
        foreach (var output in _outputs.Values) output.Stop();
    }
}
