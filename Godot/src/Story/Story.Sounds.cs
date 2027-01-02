using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SpiderBrowser.Story;

internal sealed class StorySound
{
    public required string Name;
    public ScriptModule? Owner;
    public bool Music;
    public SoundBanks.Clip? Clip;
    public StoryEntity? Entity;
    public Vector3? Place;
    public Node? Player;
    public float Volume = 1f, Fade, Wait = -1f;
    public bool Wanted, Over;

    public string Kind => Clip?.Tone.Kind ?? "";

    public int Status => Over || Clip == null ? 3 : Player is AudioStreamPlayer { Playing: true } or Speaker { Playing: true } ? 2 : Wanted ? 1 : 0;
}

public partial class Story
{
    private readonly List<StorySound> _sounds = [];
    private readonly HashSet<string> _silent = new(StringComparer.OrdinalIgnoreCase);
    private SoundBanks _banks = null!;

    public string Music => _sounds.LastOrDefault(s => s.Music && s.Wanted && !s.Over)?.Name ?? "";

    private StorySound Sound(string name, ScriptModule? owner, bool music = false)
    {
        var made = new StorySound { Name = name, Owner = owner, Music = music };
        if (!_banks.Has(name) && _silent.Add(name)) GD.Print($"[Story] There is no sound {name}.");
        return made;
    }

    private void Start(StorySound sound, float wait)
    {
        sound.Clip ??= _banks.Open(sound.Name);
        (sound.Wanted, sound.Over, sound.Fade, sound.Volume) = (true, sound.Clip == null, 0f, 1f);
        sound.Wait = wait;
        if (!_sounds.Contains(sound)) _sounds.Add(sound);
        if (!sound.Music) return;
        foreach (var other in _sounds)
            if (other != sound && other.Music && other.Wanted) (other.Fade, other.Owner) = (1f, null);
    }

    private static void Stop(StorySound sound)
    {
        (sound.Wanted, sound.Over, sound.Clip) = (false, true, null);
        if (sound.Player != null && GodotObject.IsInstanceValid(sound.Player)) sound.Player.QueueFree();
        sound.Player = null;
    }

    private sealed class Speech(Story story, StoryEntity who, Func<string?> line) : ILine
    {
        private StorySound? _sound;
        public bool Speaks => _sound is { Status: 1 or 2 };

        public bool Begin()
        {
            if (line() is not { } name) return false;
            _sound = story.Sound(name, null);
            _sound.Entity = who;
            story.Start(_sound, 0f);
            return Speaks;
        }

        public void Stop()
        {
            if (_sound != null) Story.Stop(_sound);
        }
    }

    private bool Speaks(StoryEntity? who, string kind, string what, Cuts cuts, int rank)
    {
        if (who is not { Valid: true } || who == _hero && _hero.Player is Sable or Carnage or Rhino or Wolverine or Beetle or Electro or Boomerang or Shocker or ShieldAgent or Officer or Mercenary or Gangster or HighRoller or HumanTorch or Octopus) return false;
        string Named(uint sample) => _assets.Mount.HashNames.GetValueOrDefault(sample, _banks.Lent(sample));
        switch (kind)
        {
            case "file": return who.Tongue.Ask(new Speech(this, who, () => what), cuts, rank);
            case "gab" when who != _hero: return who.Gab(what, cuts, rank);
            case "gab": return who.Tongue.Ask(new Speech(this, who, () => Quip(what) is { } line ? Named(line) : null), cuts, rank);
            default:
                return who.Groups(_assets)?.Find(what) is { } group && who.Tongue.Ask(new Speech(this, who, () => group.Pick((float)_random.NextDouble()) is { } choice ? Named(choice.Sample) : null), cuts, rank);
        }
    }

    private uint? Quip(string cue)
    {
        if (_hero.Player is not { } player) return null;
        var role = HeroRole.Of(player);
        if (role == HeroRole.Spider) return _city.Life?.Lines?.Choose("SPI", cue);
        bool Has(string word) => cue.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (role.Kit == null || (Has("DODGE") ? "dodge_remark" : Has("SPIDEY") || Has("ENTER") ? "hint_sparkingoff" : null) is not { } group) return null;
        return _hero.Groups(_assets)?.Find(group)?.Pick((float)_random.NextDouble())?.Sample;
    }

    private void AddSounds()
    {
        _banks = SoundBanks.Of(_assets);
        GD.Print($"[Story] {_banks.Count} samples in the sound banks.");
        var add = _library.Add;
        add("create_sound_inst(str)", c => c.ReturnThing(Sound(c.Text(), c.Thread.Instance.Module)));
        add("create_stompable_music_sound_inst(str)", c => c.ReturnThing(Sound(c.Text(), c.Thread.Instance.Module, true)));
        void On(string name, Action<StorySound, ScriptCall> action) => add("sound_inst." + name, c =>
        {
            if (c.Thing<StorySound>() is { } sound) action(sound, c);
        });
        On("play(num)", (s, c) => Start(s, c.Number()));
        On("play_3d(vector3d,num)", (s, c) =>
        {
            s.Place = c.Point();
            Start(s, c.Number());
        });
        On("set_entity(entity)", (s, c) => s.Entity = c.Thing<StoryEntity>());
        On("stop(num)", (s, _) => Stop(s));
        On("fade_out(num)", (s, c) =>
        {
            float time = c.Number();
            if (time <= 0f || s.Status != 2) Stop(s);
            else s.Fade = 1f / time;
        });
        add("sound_inst.get_status()", c => c.Return((float)(c.Thing<StorySound>()?.Status ?? 3)));
        add("sound_inst.is_valid()", c => c.Return(c.Thing<StorySound>() is { Over: false }));
        add("stop_all_sounds()", _ =>
        {
            foreach (var sound in _sounds) Stop(sound);
        });
        add("shut_up_all_ai_voice_boxes()", _ => { });
        foreach (string kind in new[] { "file", "sound_group", "gab" })
        {
            bool Says(ScriptCall c, StoryEntity? who)
            {
                string what = c.Text();
                var cuts = (Cuts)Math.Clamp(c.Whole(), 0, 2);
                return Speaks(who, kind, what, cuts, c.Whole());
            }
            add($"entity.ai_say_{kind}(str,num,num)", c => c.Return(Says(c, c.Thing<StoryEntity>())));
            _library.Wait($"entity.ai_wait_say_{kind}(str,num,num)", c =>
            {
                var who = c.Thing<StoryEntity>();
                if (c.First)
                {
                    c.Memory = Says(c, who);
                    if (who is { Valid: true }) return false;
                }
                else if (who is { Valid: true, Tongue.Busy: true }) return false;
                c.Return(c.Memory is true);
                return true;
            });
        }
        add("entity.ai_is_speaking()", c => c.Return(c.Thing<StoryEntity>() is { Valid: true, Tongue.Busy: true }));
        add("entity.ai_shut_up()", c => c.Thing<StoryEntity>()?.Tongue.Hush());
        add("entity.ai_voice_box_set_team_respect(string_hash,num)", c =>
        {
            var who = c.Thing<StoryEntity>();
            uint team = (uint)c.Raw();
            if (c.Flag()) who?.Tongue.Respects.Add(team);
            else who?.Tongue.Respects.Remove(team);
        });
    }

    private void Silence(ScriptModule module)
    {
        foreach (var sound in _sounds)
            if (sound.Owner == module)
            {
                if (sound.Music && sound.Status == 2) (sound.Fade, sound.Owner) = (1f, null);
                else Stop(sound);
            }
    }

    public override void _Process(double delta)
    {
        bool page = _stage is { Over: false } || _film is { Over: false };
        if (!Mixer.Step(GetTree(), (float)delta, page ? 0f : Hud?.Darkness ?? 0f)) return;
        foreach (var sound in _sounds)
            if (sound.Status == 2) Stop(sound);
        Mixer.Smother(GetTree());
    }

    private void Hear(float step)
    {
        float effects = _city.EffectsGain, music = _city.MusicGain;
        foreach (var sound in _sounds)
        {
            if (!sound.Wanted || sound.Over) continue;
            float gain = Math.Max(0.00001f, sound.Volume * (sound.Kind == "MUSIC" ? music : effects));
            if (sound.Player == null)
            {
                if (sound.Clip is not { Loading.IsCompleted: true } clip || (sound.Wait -= step) > 0f) continue;
                if (!clip.Loading.IsCompletedSuccessfully || clip.Loading.Result is not { } wave || sound.Entity is { Valid: false })
                {
                    sound.Over = true;
                    continue;
                }
                sound.Player = sound.Place == null && sound.Entity is null or StoryHero
                    ? Mixer.Join(new AudioStreamPlayer { Stream = wave, PitchScale = Math.Clamp(clip.Tone.Pitch, 0.1f, 4f), Bus = Mixer.For(clip.Tone.Kind), VolumeLinear = gain * clip.Tone.Volume }) : new Speaker { Gain = gain, Beat = sound.Entity is StoryPerson who ? () => who.Person.Pace : null };
                _things.AddChild(sound.Player);
                if (sound.Player is AudioStreamPlayer flat) flat.Play();
                else if (sound.Player is Speaker far)
                {
                    far.GlobalPosition = GameSpace.ToGodot(sound.Entity?.Place ?? sound.Place ?? Vector3.Zero);
                    far.Play(wave, clip.Tone, clip.Tone.Pitch);
                }
            }
            if (sound.Fade > 0f && (sound.Volume -= sound.Fade * step) <= 0f || sound.Entity is { Valid: false })
            {
                Stop(sound);
                continue;
            }
            gain = Math.Max(0.00001f, sound.Volume * (sound.Kind == "MUSIC" ? music : effects));
            switch (sound.Player)
            {
                case AudioStreamPlayer flat:
                    flat.VolumeLinear = gain * (sound.Clip?.Tone.Volume ?? 1f);
                    if (sound.Entity is StoryHero && _hero.Player is { } him) flat.PitchScale = Math.Clamp((sound.Clip?.Tone.Pitch ?? 1f) * him.Pace, 0.0001f, 4f);
                    if (!flat.Playing && !flat.StreamPaused && step > 0f) Stop(sound);
                    break;
                case Speaker far:
                    far.Gain = gain;
                    if (sound.Entity is { Valid: true } on) far.GlobalPosition = GameSpace.ToGodot(on.Place);
                    if (!far.Playing && !far.StreamPaused && step > 0f) Stop(sound);
                    break;
            }
        }
        _sounds.RemoveAll(static s => s.Over);
        _hero.Tongue.Advance();
        foreach (var entity in _entities)
            if (entity is { Voiced: true, Valid: true } && entity != _hero) entity.Tongue.Advance();
        Mixer.Hush(_stage is { Speaks: true } || _sounds.Exists(s => s is { Kind: "SCENE" or "MOVIE", Status: 2 }), _sounds.Exists(s => s is { Kind: "CINEMATIC", Status: 2 }));
    }
}
