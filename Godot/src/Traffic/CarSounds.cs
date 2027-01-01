using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Traffic;

internal sealed class SoundBank(GameAssets assets, params string[] banks)
{
    private readonly SoundTable _table = new(assets, banks);
    private readonly Dictionary<(uint Sample, bool Loops), AudioStreamWav> _turned = [];

    public void Read(byte[]? entity)
    {
        if (entity == null) return;
        try { _table.Read(entity); }
        catch (InvalidDataException e) { GD.PushWarning($"[Traffic] Sounds: {e.Message}"); }
    }

    public (AudioStreamWav Wave, Tone Tone, float Pitch)? Pick(string group, Random random, bool loop) => Pick(_table.Find(group), random, loop);

    public (AudioStreamWav Wave, Tone Tone, float Pitch)? Pick(uint group, Random random) => Pick(_table.Find(group), random, null);

    public (AudioStreamWav Wave, Tone Tone, float Pitch)? Foley(string type, string surface, Random random) => Pick(_table.Foley(type, surface), random, false);

    private (AudioStreamWav Wave, Tone Tone, float Pitch)? Pick(SoundTable.Group? group, Random random, bool? loop)
    {
        if (group?.Pick(random.NextSingle()) is not { } choice || _table.Sample(choice.Sample) is not { Wave: { } wave } clip) return null;
        bool loops = loop ?? SoundBanks.Of(assets).Loops(choice.Sample);
        if (wave.LoopMode != AudioStreamWav.LoopModeEnum.Disabled != loops)
        {
            if (!_turned.TryGetValue((choice.Sample, loops), out var turned))
            {
                turned = (AudioStreamWav)wave.Duplicate();
                turned.LoopMode = loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled;
                _turned[(choice.Sample, loops)] = turned;
            }
            wave = turned;
        }
        return (wave, clip.Tone, clip.Tone.Pitch * (1f + (2f * random.NextSingle() - 1f) * choice.Variation));
    }

    public bool Has(string group) => _table.Find(group) is { } found && _table.Playable(found);
}

internal sealed partial class CarSounds : Node3D
{
    private enum Loop { Idle, Driving, Tyres, Corner, Skid, Siren, Horn }
    private static readonly string[] Groups = ["idle", "driving", "tireloop", "tirecorner", "tireskid", "siren_long", "horn"];
    private const float Range = 60f;

    private readonly SoundBank _bank;
    private readonly VoiceLines? _voices;
    private readonly Random _random;
    private readonly Speaker?[] _loops = new Speaker?[Groups.Length];
    private readonly float[] _pitch = new float[Groups.Length];
    private readonly VoiceBox _voice = new() { Name = "Voice" };
    private float _hornDelay = 1f, _hornLength = 1f, _hornTimer, _siren, _speed;
    private bool _hornReady;
    public bool? Pressed { get; set; }
    public int Honks { get; private set; }
    public int Stops { get; private set; }
    public int Remarks { get; private set; }
    public string Playing => string.Join(",", Active());

    public CarSounds(SoundBank bank, VoiceLines? voices, Random random)
    {
        (_bank, _voices, _random) = (bank, voices, random);
        Name = "Sounds";
        AddChild(_voice);
        NewDriver();
    }

    private IEnumerable<string> Active()
    {
        for (int i = 0; i < _loops.Length; ++i) if (_loops[i]?.Playing == true) yield return Groups[i];
    }

    public void NewDriver() => _voice.Speaker = VoiceLines.Drivers[_random.Next(VoiceLines.Drivers.Length)];

    private Speaker Player()
    {
        var player = new Speaker();
        AddChild(player);
        return player;
    }

    private void Set(Loop loop, float level, float gain, float pitch = 1f)
    {
        int i = (int)loop;
        var player = _loops[i];
        if (level < 0.01f)
        {
            if (player?.Playing == true) player.Stop();
            return;
        }
        if (player?.Playing != true)
        {
            if (_bank.Pick(Groups[i], _random, true) is not { } sound) return;
            player = _loops[i] ??= Player();
            player.Gain = level * gain;
            player.Play(sound.Wave, sound.Tone);
            _pitch[i] = sound.Pitch;
        }
        player.Gain = level * gain;
        player.Rate = pitch * _pitch[i];
    }

    public void Shot(string group, float gain, bool stays = false)
    {
        if (_bank.Pick(group, _random, false) is not { } sound) return;
        var shot = new Speaker { Gain = gain, Once = true };
        AddChild(shot);
        if (stays) Stay(shot);
        shot.Play(sound.Wave, sound.Tone, sound.Pitch);
    }

    public void Say(string cue, float gain)
    {
        _voice.Gain = gain;
        if (!_voice.Say(_voices, cue)) return;
        Remarks++;
        _hornTimer = 10f;
        _hornReady = false;
    }

    private static void Stay(Speaker shot)
    {
        var place = shot.GlobalTransform;
        shot.TopLevel = true;
        shot.GlobalTransform = place;
    }

    public void Silence()
    {
        foreach (var player in _loops) player?.Stop();
        foreach (var child in GetChildren()) if (child is Speaker { Once: true } shot) Stay(shot);
        _voice.Silence();
        _siren = _hornTimer = 0f;
        _hornReady = false;
    }

    public void Advance(TrafficCar car, float distance, float gain, float dt)
    {
        float before = _speed;
        _speed = car.Speed;
        _hornTimer = Math.Max(0f, _hornTimer - dt);
        if (distance > Range || car.Parked || gain <= 0f)
        {
            for (int i = 0; i < _loops.Length; ++i) _loops[i]?.Stop();
            return;
        }

        float speed = Math.Max(0f, car.Speed) * 0.02f, idle = speed < 0.1f ? 1f - speed * 10f : 0f;
        Set(Loop.Idle, idle, gain);
        Set(Loop.Driving, 1f - idle, gain, Math.Min(1f, 2f * (speed % 0.5f)) * 0.65f + 0.6f);

        float tyres = Math.Clamp((speed - 0.11f) * 7.142857f, 0f, 1f), steer = Math.Clamp(Math.Abs(car.Steering), 0f, 1f);
        Set(Loop.Tyres, (1f - steer) * tyres, gain);
        Set(Loop.Corner, steer * tyres, gain);
        Set(Loop.Skid, Math.Clamp(car.Skid, 0f, 1f), gain);
        if (before > 0.5f && car.Speed <= 0.5f)
        {
            Shot("stopped", gain);
            Stops++;
        }
        _siren = Mathf.MoveToward(_siren, car.Siren ? 1f : 0f, dt);
        Set(Loop.Siren, _siren, gain);
        if (Pressed is { } on) Set(Loop.Horn, on ? 1f : 0f, gain);
        else Horn(car.HeroInWay, gain);
    }

    private void Horn(bool blocked, float gain)
    {
        var horn = _loops[(int)Loop.Horn];
        if (!blocked)
        {
            horn?.Stop();
            _hornReady = false;
            return;
        }
        if (_hornTimer > 0f) return;
        if (horn?.Playing == true)
        {
            horn.Stop();
            if (_random.Next(3) == 0) _hornDelay = (_random.NextSingle() * 2f - 1f) * 1.25f + 2f;
            _hornTimer = _hornDelay;
            _hornReady = true;
            return;
        }
        if (!_hornReady)
        {
            _hornReady = true;
            return;
        }
        _hornReady = false;
        if (_random.Next(20) == 0)
        {
            Say("DRIVER", gain);
            return;
        }
        if (_random.NextSingle() > 0.75f) return;
        Set(Loop.Horn, 1f, gain);
        Honks++;
        if (_random.Next(3) == 0) _hornLength = (_random.NextSingle() * 2f - 1f) * 0.5f + 0.75f;
        _hornTimer = _hornLength;
    }
}
