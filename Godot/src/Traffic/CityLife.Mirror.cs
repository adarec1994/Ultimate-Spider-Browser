using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Patience = 1.2f, LongPatience = 4f;

    private sealed class Likeness(CarPerson person)
    {
        public readonly CarPerson Person = person;
        public readonly Track<PersonGlimpse> Seen = new();
    }

    private sealed class ShotLook
    {
        public readonly Track<ShotGlimpse> Seen = new();
        public Node3D? Look;
    }

    private sealed class Streaks(BulletLine line, Streak streak, Vector3 from, Vector3 to)
    {
        public readonly BulletLine Line = line;
        public readonly Streak Streak = streak;
        public readonly Vector3 From = from, To = to;
        public float Along;
    }

    private readonly Dictionary<int, Likeness> _likes = [];
    private readonly Dictionary<int, Track<WalkerGlimpse>> _strolling = [];
    private readonly Dictionary<int, Track<CarGlimpse>> _driving = [];
    private readonly Dictionary<int, ShotLook> _airborne = [];
    private readonly Dictionary<(int Tag, int Arm), Speaker> _firing = [];
    private readonly List<Streaks> _streaks = [];
    private readonly HashSet<int> _unknown = [];
    public bool Mirrored { get; private set; }

    internal void Mirror(bool on)
    {
        if (on == Mirrored) return;
        Mirrored = on;
        EndChase();
        foreach (var person in _people.ToArray()) Dismiss(person);
        foreach (var ride in _cars.ToArray())
        {
            if (ride.Kind != null) TakeAway(ride);
            else
            {
                Withdraw(ride);
                ride.View.Show(ride.Car, 0f, false);
            }
        }
        foreach (var walker in _walkers)
        {
            walker.Remove();
            _bodies[walker.Index].Show(walker);
            walker.Forwards = !on ? null : () => Tell(News.Walker, to => to.Write((ushort)walker.Index));
        }
        foreach (var shot in _shots) shot.Look.QueueFree();
        foreach (var shot in _airborne.Values) shot.Look?.QueueFree();
        foreach (var streak in _streaks) streak.Line.QueueFree();
        _shots.Clear();
        _gang.Clear();
        _turns.Clear();
        _grips.Clear();
        _loans.Clear();
        _likes.Clear();
        _strolling.Clear();
        _driving.Clear();
        _airborne.Clear();
        foreach (var noise in _firing.Values) if (IsInstanceValid(noise)) noise.QueueFree();
        _firing.Clear();
        _streaks.Clear();
        _unknown.Clear();
        _aside = 0;
        Introduce();
    }

    internal void Receive(byte[] message)
    {
        if (!Mirrored) return;
        using var from = new BinaryReader(new MemoryStream(message, 1, message.Length - 1));
        float when = from.ReadSingle();
        while (from.BaseStream.Position < from.BaseStream.Length)
        {
            byte kind = from.ReadByte();
            if (kind == Lights)
            {
                byte lights = from.ReadByte();
                _signals.State = ((lights & 1) != 0, lights >> 1 & 1, from.Small());
                continue;
            }
            if (kind == TokenGame.Paces)
            {
                _city.Tokens?.Receive(from);
                continue;
            }
            if (Story.Story.Speaks(kind))
            {
                if (_city.Echo is not { } echo) return;
                echo.Receive(kind, from, when);
                continue;
            }
            byte whose = kind == Absent ? from.ReadByte() : kind;
            int tag = from.ReadUInt16();
            switch (kind)
            {
                case APerson:
                    var seen = PersonGlimpse.Read(from, when);
                    if (_likes.TryGetValue(tag, out var like)) like.Seen.Add(seen);
                    break;
                case AWalker: Of(_strolling, tag).Add(WalkerGlimpse.Read(from, when)); break;
                case ACar: Of(_driving, tag).Add(CarGlimpse.Read(from, when)); break;
                case AShot:
                    if (!_airborne.TryGetValue(tag, out var shot)) _airborne[tag] = shot = new ShotLook();
                    shot.Seen.Add(ShotGlimpse.Read(from, when));
                    break;
                case Absent:
                    if (whose == APerson && _likes.TryGetValue(tag, out var person)) Leave(person.Seen);
                    else if (whose == AWalker && _strolling.TryGetValue(tag, out var walker)) Leave(walker);
                    else if (whose == ACar && _driving.TryGetValue(tag, out var car)) Leave(car);
                    else if (whose == AShot && _airborne.TryGetValue(tag, out var flies)) Leave(flies.Seen);
                    break;
                default: return;
            }
        }

        void Leave<T>(Track<T> track) where T : Glimpse
        {
            if (track.Last is { } last && last.When < when) track.Gone = MathF.Min(track.Gone, when);
        }

        static Track<T> Of<T>(Dictionary<int, Track<T>> known, int tag) where T : Glimpse
        {
            if (!known.TryGetValue(tag, out var track)) known[tag] = track = new Track<T>();
            return track;
        }
    }

    private void Meet(BinaryReader from)
    {
        int tag = from.ReadUInt16();
        byte kind = from.ReadByte();
        if (kind == 2)
        {
            if (_likes.Remove(tag, out var parting)) Dismiss(parting.Person);
            else if (RideOf(tag) is { Kind: not null } leaving) TakeAway(leaving);
            _driving.Remove(tag);
            return;
        }
        if (kind == 1)
        {
            string pack = from.ReadString(), name = from.ReadString();
            if (_cars.Exists(r => r.Tag == tag) || !_assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var home) || Bring(home, name) is not { } ride) return;
            ride.Tag = tag;
            return;
        }
        bool scripted = from.ReadBoolean();
        var role = (Cast)Math.Min(from.ReadByte(), (byte)Cast.Civilian);
        string where = from.ReadString(), owner = from.ReadString();
        int seed = from.ReadInt32();
        string team = from.ReadString();
        if (_likes.Remove(tag, out var old)) Dismiss(old.Person);
        var body = owner == "" ? PersonModel.Load(_assets, role, _random, where, seed)
            : _assets.TryGet($"game://packs/pc/{where}.PCPACK", out var file) ? PersonModel.Of(_assets, file, owner, _random, seed) : null;
        if (body == null)
        {
            if (_unknown.Add(tag)) GD.Print($"[Online] Cannot show {owner} of {where}.");
            return;
        }
        body.Tag = tag;
        body.Root.Name = $"Mirrored{tag}";
        body.Root.Visible = false;
        AddChild(body.Root);
        CarPerson person = null!;
        person = new CarPerson(this, body)
        {
            Scripted = scripted, Tag = tag, Forwards = blow =>
            {
                Tell(News.Hit, to =>
                {
                    to.Write((ushort)tag);
                    to.Blow(blow);
                });
                return true;
            },
            Ties = (at, length) => Tell(News.Hang, to =>
            {
                to.Write((ushort)tag);
                to.Point(at);
                to.Small(length);
            })
        };
        person.Fight.Team = team;
        _people.Add(person);
        _likes[tag] = new Likeness(person);
    }

    internal CarPerson? PersonOf(int tag) => _people.Find(p => p.Tag == tag);
    internal Ride? RideOf(int tag) => _cars.Find(r => r.Tag == tag);

    internal void Learn(News news, BinaryReader from)
    {
        if (!Mirrored) return;
        switch (news)
        {
            case News.Person: Meet(from); break;
            case News.Flash: ShowFlash(from); break;
            case News.Burst:
            {
                int tag = from.ReadUInt16();
                string name = from.ReadString();
                var at = from.Point();
                var way = from.Way();
                float left = from.Small();
                if (PersonOf(tag) is { } person && Burst(person.Body, name, at, way.IsZeroApprox() ? null : way) is { } burst && left > 0f) burst.Left = left;
                break;
            }
            case News.Noise:
            {
                int tag = from.ReadUInt16();
                string group = from.ReadString();
                var at = from.Point();
                int arm = from.ReadSByte();
                string surface = from.ReadString();
                float loud = from.Small();
                if (PersonOf(tag) is not { } person) break;
                var with = arm >= 0 && arm < person.Body.Arms.Length ? person.Body.Arms[arm] : null;
                bool runs = group == Firing && with is { Automatic: true };
                if (runs && _firing.Remove((tag, arm), out var noise) && IsInstanceValid(noise)) noise.QueueFree();
                if (FightSound(person.Body, group, at, with, surface, loud, runs) is { } speaker && runs) _firing[(tag, arm)] = speaker;
                break;
            }
            case News.Cue:
            {
                int tag = from.ReadUInt16();
                string cue = from.ReadString();
                from.ReadBoolean();
                var voice = tag < WalkerPool ? _bodies.ElementAtOrDefault(tag)?.Voice : PersonOf(tag)?.Body.Mouth;
                if (voice == null) break;
                voice.Gain = _gain;
                voice.Silence();
                if (cue[0] != Cried) voice.Say(_voices, cue);
                else if (PersonOf(tag)?.Body is { } body) voice.Say(_assets, CriesOf(body), cue[1..], _random, Cuts.In, Tongue.Low);
                Voices++;
                break;
            }
            case News.Tracer:
            {
                int tag = from.ReadUInt16(), arm = from.ReadByte();
                Vector3 start = from.Point(), end = from.Point();
                if (PersonOf(tag)?.Body is not { } body || arm >= body.Arms.Length || body.Arms[arm] is not { Streak: { } streak } gun || start.IsEqualApprox(end)) break;
                var line = new BulletLine(streak, streak.Art == "" ? null : _assets.ResolveTexture(gun.Item, streak.Art));
                AddChild(line);
                if (gun.Flying)
                {
                    if (Blocked(start, end) is { } wall) end = wall.Point;
                    _streaks.Add(new Streaks(line, streak, start, end));
                    break;
                }
                line.Draw(null, GameSpace.ToGodot(start), GameSpace.ToGodot(end));
                _beams.Add((line, streak.Stays));
                break;
            }
            case News.Explode:
            {
                int tag = from.ReadUInt16();
                if (RideOf(tag) is not { Car.Active: true } ride) break;
                Explode(ride);
                if (_driving.TryGetValue(tag, out var track) && track.Last is { } last) track.Gone = MathF.Min(track.Gone, last.When - 0.001f);
                break;
            }
            case News.Door:
            {
                int tag = from.ReadUInt16(), seat = from.ReadByte();
                RideOf(tag)?.View.OpenDoor(seat, from.ReadBoolean());
                break;
            }
        }
    }

    private void MirrorOn(float dt)
    {
        KeepGrips(dt);
        _signals.Advance(dt);
        _lamps?.Show(_signals);
        _voices?.Advance(dt);
        AdvanceHeroShots(dt);
        AdvanceWrecks(dt);
        for (int i = _beams.Count - 1; i >= 0; --i)
        {
            _beams[i] = _beams[i] with { Left = _beams[i].Left - dt };
            if (_beams[i].Left > 0f) continue;
            _beams[i].Line.QueueFree();
            _beams.RemoveAt(i);
        }
        for (int i = _streaks.Count - 1; i >= 0; --i)
        {
            var one = _streaks[i];
            float length = one.From.DistanceTo(one.To);
            one.Along += one.Streak.Speed * dt;
            if (one.Along >= length)
            {
                one.Line.QueueFree();
                _streaks.RemoveAt(i);
                continue;
            }
            var way = (one.To - one.From) / length;
            var place = one.From + way * one.Along;
            one.Line.Draw(GameSpace.ToGodot(place - way * MathF.Min(one.Streak.Trail, one.Along)), GameSpace.ToGodot(place), GameSpace.ToGodot(place + way * one.Streak.Length));
        }
        if (_city.ActiveHero?.Senses is { } sense && _people.Exists(p => p.Active && p.Fight.Warns)) sense.Warn();
    }

    internal void Show(float when, float dt)
    {
        if (!Mirrored) return;
        foreach (var like in _likes.Values)
        {
            var person = like.Person;
            if (like.Seen.At(when, Patience) is not var (from, to, share))
            {
                if (!person.Active || Gripped(APerson, person.Tag)) continue;
                person.Remove();
                person.Body.Vanish();
                continue;
            }
            var pose = GameSpace.ToGodot(new Transform3D(new Basis(from.Turn.Slerp(to.Turn, share)), from.At.Lerp(to.At, share)));
            person.Mirror(from, pose.Origin, pose.Basis.Z);
            person.Body.Mirror(person, from, to, share, when);
            person.Body.Hum?.Advance(from.At.DistanceTo(to.At) / MathF.Max(0.02f, to.When - from.When), !person.Hidden && !person.Fight.Asleep, _gain, dt);
        }
        foreach (var (tag, track) in _strolling)
        {
            if (tag >= _walkers.Count) continue;
            var walker = _walkers[tag];
            if (track.At(when, Patience) is not var (from, to, share))
            {
                if (Gripped(AWalker, tag)) continue;
                if (walker.Active) walker.Remove();
                _bodies[tag].Show(walker);
                continue;
            }
            if (walker.Female != from.Female) walker = Recast(tag, from.Female);
            var place = new Transform3D(new Basis(from.Turn.Slerp(to.Turn, share)), from.At.Lerp(to.At, share));
            var pose = GameSpace.ToGodot(place);
            walker.Mirror(pose.Origin, pose.Basis.Z, (Mood)Math.Min(from.Mood, (byte)Mood.Fed), WalkerModel.Clips[Math.Min(from.Clip, WalkerModel.Clips.Length - 1)], from.Plays, from.Speed, from.Look,
                from.Held ? place : null, from.Swallowed);
            _bodies[tag].Show(walker, dt);
        }
        foreach (var (tag, track) in _driving)
        {
            if (RideOf(tag) is not { } ride) continue;
            var (car, view) = ride;
            if (track.At(when, LongPatience) is not var (from, to, share))
            {
                if (!car.Active || Gripped(ACar, tag)) continue;
                car.Remove();
                view.Show(car, 0f, false);
                continue;
            }
            if (!car.Active || view.Style != from.Style) view.Wear(from.Style);
            var place = new Transform3D(new Basis(from.Turn.Slerp(to.Turn, share)), from.At.Lerp(to.At, share));
            var pose = GameSpace.ToGodot(place);
            car.Mirror(from, pose.Origin, pose.Basis.Z, dt);
            view.Show(car, dt, _city.IsNight, !_city.Rests(view));
            view.Visible = !from.Is(CarLooks.Hidden);
            if (from.Is(CarLooks.Loose)) view.GlobalTransform = place;
            if (from.Is(CarLooks.Burning)) view.Ignite(view.Fire == null ? Effect("fx_fire_1m") : null, _random);
            if (from.Is(CarLooks.Beacons) != view.Flashes)
            {
                if (from.Is(CarLooks.Beacons)) LightUp(view);
                else view.Beacons([]);
            }
            view.Sounds?.Advance(car, MathF.Sqrt(Flat(car.Position - _eye)), _gain, dt);
        }
        ShowGrips();
        foreach (var (key, noise) in _firing.ToArray())
            if (PersonOf(key.Tag) is { Active: true } person) Carry(noise, person.Body, key.Arm);
            else
            {
                if (IsInstanceValid(noise)) noise.QueueFree();
                _firing.Remove(key);
            }
        List<int>? gone = null;
        foreach (var (tag, shot) in _airborne)
        {
            if (shot.Seen.At(when, 0.3f) is not var (from, to, share))
            {
                if (shot.Look != null || shot.Seen.Last is { } last && when > last.When + 0.3f) (gone ??= []).Add(tag);
                continue;
            }
            if (shot.Look == null)
            {
                if (PersonOf(from.By)?.Body is not { } body || from.Arm >= body.Arms.Length || body.Arms[from.Arm].Missile is not { } what) continue;
                AddChild(shot.Look = Seen(body, what.Look, body.Arms[from.Arm].Name));
                Hum(shot.Look, body, body.Arms[from.Arm]);
            }
            shot.Look.GlobalTransform = new Transform3D(new Basis(from.Turn.Slerp(to.Turn, share)), from.At.Lerp(to.At, share));
        }
        if (gone != null)
            foreach (int tag in gone)
            {
                _airborne[tag].Look?.QueueFree();
                _airborne.Remove(tag);
            }
    }

    private Walker Recast(int index, bool female)
    {
        var known = _walkers[index];
        if (_pedestrians[female ? 1 : 0] is not { } entry) return known;
        var old = _bodies[index];
        var body = new WalkerModel(_assets, entry, female, _clothes);
        (body.Root.Name, body.Root.Visible) = ($"Ped{index}{(female ? "F" : "M")}", false);
        AddChild(body.Root);
        old.Root.QueueFree();
        _bodies[index] = body;
        return _walkers[index] = new Walker(this, index, female) { Forwards = known.Forwards };
    }
}
