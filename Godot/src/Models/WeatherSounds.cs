using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class WeatherSounds : Node
{
    private const float Silent = 0.00001f, Smothered = 0.35f, Turns = 1.4f;
    private const string HornName = "AMB_HORN_5";
    private static readonly string[] Claps = ["SFX_Lightning_1", "SFX_Lightning_2", "SFX_Lightning_3"];

    private sealed class Loop(string name, float level, float pitch)
    {
        public readonly string Name = name;
        public readonly float Level = level, Pitch = pitch;
        public SoundBanks.Clip? Clip;
        public AudioStreamPlayer? Player;
        public bool Asked;
        public float Now;
    }

    private readonly SoundBanks _banks;
    private readonly Loop _pour = new("SFX_Rain_1", 0.42f, 1f), _wind = new("BG_DEF_Sky", 0.55f, 0.82f), _howl = new("BG_DEF_Sky", 0.30f, 1.35f);
    private readonly Loop[] _loops;
    private readonly Dictionary<string, SoundBanks.Clip?> _clips = [];
    private readonly List<(float Left, string Name, float Level, float Pitch)> _waiting = [];
    private float _horn = 9f, _within;

    internal string Heard { get; private set; } = "";
    internal IEnumerable<string> Playing
    {
        get
        {
            foreach (var loop in _loops)
                if (loop.Player is { Playing: true } && loop.Now > 0.01f) yield return loop.Name;
        }
    }

    internal WeatherSounds(GameMount mount)
    {
        (Name, _banks) = ("WeatherSounds", SoundBanks.Of(mount));
        _loops = [_pour, _wind, _howl];
    }

    internal void Clap(float after, float level) => _waiting.Add((after, Claps[GD.RandRange(0, Claps.Length - 1)], level, (float)GD.RandRange(0.92, 1.06)));

    internal void Step(CityWeather weather, bool inside, bool cut, float gain, float dt)
    {
        _within = Mathf.MoveToward(_within, inside ? 1f : 0f, 3f * dt);
        float open = gain * Mathf.Lerp(1f, Smothered, _within), pace = cut ? 6f : 1f / Turns;
        Turn(_pour, weather.Storm, open, pace * dt);
        Turn(_wind, MathF.Min(1f, weather.Storm * 0.8f + weather.Snow * 0.75f + weather.Fog * 0.35f), open, pace * dt);
        Turn(_howl, MathF.Min(1f, weather.Storm * 0.7f + weather.Snow * 0.45f), open, pace * dt);
        if (weather.Fog > 0.5f && !cut)
        {
            if ((_horn -= dt) <= 0f)
            {
                _horn = weather.Roll(26f, 60f);
                float level = weather.Roll(0.45f, 0.8f), pitch = weather.Roll(0.25f, 0.31f);
                Blow(0f, level, pitch);
                if (weather.Roll(3) == 0) Blow(6.5f, level * 0.9f, pitch);
            }
        }
        for (int i = _waiting.Count - 1; i >= 0; --i)
        {
            var next = _waiting[i];
            if (cut)
            {
                _waiting.RemoveAt(i);
                continue;
            }
            next.Left -= dt;
            _waiting[i] = next;
            if (next.Left > 0f) continue;
            if (!_clips.TryGetValue(next.Name, out var clip)) clip = _clips[next.Name] = _banks.Open(next.Name);
            if (clip is { Loading.IsCompleted: false }) continue;
            _waiting.RemoveAt(i);
            if (clip is not { Loading: { IsCompletedSuccessfully: true, Result: { } wave } } ready) continue;
            var player = Voice(next.Name, wave, next.Pitch);
            player.VolumeLinear = MathF.Max(ready.Tone.Volume * next.Level * open, Silent);
            player.Finished += player.QueueFree;
            player.Play();
            Heard = next.Name;
        }
    }

    private void Blow(float after, float level, float pitch)
    {
        _waiting.Add((after, HornName, level, pitch));
        _waiting.Add((after + 0.55f, HornName, level * 0.35f, pitch));
        _waiting.Add((after + 1.15f, HornName, level * 0.16f, pitch));
    }

    private AudioStreamPlayer Voice(string name, AudioStream wave, float pitch)
    {
        var player = Mixer.Join(new AudioStreamPlayer { Name = name, Stream = wave, PitchScale = pitch, VolumeLinear = Silent, Bus = Mixer.For("AMBIENT") });
        AddChild(player);
        return player;
    }

    private void Turn(Loop loop, float to, float gain, float step)
    {
        loop.Now = Mathf.MoveToward(loop.Now, to, step);
        if (loop.Now <= 0f)
        {
            if (loop.Player is { Playing: true } still) still.Stop();
            return;
        }
        if (!loop.Asked) (loop.Asked, loop.Clip) = (true, _banks.Open(loop.Name, true));
        if (loop.Player == null)
        {
            if (loop.Clip is not { Loading: { IsCompletedSuccessfully: true, Result: { } wave } }) return;
            loop.Player = Voice(loop.Name, wave, loop.Pitch);
        }
        if (!loop.Player.Playing) loop.Player.Play(GD.Randf() * 0.8f * (float)loop.Player.Stream.GetLength());
        loop.Player.VolumeLinear = MathF.Max(loop.Now * loop.Level * gain, Silent);
    }
}
