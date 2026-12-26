using Godot;
using SpiderBrowser.Models;
using System;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public partial class HeroSounds : Node
{
    private sealed class Grunt(HeroSounds home, SoundTable.Group group) : Story.ILine
    {
        private long _voice = AudioStreamPlaybackPolyphonic.InvalidId;
        public bool Speaks => _voice != AudioStreamPlaybackPolyphonic.InvalidId && IsInstanceValid(home) && home._output.Playing && home.Mixer().IsStreamPlaying(_voice);

        public bool Begin()
        {
            _voice = home.Emit(group, 1f);
            return _voice != AudioStreamPlaybackPolyphonic.InvalidId;
        }

        public void Stop()
        {
            if (Speaks) home.Mixer().StopStream(_voice);
        }
    }

    internal SoundTable Table { get; set; } = null!;
    internal bool Afar { get; set; }
    internal event Action<uint, float>? Heard;
    public Map Played { get; } = new();
    private AudioStreamPlayer _output = null!;
    internal Story.Tongue Tongue { get; set; } = new();
    private SoundTable.Group? _impact;
    private float _impactDelay;

    public override void _Ready()
    {
        _output = new AudioStreamPlayer { Name = "Effects", Stream = new AudioStreamPolyphonic { Polyphony = 24 } };
        _output.SetMeta("gain", 1f);
        AddChild(Story.Mixer.Join(_output));
    }

    private AudioStreamPlaybackPolyphonic Mixer()
    {
        if (!_output.Playing) _output.Play();
        return (AudioStreamPlaybackPolyphonic)_output.GetStreamPlayback();
    }

    public string[] Lines() => [.. Table.Lines()];
    public bool Has(string group) => Table.Find(group) != null;
    public bool HasSamples(string group) => Table.Find(group) is { } found && Table.Playable(found);
    public int Count(string group) => Played.TryGetValue(group.ToLowerInvariant(), out var count) ? count.AsInt32() : 0;
    public void Play(string group, float volume) => Emit(Table.Find(group), volume);
    internal void Play(uint group, float volume) => Emit(Table.Find(group), volume);

    private long Emit(SoundTable.Group? group, float volume)
    {
        if (group == null || volume <= 0f) return AudioStreamPlaybackPolyphonic.InvalidId;
        Played[group.Name] = Count(group.Name) + 1;
        Heard?.Invoke(GameAssets.Hash(group.Name), volume);
        if (group.Pick(GD.Randf()) is not { } choice || Table.Sample(choice.Sample) is not { Wave: { } wave } clip)
            return AudioStreamPlaybackPolyphonic.InvalidId;
        float pitch = clip.Tone.Pitch * (1f + (2f * GD.Randf() - 1f) * choice.Variation);
        if ((clip.Tone.Placed || Afar) && GetParent() is Node3D body && GetViewport()?.GetCamera3D() is { } ear) volume *= clip.Tone.At(ear.GlobalPosition.DistanceTo(body.GlobalPosition));
        if (volume <= 0f) return AudioStreamPlaybackPolyphonic.InvalidId;
        return Mixer().PlayStream(wave, 0f, Mathf.LinearToDb(volume * clip.Tone.Volume), pitch, AudioServer.PlaybackType.Default, Story.Mixer.For(clip.Tone.Kind));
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

    public override void _PhysicsProcess(double delta)
    {
        Tongue.Advance();
        if (_impact == null || (_impactDelay -= (float)delta) > 0f) return;
        Emit(_impact, 1f);
        _impact = null;
    }

    public void Stop()
    {
        Tongue.Forget(line => line is Grunt);
        _impact = null;
        _output.Stop();
    }
}
