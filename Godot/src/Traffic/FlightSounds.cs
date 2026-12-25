using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Linq;

namespace SpiderBrowser.Traffic;

internal sealed partial class FlightSounds : Node3D
{
    private const string Part = "AI_FLYING_SOUND", Going = "FLIGHT", Hovering = "HOVER", Bursting = "BURST", Braking = "BRAKE";
    private const float Often = 2f, Moving = 4f;
    private readonly SoundBank _bank;
    private readonly Random _random;
    private readonly Speaker?[] _loops = new Speaker?[2];
    private readonly float[] _pitch = [1f, 1f];
    private readonly (float From, float To) _speeds, _idleVolume, _idlePitch, _engineVolume, _enginePitch;
    private float _speed, _gain, _burst, _brake;
    public string Playing => string.Join(' ', new[] { (Going, _loops[0]), (Hovering, _loops[1]) }.Where(l => l.Item2?.Playing == true).Select(l => $"{l.Item1} {l.Item2!.Gain:0.00}x{l.Item2.PitchScale:0.00}"));

    private FlightSounds(SoundBank bank, MoveSet moves, Random random)
    {
        (_bank, _random, Name) = (bank, random, "Flight");
        (float, float) Both(string name, float first, float last) => (moves.Number(name + "0", first), moves.Number(name + "1", last));
        _speeds = (moves.Number("speed_min", 2f), moves.Number("speed_max", 20f));
        (_idleVolume, _idlePitch) = (Both("idle_volume_", 1f, 0.25f), Both("idle_pitch_", 1f, 1.2f));
        (_engineVolume, _enginePitch) = (Both("engine_volume_", 0.25f, 1f), Both("engine_pitch_", 0.9f, 1f));
    }

    public static FlightSounds? Of(GameAssets assets, MoveSet moves, byte[]? entity, Random random)
    {
        if (entity == null || !moves.Has(Part, 0x2F)) return null;
        var bank = new SoundBank(assets, "CITY_ARENA", "STREAMS_SFX");
        bank.Read(entity);
        return new FlightSounds(bank, moves, random);
    }

    public void Advance(float speed, bool flies, float gain, float dt)
    {
        float now = Mathf.Lerp(_speed, speed, MathF.Min(1f, dt / 0.5f)), grows = Math.Clamp(Mathf.Lerp(_gain, (now - _speed) / dt, MathF.Min(1f, dt / 0.25f)), -5f, 5f);
        (_speed, _gain) = (now, grows);
        float share = Math.Clamp((now - _speeds.From) / (_speeds.To - _speeds.From), 0f, 1f);
        Set(0, Going, flies, _engineVolume, _enginePitch, share, gain);
        Set(1, Hovering, flies, _idleVolume, _idlePitch, share, gain);
        _burst -= dt;
        _brake -= dt;
        if (!flies || now <= Moving) return;
        if (grows >= 3f && _burst <= 0f && Once(Bursting, gain)) _burst = Often;
        if (grows <= -0.5f && _brake < 0f && Once(Braking, gain)) _brake = Often;
    }

    private void Set(int number, string group, bool on, (float From, float To) volume, (float From, float To) pitch, float share, float gain)
    {
        float level = on ? Mathf.Lerp(volume.From, volume.To, share) : 0f;
        if (_loops[number] == null)
        {
            if (level <= 0f || _bank.Pick(group, _random, true) is not { } sound) return;
            AddChild(_loops[number] = new Speaker { Gain = level * gain });
            _loops[number]!.Play(sound.Wave, sound.Tone, sound.Pitch);
            _pitch[number] = sound.Pitch;
        }
        var player = _loops[number]!;
        player.Gain = level * gain;
        player.PitchScale = MathF.Max(0.05f, _pitch[number] * Mathf.Lerp(pitch.From, pitch.To, share));
    }

    private bool Once(string group, float gain)
    {
        if (_bank.Pick(group, _random, false) is not { } sound) return false;
        var speaker = new Speaker { Gain = gain, Once = true };
        AddChild(speaker);
        speaker.Play(sound.Wave, sound.Tone, sound.Pitch);
        return true;
    }

    public void Silence()
    {
        foreach (var player in _loops) player?.QueueFree();
        Array.Clear(_loops);
        (_speed, _gain) = (0f, 0f);
    }
}
