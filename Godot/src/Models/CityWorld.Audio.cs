using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using System;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private AudioStreamPlayer? _streetBed, _roofBed, _skyBed, _rainBed, _cityMusic, _raceMusic;
    private float _musicGain = 0.8f, _effectsGain = 0.7f, _rainGain;
    private bool _audioStarted;

    private void BuildCityAudio(GameMount mount)
    {
        if (Engine.IsEditorHint()) return;
        var root = new Node3D { Name = "CityAudio" };
        AddChild(root);
        _layers.Add(root);
        _audioStarted = false;
        _rainGain = IsRaining ? 1f : 0f;
        AudioStreamPlayer? Loop(string name, string sample, string bank = "STREAMS_SFX")
        {
            var clip = MenuAudio.Read(mount, bank, sample, true);
            if (clip == null) return null;
            var player = new AudioStreamPlayer { Name = name, Stream = clip, VolumeDb = -80f };
            root.AddChild(player);
            return player;
        }

        _streetBed = Loop("Street", "BG_City_Street_01");
        _roofBed = Loop("High", "BG_DEF_High");
        _skyBed = Loop("Sky", "BG_DEF_Sky");
        _rainBed = Loop("Rain", "BG_City_Rain_01");
        _cityMusic = Loop("Music", "CIT_01SH01_MUS_Cityloop_1", "STREAMS_MUSIC");
        _raceMusic = Tokens == null ? null : Loop("Race", "MX_RACE_1", "STREAMS_MUSIC");
    }

    internal void SetCityVolume(float music, float effects)
    {
        _musicGain = music;
        _effectsGain = effects;
        Tokens?.SetVolume(effects);
        if (_hero != null)
        {
            foreach (var folder in new[] { "Web", "Foley" })
            {
                if (_hero.GetNodeOrNull<Node>(folder) is not { } group) continue;
                foreach (var child in group.GetChildren())
                    if (child is AudioStreamPlayer cue && cue.HasMeta("gain"))
                        SetGain(cue, effects * cue.GetMeta("gain").AsSingle());
            }
        }
        UpdateCityAudio(0);
    }

    private static void SetGain(AudioStreamPlayer? player, float gain)
    {
        if (player != null) player.VolumeDb = Mathf.LinearToDb(Mathf.Max(gain, 0.00001f));
    }

    private void StartCityAudio()
    {
        if (_audioStarted) return;
        _audioStarted = true;
        SetCityVolume(_musicGain, _effectsGain);
        foreach (var bed in new[] { _streetBed, _roofBed, _skyBed, _rainBed, _cityMusic })
            bed?.Play();
    }

    private void UpdateCityAudio(double delta)
    {
        if (!_audioStarted || !Loaded) return;
        float y = GetViewport().GetCamera3D()?.GlobalPosition.Y ?? 0f;
        float high = Mathf.SmoothStep(8, 55, y);
        float sky = Mathf.SmoothStep(60, 140, y);
        _rainGain = Mathf.MoveToward(_rainGain, IsRaining ? 1f : 0f, (float)delta);
        float dry = _effectsGain * (1f - 0.7f * _rainGain);
        SetGain(_streetBed, dry * (1f - high) * 0.92f);
        SetGain(_roofBed, dry * (high - sky) * 0.27f);
        SetGain(_skyBed, dry * sky * 0.32f);
        SetGain(_rainBed, _effectsGain * _rainGain * 0.7f);
        bool racing = Tokens is { Racing: true, Finished: false } && _raceMusic != null;
        if (_raceMusic != null && racing != _raceMusic.Playing)
        {
            if (racing) _raceMusic.Play();
            else _raceMusic.Stop();
        }
        SetGain(_raceMusic, _musicGain * 0.4f);
        SetGain(_cityMusic, racing ? 0 : _musicGain * 0.2f);
    }
}
