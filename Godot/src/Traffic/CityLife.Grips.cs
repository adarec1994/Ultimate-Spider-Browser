using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const byte GripSeizes = 0, GripMoves = 1, GripFrees = 2, GripEats = 3, GripThrows = 4, GripLowers = 5, GripBites = 6;
    private const float Tells = 1f / 25f, Lingers = 0.4f, Forgotten = 1.5f, Handy = 16f;

    private sealed class Grip
    {
        public Transform3D At;
        public Vector3 Speed;
        public float Left = float.PositiveInfinity, Due;
        public bool Gone;
    }

    private sealed class Loan
    {
        public required int Who;
        public IPrey? Prey;
        public ILoad? Load;
        public Transform3D Now, Goal;
        public float Quiet;
    }

    private readonly Dictionary<(byte Kind, int Tag), Grip> _grips = [];
    private readonly Dictionary<(byte Kind, int Tag), Loan> _loans = [];
    public int Lent => _loans.Count;

    internal IPrey Grasp(IPrey prey) => !Mirrored ? prey : prey switch
    {
        Walker walker => new FarPrey(this, prey, (AWalker, walker.Index)),
        CarPerson person => new FarPrey(this, prey, (APerson, person.Tag)),
        _ => prey
    };

    internal ILoad Grasp(ILoad load) => Mirrored && load.Thing is Ride ride ? new FarLoad(this, load, ride) : load;

    private void Deed(byte verb, (byte Kind, int Tag) key, Action<BinaryWriter>? tell = null) => _city.Out?.Add(News.Deed, to =>
    {
        to.Write(verb);
        to.Write(key.Kind);
        to.Write((ushort)key.Tag);
        tell?.Invoke(to);
    });

    private Grip Take((byte Kind, int Tag) key, Transform3D at)
    {
        var grip = _grips[key] = new Grip { At = at };
        Deed(GripSeizes, key, to => to.Pose3(at));
        return grip;
    }

    private void Haul((byte Kind, int Tag) key, Grip grip, Transform3D at)
    {
        grip.At = at;
        if (grip.Due > 0f) return;
        grip.Due = Tells;
        Deed(GripMoves, key, to => to.Pose3(at));
    }

    private void KeepGrips(float dt)
    {
        foreach (var (key, grip) in _grips.ToArray())
        {
            grip.Due -= dt;
            if ((grip.Left -= dt) <= 0f)
            {
                _grips.Remove(key);
                continue;
            }
            if (grip.Speed == Vector3.Zero) continue;
            grip.Speed += Vector3.Down * (9.8f * dt);
            grip.At.Origin += grip.Speed * dt;
        }
    }

    private bool Gripped(byte kind, int tag) => _grips.ContainsKey((kind, tag));

    private void ShowGrips()
    {
        foreach (var ((kind, tag), grip) in _grips)
        {
            Node3D? shown = kind switch { AWalker => _bodies.ElementAtOrDefault(tag)?.Root, APerson => PersonOf(tag)?.Body.Root, _ => RideOf(tag)?.View };
            if (shown == null || !IsInstanceValid(shown)) continue;
            shown.GlobalTransform = grip.At;
            if (grip.Gone) shown.Visible = false;
        }
    }

    private void Lend(int who, SpiderMan mate, BinaryReader from)
    {
        byte verb = from.ReadByte();
        var key = (Kind: from.ReadByte(), Tag: (int)from.ReadUInt16());
        if (verb == GripSeizes)
        {
            var at = from.Pose3();
            if (_loans.ContainsKey(key) || at.Origin.DistanceTo(mate.GlobalPosition) > Handy) return;
            var loan = new Loan { Who = who, Now = at, Goal = at };
            if (key.Kind == ACar)
            {
                if (_cars.Find(r => r.Tag == key.Tag) is not { Car: { Active: true, Disabled: false }, Flight: null } ride || ride.Occupied && !ride.Told) return;
                loan.Load = new CarLoad(this, ride);
            }
            else
            {
                IPrey? prey = key.Kind == AWalker ? _walkers.ElementAtOrDefault(key.Tag) : _people.Find(p => p.Tag == key.Tag);
                if (prey is not { Graspable: true }) return;
                prey.Seize(prey.Real is Walker ? "runscream" : "feed_loop", at);
                Cry(prey, "thug_hit");
                loan.Prey = prey;
            }
            _loans[key] = loan;
            LookDangerous(mate);
            return;
        }
        if (!_loans.TryGetValue(key, out var held) || held.Who != who) return;
        held.Quiet = 0f;
        switch (verb)
        {
            case GripMoves: held.Goal = from.Pose3(); break;
            case GripBites when from.Small() is var harm and > 0f && float.IsFinite(harm):
                if (held.Prey is { Fed: true } bitten) bitten.Bite(harm);
                break;
            case GripFrees:
                var last = from.Pose3();
                _loans.Remove(key);
                if (held.Prey is { Fed: true } dropped)
                {
                    dropped.Carry(last);
                    dropped.Discard();
                }
                break;
            case GripEats:
                _loans.Remove(key);
                if (held.Prey is not { Fed: true } eaten) break;
                eaten.Swallowed = true;
                eaten.Vanish();
                break;
            case GripThrows:
                Vector3 speed = from.Way(), spin = from.Way();
                float gravity = from.Small();
                _loans.Remove(key);
                if (held.Load is not { Usable: true } load) break;
                load.Throw(speed, spin, gravity, null);
                if (load.Thing is Ride { Flight: { } flight }) flight.Hit.Add(mate);
                Heaves(load, true);
                break;
            case GripLowers:
                _loans.Remove(key);
                if (held.Load is { Usable: true } put) put.Drop();
                break;
        }
    }

    private void KeepLoans(float dt)
    {
        foreach (var (key, loan) in _loans.ToArray())
        {
            loan.Now = loan.Now.InterpolateWith(loan.Goal, 1f - MathF.Exp(-22f * dt));
            bool there = loan.Prey?.Fed ?? loan.Load is { Usable: true };
            if (there && (loan.Quiet += dt) < Forgotten)
            {
                loan.Prey?.Carry(loan.Now);
                loan.Load?.Carry(GameSpace.ToGodot(loan.Now));
                continue;
            }
            _loans.Remove(key);
            if (!there) continue;
            loan.Prey?.Discard();
            loan.Load?.Drop();
        }
    }

    private sealed class FarPrey(CityLife life, IPrey prey, (byte Kind, int Tag) key) : IPrey, IMark
    {
        private Grip? _grip;
        private bool _gone;
        private IMark Mark => (IMark)prey;
        public IPrey Real => prey;
        public bool Active => !_gone && (prey.Active || _grip != null);
        public Vector3 Position => prey.Position;
        public bool Edible => prey.Edible;
        public bool Graspable => prey.Graspable;
        public bool Fed => _grip != null;
        public Transform3D? Held => _grip?.At;
        public bool Swallowed { get; set; }

        public void Seize(string clip, Transform3D at)
        {
            if (_grip == null) _grip = life.Take(key, at);
            else life.Haul(key, _grip, at);
        }

        public void Carry(Transform3D at)
        {
            if (_grip != null) life.Haul(key, _grip, at);
        }

        public bool Bite(float damage)
        {
            if (_grip != null) life.Deed(GripBites, key, to => to.Small(damage));
            return prey.Points > damage;
        }

        public float Points => prey.Points;
        public void Fling(Transform3D from) => Discard();

        public void Discard()
        {
            if (_grip is not { } grip) return;
            grip.Left = Lingers;
            life.Deed(GripFrees, key, to => to.Pose3(grip.At));
            _grip = null;
        }

        public void Vanish()
        {
            if (_grip is { } grip)
            {
                (grip.Gone, grip.Left) = (true, 3f * Lingers);
                life.Deed(GripEats, key);
            }
            (_grip, _gone) = (null, true);
        }

        Vector3 IMark.Place => _grip?.At.Origin ?? Mark.Place;
        Vector3 IMark.Ahead => Mark.Ahead;
        bool IMark.Around => _grip == null && Mark.Around;
        bool IMark.Standing => Mark.Standing;
        bool IMark.Alive => Mark.Alive;
        string IMark.Surface => Mark.Surface;
        bool IMark.Expects(in Blow blow, float soon) => false;
        bool IMark.Struck(in Blow blow) => prey is CarPerson { Forwards: { } tells } && tells(blow);
        void IMark.Hang(Vector3 from, float length, Material? web) => Mark.Hang(from, length, web);
    }

    private sealed class FarLoad(CityLife life, ILoad load, Ride ride) : ILoad
    {
        private readonly (byte Kind, int Tag) _key = (ACar, ride.Tag);
        private Grip? _grip;
        private bool _done;
        public object Thing => load.Thing;
        public bool Here => load.Here;
        public bool Usable => !_done && IsInstanceValid(ride.View);
        public bool Is(object thing) => load.Is(thing);
        public Transform3D Pose => load.Pose;
        public Vector3 Half => load.Half;
        public Vector3 Middle => load.Middle;
        public float Apart => load.Apart;
        public void Claim() => load.Claim();

        public void Carry(Transform3D pose)
        {
            var at = GameSpace.ToGodot(pose);
            if (_grip == null) _grip = life.Take(_key, at);
            else life.Haul(_key, _grip, at);
            ride.View.GlobalTransform = at;
        }

        public void Throw(Vector3 speed, Vector3 spin, float gravity, Brawler? by)
        {
            if (_grip is { } grip) (grip.Speed, grip.Left) = (GameSpace.ToGodot(speed), Lingers);
            if (_grip != null) life.Deed(GripThrows, _key, to =>
            {
                to.Way(speed);
                to.Way(spin);
                to.Small(gravity);
            });
            (_grip, _done) = (null, true);
        }

        public void Drop()
        {
            if (_grip is { } grip)
            {
                grip.Left = Lingers;
                life.Deed(GripLowers, _key);
            }
            (_grip, _done) = (null, true);
        }

        public void Lose() => Drop();
    }
}
