using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Frontend;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private AudioStreamPlayer? _rainBed, _cityMusic, _raceMusic;
    private Ambience? _ambience;
    private float _musicGain = 0.8f, _effectsGain = 0.7f, _rainGain;
    private bool _audioStarted, _fromAbove;

    private static readonly (string Name, string Sample, string Bank)[] Beds =
    [
        ("Rain", "BG_City_Rain_01", "STREAMS_SFX"),
        ("Music", "CIT_01SH01_MUS_Cityloop_1", "STREAMS_MUSIC"),
        ("Race", "MX_RACE_1", "STREAMS_MUSIC")
    ];

    private CityPreparation.Pending<(AudioStreamWav?[] Beds, Ambience.Plan Around)>? PrepareAudio(GameMount mount)
    {
        if (Engine.IsEditorHint()) return null;
        int count = PlayAsSpiderMan && BuildCollision ? Beds.Length : Beds.Length - 1;
        return new(() => (Beds.Take(count).Select(bed => MenuAudio.Read(mount, bed.Bank, bed.Sample, true)).ToArray(), Ambience.Read(mount)));
    }

    private void BuildCityAudio(GameMount mount, (AudioStreamWav?[] Beds, Ambience.Plan Around)? sounds)
    {
        if (sounds is not var (clips, around)) return;
        var root = new Node3D { Name = "CityAudio" };
        AddChild(root);
        _layers.Add(root);
        _audioStarted = false;
        _rainGain = IsRaining ? 1f : 0f;
        AudioStreamPlayer? Loop(int index)
        {
            var (name, sample, _) = Beds[index];
            var clip = clips[index];
            if (clip == null) return null;
            var player = SpiderBrowser.Story.Mixer.Join(new AudioStreamPlayer { Name = name, Stream = clip, VolumeDb = -80f, Bus = SpiderBrowser.Story.Mixer.For("AMBIENT") });
            player.SetMeta("level", SpiderBrowser.Story.SoundBanks.Of(mount).About(sample).Volume);
            root.AddChild(player);
            return player;
        }

        root.AddChild(_ambience = new Ambience(around));
        _rainBed = Loop(0);
        _cityMusic = Loop(1);
        _raceMusic = Tokens == null ? null : Loop(2);
    }

    internal float MusicGain => _musicGain;

    internal void SetCityVolume(float music, float effects)
    {
        _musicGain = music;
        _effectsGain = effects;
        Tokens?.SetVolume(effects);
        foreach (var body in Allies.Select(a => a.Body).Prepend(_hero))
        {
            foreach (var folder in new[] { "Web", "Foley" })
            {
                if (body?.GetNodeOrNull<Node>(folder) is not { } group) continue;
                foreach (var child in group.GetChildren())
                    if (child is AudioStreamPlayer cue && cue.HasMeta("gain"))
                        SetGain(cue, effects * cue.GetMeta("gain").AsSingle());
            }
        }
        UpdateCityAudio(0);
    }

    private static void SetGain(AudioStreamPlayer? player, float gain)
    {
        if (player != null) player.VolumeLinear = Mathf.Max(gain * player.GetMeta("level", 1f).AsSingle(), 0.00001f);
    }

    private void StartCityAudio()
    {
        if (_audioStarted) return;
        _audioStarted = true;
        SetCityVolume(_musicGain, _effectsGain);
        _rainBed?.Play();
    }

    internal void HearFrom(double delta) => UpdateCityAudio(delta);

    private static void Turn(AudioStreamPlayer? player, bool on)
    {
        if (player == null || player.Playing == on) return;
        if (on) player.Play();
        else player.Stop();
    }

    private void UpdateCityAudio(double delta)
    {
        if (!_audioStarted || !Loaded) return;
        if (GetViewport().GetCamera3D() is { } camera) _ambience?.Step(GameSpace.ToGodot(camera.GlobalPosition), _fromAbove, _effectsGain * (1f - 0.4f * _weather.Cover) * (1f - 0.3f * _weather.Fog), (float)delta);
        _rainGain = Mathf.MoveToward(_rainGain, IsRaining ? 1f : Soaks ? 1.7f * _weather.Rain : 0f, (float)delta);
        SetGain(_rainBed, _effectsGain * _rainGain * (_within ? 0.4f : 1f));
        bool racing = Tokens is { Racing: true, Finished: false } && _raceMusic != null;
        Turn(_raceMusic, racing);
        Turn(_cityMusic, !racing && Tale == null);
        SetGain(_raceMusic, _musicGain);
        SetGain(_cityMusic, _musicGain);
    }
}
