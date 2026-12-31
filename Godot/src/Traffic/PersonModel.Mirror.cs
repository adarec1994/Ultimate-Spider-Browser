using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal sealed partial class PersonModel
{
    private const float Blends = 0.12f, Slips = 0.2f, Slight = 0.001f;
    private byte _plays;
    private int _mirrored = -1;
    private Dictionary<uint, string>? _named;

    public int Seed { get; private set; }
    public string Owner { get; }
    public int Tag { get; set; }

    public PersonGlimpse Glimpse(CarPerson person, float when, int seat)
    {
        var fight = person.Fight;
        bool fights = person.State == Step.Fighting || person.Guns;
        var pose = Root.GlobalTransform;
        var seen = new PersonGlimpse
        {
            When = when, At = pose.Origin, Turn = pose.Basis.GetRotationQuaternion(), Plays = _plays, Stance = (byte)fight.Stance, Left = fight.Health.Points, Most = fight.Health.Most
        };
        var looks = Looks.None;
        if (Root.Visible) looks |= Looks.Shown;
        if (_webs is { Visible: true }) looks |= Looks.Webbed;
        if (fights) looks |= Looks.Fights;
        if (Array.Exists(_held, w => w is { Visible: true })) looks |= Looks.Armed;
        if (person.Aside == seat && fight.Warns) looks |= Looks.Warns;
        if (person.Marked) looks |= Looks.Marked;
        if (person.Hidden) looks |= Looks.Hidden;
        if (fight.Done) looks |= Looks.Tied;
        if (fight.Loops) looks |= Looks.Rounds;
        if (person.InsideCar) looks |= Looks.Inside;
        if (fight.Asleep) looks |= Looks.Asleep;
        if (person.Overlooked) looks |= Looks.Overlooked;
        string clip = _player.AssignedAnimation;
        if (clip != "" && _player.HasAnimation(clip))
        {
            bool runs = _player.IsPlaying();
            (seen.Clip, seen.Time) = (GameAssets.Hash(clip), (float)(runs ? _player.CurrentAnimationPosition : _player.GetAnimation(clip).Length));
            seen.Rate = runs && _player.Active ? _player.SpeedScale : 0f;
            if (_player.GetAnimation(clip).LoopMode == Animation.LoopModeEnum.Linear) looks |= Looks.Rounds;
            else looks &= ~Looks.Rounds;
        }
        if (fights && fight.Move is { } move && fight.Moves.Aimed(move.Clip) != null) (looks, seen.Aims) = (looks | Looks.Aimed, fight.AimsAt);
        if (_bones is { } bones && (fight.Falling != null ? fight.Doll : fight.Slump) is { } doll && fights)
        {
            looks |= Looks.Limp;
            seen.Limbs = new Quaternion[Math.Min(bones.GetBoneCount(), 100)];
            for (int i = 0; i < seen.Limbs.Length; i++)
            {
                seen.Limbs[i] = bones.GetBonePoseRotation(i);
                var at = bones.GetBonePosePosition(i);
                if (at.DistanceSquaredTo(bones.GetBoneRest(i).Origin) > Slight * Slight) seen.Moves.Add(((byte)i, at));
            }
            if (fight.Perch is { } perch) (looks, seen.Perch, seen.Rope) = (looks | Looks.Hung, GameSpace.ToGodot(perch), GameSpace.ToGodot(doll.PartPosition(doll.Held)));
        }
        seen.Looks = looks;
        return seen;
    }

    private string Named(uint clip)
    {
        if (_named == null)
        {
            _named = [];
            foreach (var name in _player.GetAnimationList()) _named[GameAssets.Hash(name.ToString())] = name.ToString();
        }
        return _named.GetValueOrDefault(clip, "");
    }

    public void Vanish()
    {
        Root.Visible = _limp = false;
        _player.Active = false;
        _fade.Stop();
        _sight?.Stop();
        _mirrored = -1;
    }

    public void Mirror(CarPerson person, PersonGlimpse from, PersonGlimpse to, float share, float when)
    {
        Root.Visible = from.Is(Looks.Shown);
        if (Staged)
        {
            _player.Active = false;
            _mirrored = -1;
            return;
        }
        if (!Root.Visible)
        {
            _player.Active = false;
            return;
        }
        Root.GlobalTransform = new Transform3D(new Basis(from.Turn.Slerp(to.Turn, share)), from.At.Lerp(to.At, share));
        foreach (var weapon in _held)
            if (weapon != null) weapon.Visible = from.Is(Looks.Armed);
        if (_webs != null && _webs.Visible != from.Is(Looks.Webbed))
        {
            _webs.Visible = from.Is(Looks.Webbed);
            if (_webs.Visible) Dye(_webs, Player.WebStrand.Dye);
        }
        _line.Visible = from.Is(Looks.Hung);
        if (from.Is(Looks.Limp) && _bones is { } bones)
        {
            if (!_limp)
            {
                _player.Active = false;
                _fade.Stop();
                _sight?.Stop();
                (_limp, _mirrored) = (true, -1);
            }
            bool both = to.Limbs.Length == from.Limbs.Length;
            for (int i = 0; i < from.Limbs.Length && i < bones.GetBoneCount(); i++)
                bones.SetBonePoseRotation(i, both ? from.Limbs[i].Slerp(to.Limbs[i], share) : from.Limbs[i]);
            foreach (var (bone, at) in from.Moves)
                if (bone < bones.GetBoneCount()) bones.SetBonePosePosition(bone, at);
            if (from.Is(Looks.Hung)) _line.Stretch(from.Perch, to.Is(Looks.Hung) ? from.Rope.Lerp(to.Rope, share) : from.Rope);
            return;
        }
        if (_limp)
        {
            _limp = false;
            _fade.Start(_bones!, 2f / 15f);
        }
        _player.Active = true;
        string clip = Named(from.Clip);
        if (clip == "") return;
        bool rounds = from.Is(Looks.Rounds);
        float length = (float)_player.GetAnimation(clip).Length, now = from.Time + Math.Max(0f, when - from.When) * from.Rate;
        now = rounds && length > 0f ? now % length : Math.Min(now, length);
        if (_mirrored != from.Plays)
        {
            _mirrored = from.Plays;
            _player.GetAnimation(clip).LoopMode = rounds ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            if (_bones != null) _fade.Start(_bones, Blends);
            _player.Stop(true);
            _player.Play(clip);
            _player.Seek(now, true);
        }
        else
        {
            float off = _player.IsPlaying() ? MathF.Abs((float)_player.CurrentAnimationPosition - now) : from.Rate == 0f || now >= length ? 0f : 1f;
            if (rounds) off = MathF.Min(off, MathF.Abs(length - off));
            if (from.Rate == 0f || off > Slips)
            {
                if (!_player.IsPlaying() && now < length) _player.Play(clip);
                if (_player.IsPlaying()) _player.Seek(now, true);
            }
        }
        _player.SpeedScale = from.Rate;
        var aimed = from.Is(Looks.Aimed) ? person.Fight.Moves.Aimed(clip) : null;
        var (across, up) = aimed?.Shares(from.Aims, person.Forward) ?? default;
        _sight?.Follow(aimed, across, up);
    }
}
