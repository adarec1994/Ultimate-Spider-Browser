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
    private const byte APerson = 1, AWalker = 2, ACar = 3, AShot = 4, Absent = 5, Lights = 6;
    private const float Seeable = 350f, Rested = 1.5f;
    private const int Farewells = 8;

    private readonly GameEntry?[] _pedestrians = new GameEntry?[2];
    private const int Faraway = 65000;

    private sealed class Telling
    {
        public readonly HashSet<int> Described = [];
        public readonly Dictionary<(byte Kind, int Tag), int> Present = [];
        public int Round;
    }

    private readonly Dictionary<int, Telling> _tellings = [];
    private Telling _telling = new();
    private HashSet<int> _described => _telling.Described;
    private Dictionary<(byte Kind, int Tag), int> _present => _telling.Present;
    private int _round => _telling.Round;

    private bool Unlearn(int tag)
    {
        bool known = false;
        foreach (var telling in _tellings.Values) known |= telling.Described.Remove(tag);
        return known;
    }

    private void Tell(News news, Action<BinaryWriter> tell)
    {
        if (!Mirrored || news is News.Hit or News.Hang or News.Walker or News.Car or News.Bowl or News.Flash) _city.Out?.Add(news, tell);
    }

    private const char Cried = '@';
    private readonly Dictionary<string, SoundTable> _cries = [];

    private bool Talk(PersonModel body, string cue, Cuts cuts = Cuts.In, int rank = Tongue.Low)
    {
        body.Mouth.Gain = _gain;
        return body.Mouth.Say(_voices, cue, cuts, rank, () => Quote(body.Tag, cue));
    }

    private bool Cry(PersonModel body, string group, Cuts cuts, int rank)
    {
        body.Mouth.Gain = _gain;
        return body.Mouth.Say(_assets, CriesOf(body), group, _random, cuts, rank, () => Quote(body.Tag, Cried + group));
    }

    private SoundTable CriesOf(PersonModel body)
    {
        string key = $"{body.Pack}/{body.Owner}";
        if (_cries.TryGetValue(key, out var table)) return table;
        _cries[key] = table = new SoundTable(_assets, []);
        foreach (byte[] entity in body.Entities())
            try { table.Read(entity); }
            catch (InvalidDataException e) { GD.PushWarning($"[Traffic] {key}: {e.Message}"); }
        return table;
    }

    private void Quote(int tag, string cue)
    {
        Voices++;
        Tell(News.Cue, to =>
        {
            to.Write((ushort)tag);
            to.Write(cue);
            to.Write(true);
        });
    }

    private void Trace(CarPerson gunman, int arm, Vector3 from, Vector3 to) => Tell(News.Tracer, w =>
    {
        w.Write((ushort)gunman.Tag);
        w.Write((byte)arm);
        w.Point(from);
        w.Point(to);
    });

    internal void Introduce()
    {
        _tellings.Clear();
        _telling = new();
    }

    internal void Introduce(int number)
    {
        if (_tellings.Remove(number, out var old) && old == _telling) _telling = new();
    }

    internal void Depict(Frames frames, float clock, Ally ally)
    {
        if (Mirrored) return;
        if (!_tellings.TryGetValue(ally.Number, out var telling)) _tellings[ally.Number] = telling = new();
        _telling = telling;
        _telling.Round++;
        var eye = ally.Latest.Eye;
        bool Seen(Vector3 at) => at.DistanceSquaredTo(eye) < Seeable * Seeable || at.DistanceSquaredTo(ally.Place) < Seeable * Seeable;
        foreach (var person in _people)
        {
            if (!person.Active || !person.Scripted && !Seen(person.Body.Root.GlobalPosition)) continue;
            if (_described.Add(person.Tag)) Describe(person);
            var to = Present(frames, APerson, person.Tag);
            person.Body.Glimpse(person, clock, ally.Number).Write(to);
        }
        foreach (var shot in _shots)
        {
            if (shot.Gone) continue;
            var to = Present(frames, AShot, shot.Tag);
            var pose = shot.Look.GlobalTransform;
            new ShotGlimpse { At = pose.Origin, Turn = pose.Basis.GetRotationQuaternion(), By = (ushort)shot.By.Tag, Arm = (byte)Math.Max(0, Array.IndexOf(shot.By.Body.Arms, shot.Arm)) }.Write(to);
        }
        if (_round % 2 == 0)
        {
            foreach (var walker in _walkers)
            {
                var root = _bodies[walker.Index].Root;
                if (!walker.Active || !Seen(root.GlobalPosition)) continue;
                var to = Present(frames, AWalker, walker.Index);
                new WalkerGlimpse
                {
                    At = root.GlobalPosition, Turn = root.GlobalBasis.GetRotationQuaternion(), Female = walker.Female, Swallowed = walker.Swallowed, Held = walker.Held != null,
                    Clip = (byte)Math.Max(0, Array.IndexOf(WalkerModel.Clips, walker.Clip)), Plays = (byte)walker.ClipSerial, Mood = (byte)walker.Mood, Look = (ushort)walker.Look, Speed = walker.Speed
                }.Write(to);
            }
            foreach (var ride in _cars) Depict(frames, ride, Seen);
        }
        if (_round % 40 == 1)
        {
            var to = frames.Record(Lights);
            var (green, axis, time) = _signals.State;
            to.Write((byte)((green ? 1 : 0) | axis << 1));
            to.Small(time);
        }
        foreach (var ((kind, tag), when) in _present.ToArray())
        {
            if (when >= _round - (kind == ACar ? 40 : 2)) continue;
            if (when < _round - (kind == ACar ? 40 : 2) - Farewells) _present.Remove((kind, tag));
            var to = frames.Record(Absent);
            to.Write(kind);
            to.Write((ushort)tag);
        }
        frames.Flush();
    }

    private BinaryWriter Present(Frames frames, byte kind, int tag)
    {
        _present[(kind, tag)] = _round;
        var to = frames.Record(kind);
        to.Write((ushort)tag);
        return to;
    }

    internal bool Shares(CarPerson person) => _described.Contains(person.Tag);
    internal bool Shares(Ride ride) => _described.Contains(ride.Tag);

    private void Parts(int tag) => Tell(News.Person, to =>
    {
        to.Write((ushort)tag);
        to.Write((byte)2);
    });

    private void Leaves(byte kind, int tag)
    {
        if (_present.TryGetValue((kind, tag), out int when) && when > _round - 40) _present[(kind, tag)] = _round - 41;
    }

    private void Depict(Frames frames, Ride ride, Func<Vector3, bool> seen)
    {
        var (car, view) = ride;
        if (ride.Kind is { } kind && car.Active && _described.Add(ride.Tag))
            Tell(News.Person, to =>
            {
                to.Write((ushort)ride.Tag);
                to.Write((byte)1);
                to.Write(kind.Pack);
                to.Write(kind.Name);
            });
        if (!car.Active || !seen(view.GlobalPosition))
        {
            Leaves(ACar, ride.Tag);
            return;
        }
        view.Opening ??= (seat, entering) => Tell(News.Door, to =>
        {
            to.Write((ushort)ride.Tag);
            to.Write((byte)seat);
            to.Write(entering);
        });
        bool rests = car.Parked && ride.Flight == null && ride.Loose == null;
        if (rests && _present.ContainsKey((ACar, ride.Tag)) && (_round / 2 + ride.Tag) % 10 != 0) return;
        var looks = CarLooks.None;
        if (car.Parked) looks |= CarLooks.Parked;
        if (car.Siren) looks |= CarLooks.Siren;
        if (view.Fire != null) looks |= CarLooks.Burning;
        if (ride.Loose != null) looks |= CarLooks.Loose;
        if (view.Flashes) looks |= CarLooks.Beacons;
        if (!view.Visible) looks |= CarLooks.Hidden;
        var pose = view.GlobalTransform;
        new CarGlimpse
        {
            Looks = looks, Style = view.Style, At = pose.Origin, Turn = pose.Basis.GetRotationQuaternion(), Speed = car.Speed, Steer = car.Steers, Pitch = car.Pitch, Roll = car.Roll,
            Damage = (byte)(car.NoseDamage | car.TailDamage << 4), Left = (ushort)Math.Clamp(car.Health - car.Hurt, 0, 65535), Most = (ushort)Math.Clamp(car.Health, 0, 65535)
        }.Write(Present(frames, ACar, ride.Tag));
    }

    private void Describe(CarPerson person) => Tell(News.Person, to =>
    {
        to.Write((ushort)person.Tag);
        to.Write((byte)0);
        to.Write(person.Scripted);
        to.Write((byte)person.Body.Role);
        to.Write(person.Body.Pack);
        to.Write(person.Body.Owner);
        to.Write(person.Body.Seed);
        to.Write(person.Fight.Team);
    });

    internal void Obey(int who, News news, BinaryReader from)
    {
        if (Mirrored || _city.AllyOf(who) is not { Body: { } mate }) return;
        switch (news)
        {
            case News.Hit:
            {
                int tag = from.ReadUInt16();
                var blow = from.Blow(mate.Find);
                if (_people.Find(p => p.Tag == tag) is not { Active: true } person) break;
                _aside = who;
                blow = blow with { Amount = Math.Clamp(blow.Amount, 0f, 1000f), Count = -blow.Count };
                if (person.State == Step.Fighting) ((IMark)person).Struck(blow);
                else person.Hit(blow with { Way = GameSpace.ToGodot(blow.Way), Spot = blow.Spot is { } spot ? GameSpace.ToGodot(spot) : null }, blow.By?.Name ?? "");
                person.Aside = who;
                _aside = 0;
                LookDangerous(mate);
                break;
            }
            case News.Hang:
            {
                int tag = from.ReadUInt16();
                var at = from.Point();
                float length = from.Small();
                if (_people.Find(p => p.Tag == tag) is IMark { Around: true } mark) mark.Hang(at, length, (mate.Web as WebStrand)?.Look);
                break;
            }
            case News.Walker:
                if (from.ReadUInt16() is var index && index < _walkers.Count) _walkers[index].Hit();
                LookDangerous(mate);
                break;
            case News.Car:
            {
                int tag = from.ReadUInt16(), damage = from.ReadUInt16();
                var at = from.Point();
                bool shot = from.ReadBoolean();
                if (_cars.Find(r => r.Tag == tag) is { Car.Active: true } ride) Hurt(ride, damage, at, shot);
                break;
            }
            case News.Bowl:
            {
                int tag = from.ReadUInt16(), harm = from.ReadUInt16();
                var speed = from.Point();
                if (_cars.Find(r => r.Tag == tag) is { } ride) Bowl(ride, speed.LimitLength(60f), 3f, Math.Min(harm, 1000), mate);
                break;
            }
            case News.Flash: ShowFlash(from, who); break;
            case News.Deed: Lend(who, mate, from); break;
        }
    }

    private void ShowFlash(BinaryReader from, int who = 0)
    {
        int tag = from.ReadUInt16();
        uint when = from.ReadUInt32();
        var at = from.Point();
        if (tag == 0) tag = Faraway + who;
        if (who != 0 && !Mirrored) _city.Out?.AddBut(who, News.Flash, to =>
        {
            to.Write((ushort)tag);
            to.Write(when);
            to.Point(at);
        });
        var ally = tag >= Faraway ? _city.AllyOf(tag - Faraway) : null;
        if (tag >= Faraway && ally is not { Shown: true }) return;
        var impacts = ally != null ? ally.Body.Impacts : _people.Find(p => p.Tag == tag)?.Body.Moves.Impacts;
        ally?.Body.Shows(when, at);
        foreach (var flash in impacts?.Effects(_assets, when) ?? [])
        {
            AddChild(flash);
            flash.GlobalPosition = at;
        }
    }
}
