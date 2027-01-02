using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Soft = 5f, Loud = 20f, Harder = 2f, FlightTime = 20f, Struck = 10f, Grazed = 5f, Bounce = 0.1f;
    private const ulong Pause = 18;
    private static readonly PhysicsMaterial Tin = new() { Friction = 0.8f, Bounce = Bounce };

    internal sealed class Flight(Ride ride, RigidBody3D body, Transform3D middle, Brawler? by)
    {
        public Ride Ride => ride;
        public RigidBody3D Body => body;
        public Transform3D Middle => middle;
        public Brawler? By => by;
        public readonly HashSet<object> Hit = [];
        public Vector3 Speed = body.LinearVelocity;
        public float Time, Rest;
    }

    private readonly List<Flight> _flights = [];
    public int Flying => _flights.Count;

    internal void Toss(Ride ride, Vector3 speed, float stray, float gravity = 1f, Brawler? by = null)
    {
        if (!ride.Car.Active) return;
        var pose = ride.Loose ?? ride.View.GlobalTransform.Orthonormalized();
        End(ride);
        Unhitch(ride);
        var bounds = ride.View.Bounds;
        var middle = new Transform3D(Basis.Identity, bounds.GetCenter());
        var body = new RigidBody3D
        {
            Name = "Flight", CollisionLayer = 0, CollisionMask = 1, Mass = 1200f, GravityScale = gravity, PhysicsMaterialOverride = Tin, CanSleep = false,
            LinearDamp = 0f, AngularDamp = 0.3f, LinearDampMode = RigidBody3D.DampMode.Replace, AngularDampMode = RigidBody3D.DampMode.Replace, ContinuousCd = true
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = bounds.Size * new Vector3(0.94f, 0.9f, 0.97f) } });
        AddChild(body);
        body.GlobalTransform = pose * middle;
        Vector3 Shaken() => new(Swing(stray), Swing(stray), Swing(stray));
        body.LinearVelocity = GameSpace.ToGodot(speed) + Shaken();
        body.AngularVelocity = Shaken();
        ride.Loose = pose;
        ride.Flight = new Flight(ride, body, middle, by);
        _flights.Add(ride.Flight);
        Raise("PROP_PHYSICS_START", ride, ride.Car.Position);
    }

    private void Unhitch(Ride ride)
    {
        if (ride.Car.Parked && ride.Loose != null) return;
        int points = ride.Car.Health - ride.Car.Hurt;
        ride.Car.Park(GameSpace.ToGodot(ride.View.GlobalPosition), ride.Car.Forward, Math.Max(1, ride.Car.Health));
        ride.Car.Repair(points);
        ride.Car.OpenToDrivers = false;
    }

    internal void Hang(Ride ride, Transform3D pose)
    {
        if (!ride.Car.Active) return;
        End(ride);
        Unhitch(ride);
        ride.Loose = GameSpace.ToGodot(pose.Orthonormalized());
        ride.Car.Drift(pose.Origin);
        ride.View.GlobalTransform = ride.Loose.Value;
    }

    private void End(Ride ride)
    {
        if (ride.Flight is not { } flight) return;
        _flights.Remove(flight);
        ride.Flight = null;
        flight.Body.QueueFree();
    }

    private void AdvanceFlights(float dt)
    {
        for (int i = _flights.Count - 1; i >= 0; --i)
        {
            if (i >= _flights.Count) continue;
            var flight = _flights[i];
            var (ride, body) = (flight.Ride, flight.Body);
            if (!ride.Car.Active)
            {
                End(ride);
                continue;
            }
            flight.Time += dt;
            var pose = body.GlobalTransform.Orthonormalized() * flight.Middle.AffineInverse();
            ride.Loose = pose;
            ride.Car.Drift(GameSpace.ToGodot(pose.Origin));
            ride.View.GlobalTransform = pose;
            Vector3 speed = body.LinearVelocity, falls = flight.Speed + Vector3.Down * 9.8f * body.GravityScale * dt;
            flight.Speed = speed;
            Strike(flight, falls);
            float blow = (speed - falls).Length() / (1f + Bounce);
            if (blow > Soft && Engine.GetPhysicsFrames() is var now && now >= ride.Rang)
            {
                ride.Rang = now + Pause;
                ride.View.Sounds?.Shot("imp_from_throw", _gain * Math.Min(1f, (blow - Soft) / (Loud - Soft)));
            }
            if (blow > Soft && (int)((blow - Soft) * Harder) is > 0 and var damage)
            {
                Hurt(ride, damage, ride.Car.Position);
                if (!ride.Car.Active)
                {
                    End(ride);
                    Raise("PROP_PHYSICS_STOP", ride, ride.Car.Position);
                    continue;
                }
            }
            bool still = speed.LengthSquared() + body.AngularVelocity.LengthSquared() <= RestSpeed;
            flight.Rest = still ? flight.Rest + dt : 0f;
            if (flight.Rest < RestTime && flight.Time < FlightTime) continue;
            End(ride);
            if (pose.Basis.Y.Y > 0.95f && ride.Car.Health > ride.Car.Hurt)
            {
                var (points, most) = (ride.Car.Health - ride.Car.Hurt, ride.Car.Health);
                ride.Car.Park(ride.Car.Position, GameSpace.ToGodot(pose.Basis.Z), most);
                ride.Car.Repair(points);
                ride.Loose = null;
            }
            Raise("PROP_PHYSICS_STOP", ride, ride.Car.Position);
        }
    }

    private void Strike(Flight flight, Vector3 speed)
    {
        if (speed.LengthSquared() < 4f) return;
        _city.Crash(flight.Body.GlobalTransform, flight.Ride.View.Bounds.Size, flight.Ride, speed, Grazed, flight.Hit);
        var half = flight.Ride.View.Bounds.Size * 0.5f + Vector3.One * 0.45f;
        var inverse = flight.Body.GlobalTransform.AffineInverse();
        bool Touches(Vector3 at)
        {
            var local = (inverse * GameSpace.ToGodot(at)).Abs();
            return local.X < half.X && local.Y < half.Y && local.Z < half.Z;
        }
        EachSide(() =>
        {
            if (Him is not { Down: false } hero || _hero is not { } spot || hero.Aboard || !Touches(spot) || !flight.Hit.Add(hero) ||
                !hero.Suffer(new Blow(Struck, Harm.Directed, speed, "Enter_Prop_Physics"), speed.LimitLength(10f))) return;
            if (flight.By is { } by) LastAttacker = Whose(by);
            EmitSignal(SignalName.HeroHit, Struck, flight.Body.GlobalPosition);
        });
        foreach (var walker in _walkers)
            if (walker.Active && Touches(walker.Position) && flight.Hit.Add(walker)) walker.Ram(Grazed, GameSpace.ToGodot(speed));
        foreach (var person in _people)
            if (person.Active && !person.InsideCar && person.Fight != flight.By && Touches(person.Nearest(flight.Ride.Car.Position)) && flight.Hit.Add(person) &&
                person.Rammed?.Invoke(flight.Ride, GameSpace.ToGodot(speed)) != true)
                person.Hit(new Blow(Grazed, Harm.Directed, GameSpace.ToGodot(speed), "Enter_Prop_Physics"));
        foreach (var other in _cars.ToArray())
            if (other != flight.Ride && other.Car.Active && Flat(other.Car.Position - flight.Ride.Car.Position) < 16f && Touches(other.Car.Position + Vector3.Up * 0.3f) &&
                flight.Hit.Add(other)) Hurt(other, (int)Grazed, other.Car.Position);
    }

    private sealed class CarLoad(CityLife life, Ride ride) : ILoad
    {
        public object Thing => ride;
        public bool Here => ride.Car.Active && IsInstanceValid(ride.View);
        public bool Usable => ride.Car is { Active: true, Disabled: false } && ride.Flight == null;
        public bool Is(object thing) => ride == thing;
        public Transform3D Pose => GameSpace.ToGodot(ride.View.GlobalTransform.Orthonormalized());
        public Vector3 Half => ride.View.Bounds.Size * 0.5f;
        public Vector3 Middle => GameSpace.ToGodot(ride.View.GlobalTransform * ride.View.Bounds.GetCenter());
        public float Apart => ride.View.Model.Handle?.Apart ?? 1f;
        public void Claim() => ride.Car.Repair(20);
        public void Carry(Transform3D pose) => life.Hang(ride, pose);
        public void Throw(Vector3 speed, Vector3 spin, float gravity, Brawler? by)
        {
            life.Toss(ride, speed, 0f, gravity, by);
            if (ride.Flight is not { } flight) return;
            flight.Body.AngularVelocity = GameSpace.ToGodot(spin);
            if (by == null && life._city.ActiveHero is { } hero) flight.Hit.Add(hero);
        }

        public void Drop() => life.Toss(ride, Vector3.Zero, 0f);
        public void Lose() => life.Withdraw(ride);
    }

    internal ILoad? Within(Vector3 spot, Vector3 ahead)
    {
        Ride? best = null;
        float nearest = float.MaxValue;
        foreach (var ride in _cars)
        {
            if (ride.Car is not { Active: true, Disabled: false } || ride.Flight != null || ride.Occupied && !ride.Told || ride.Rooted || ride.View.Model.Handle is not { } handle) continue;
            var pose = GameSpace.ToGodot(ride.View.GlobalTransform.Orthonormalized());
            var way = pose.Origin - spot;
            if (way.LengthSquared() >= nearest || way.Dot(ahead) < 0f || !handle.Reaches(pose, spot)) continue;
            (best, nearest) = (ride, way.LengthSquared());
        }
        return best == null ? null : new CarLoad(this, best);
    }

    internal ILoad? Liftable(Vector3 from, Vector3 look, float reach)
    {
        Ride? best = null;
        float nearest = reach;
        foreach (var ride in _cars)
        {
            if (ride.Car is not { Active: true, Disabled: false } || ride.Flight != null || ride.Occupied && !ride.Told || ride.Rooted || ride.View.Model.Handle == null) continue;
            var way = ride.View.GlobalPosition - from;
            float far = way.Length(), ahead = new Vector3(way.X, 0f, way.Z).Normalized().Dot(look);
            if (far * (1.6f - 0.6f * ahead) >= nearest || ahead < 0.5f) continue;
            (best, nearest) = (ride, far * (1.6f - 0.6f * ahead));
        }
        return best == null ? null : Grasp(new CarLoad(this, best));
    }

    ILoad? IBrawlWorld.Load(Brawler who, Vector3? target)
    {
        const float Upright = 0.9f, FromTarget = 95f;
        Func<ILoad>? best = null;
        float least = float.MaxValue, nearest = who.Moves.Number("min_dist", 0f), furthest = who.Moves.Number("max_dist", 30f);
        void Consider(Vector3 place, Vector3 middle, Func<ILoad> load)
        {
            float mine = place.DistanceSquaredTo(who.Position), cost = mine;
            if (target is { } there)
            {
                float theirs = place.DistanceSquaredTo(there);
                if (mine < nearest * nearest || mine > furthest * furthest || theirs > FromTarget * FromTarget) return;
                cost = 0.25f * theirs + 0.75f * mine;
            }
            if (cost >= least || target is { } goal && (Obstructed(who.Position, middle) || Obstructed(middle, goal))) return;
            (best, least) = (load, cost);
        }
        foreach (var ride in _cars)
            if (ride.Car is { Active: true, Disabled: false } car && ride.Flight == null && !ride.Occupied && !ride.Invulnerable && ride.View.GlobalBasis.Y.Y >= Upright)
                Consider(car.Position, car.Position + Vector3.Up * 0.5f, () => new CarLoad(this, ride));
        foreach (var (thing, load) in _city.Story?.Loads() ?? [])
            if (thing.Basis.Y.Y >= Upright) Consider(thing.Origin, thing.Origin + Vector3.Up * 0.5f, load);
        return best?.Invoke();
    }

    internal int Bowls(Vector3 from, Vector3 to, float radius, Vector3 speed, float stray, int harm)
    {
        int many = 0;
        foreach (var ride in _cars.ToArray())
        {
            if (!ride.Car.Active || Tumbles(ride) || ride.Invulnerable || !IsInstanceValid(ride.View)) continue;
            var inverse = ride.View.GlobalTransform.AffineInverse();
            var box = ride.View.Bounds;
            bool near = false;
            for (int i = 0; i <= 2 && !near; ++i)
            {
                var spot = inverse * from.Lerp(to, 0.5f * i);
                near = spot.DistanceSquaredTo(spot.Clamp(box.Position, box.End)) < radius * radius;
            }
            if (!near || Engine.GetPhysicsFrames() < ride.Bowled) continue;
            ride.Bowled = Engine.GetPhysicsFrames() + Between;
            ++many;
            if (!Mirrored)
            {
                Bowl(ride, GameSpace.ToGodot(speed), stray, harm, _city.ActiveHero);
                continue;
            }
            Tell(News.Bowl, to =>
            {
                to.Write((ushort)ride.Tag);
                to.Write((ushort)harm);
                to.Point(GameSpace.ToGodot(speed));
            });
        }
        return many;
    }

    private void Bowl(Ride ride, Vector3 speed, float stray, int harm, SpiderMan? by)
    {
        if (!ride.Car.Active || Tumbles(ride)) return;
        if (harm > 0) Hurt(ride, harm, ride.Car.Position);
        if (!ride.Car.Active) return;
        Toss(ride, speed, stray, 1.5f);
        if (ride.Flight != null && by != null) ride.Flight.Hit.Add(by);
    }

    private const ulong Between = 24;
    private const float Settled = 3f;
    private static bool Tumbles(Ride ride) => ride.Flight is { } flight && flight.Body.LinearVelocity.LengthSquared() > Settled * Settled;

    private int _beat;

    void IBrawlWorld.Scatter(Brawler who, float radius, float speed, float damage)
    {
        const float Shaken = 4f;
        foreach (var ride in _cars.ToArray())
        {
            if (!ride.Car.Active || ride.Flight != null || ride.Invulnerable || ride.Loose != null && ride.Car.Disabled || who.Holds(ride)) continue;
            var gap = ride.Car.Position - who.Position;
            if (gap.LengthSquared() < radius * radius && !gap.IsZeroApprox()) Toss(ride, gap.Normalized() * speed, Shaken, 1f, who);
        }
        if (++_beat % 8 != 0) return;
        var at = GameSpace.ToGodot(who.Position);
        _city.RamProps(at, at + Vector3.Up * 0.1f, radius, 4f * damage);
    }

    internal Vector3? Bulk(Vector3 hips, Vector3 speed)
    {
        const float Big = 1.5f, Girth = 1.4f;
        foreach (var person in _people)
        {
            if (!person.Active || person.Hidden || person.Fight.Stature < Big || person.Fight.Falling != null) continue;
            var gap = hips - person.Position;
            if (MathF.Abs(gap.Y) > person.Fight.Stature + 0.5f || Flat(gap) > Girth * Girth || Flat(gap) < 1e-4f) continue;
            var way = Level(gap).Normalized();
            float push = person.Fight.Speed.Dot(way) - speed.Dot(way);
            if (push > 0f) return speed + way * push;
        }
        return null;
    }

    bool IBrawlWorld.Harms(Brawler who, in Blow blow)
    {
        if (Whose(who) is not { } person) return false;
        if ((person.Quarry as CarPerson ?? Meant(person)) is { } other) return other.Hit(blow);
        if (Him is not { } hero || !hero.Suffer(blow with { Way = GameSpace.ToGodot(blow.Way), Push = GameSpace.ToGodot(blow.Push) })) return false;
        LastAttacker = person;
        EmitSignal(SignalName.HeroHit, blow.Amount, GameSpace.ToGodot(who.Position));
        return true;
    }

    Transform3D? IBrawlWorld.Bone(Brawler who, string name) => Whose(who)?.Body.Bone(name) is { } pose ? GameSpace.ToGodot(pose.Orthonormalized()) : null;
    void IBrawlWorld.Hurls(Brawler who, string thing, Vector3 speed, float gravity, float stray) => Whose(who)?.Hurls?.Invoke(thing, speed, gravity, stray);
    IChore? IBrawlWorld.Chore(Brawler who, string thing) => Whose(who)?.Chores?.Invoke(thing);
}
