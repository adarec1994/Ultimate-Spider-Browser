using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const float LongestFlight = 20f, RestTime = 0.5f, RestSpeed = 0.1225f, LeastSize = 0.1f, Release = 0.25f;
    private static readonly PhysicsMaterial Loose = new() { Friction = 0.8f, Bounce = 0.1f };

    private sealed class Flight(RigidBody3D body, Transform3D middle)
    {
        public RigidBody3D Body => body;
        public Transform3D Middle => middle;
        public float Time, Rest, Quiet;
        public bool Clear;
        public Vector3 Speed = body.LinearVelocity;
        public readonly HashSet<StoryPerson> Hit = [];
        public bool His;
    }

    private const int LastBattle = 22;
    private readonly StoryEntity?[] _struck = new StoryEntity?[4];

    private readonly Dictionary<StoryEntity, Flight> _flights = [];
    private bool Flies(StoryEntity? entity) => entity != null && (_flights.ContainsKey(entity) || entity is StoryCar { Flung: true });

    private static Aabb Extent(Node3D whole)
    {
        var from = whole.GlobalTransform.AffineInverse();
        Aabb? all = null;
        void Add(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } part)
            {
                var box = from * part.GlobalTransform * mesh.GetAabb();
                all = all?.Merge(box) ?? box;
            }
            foreach (var child in node.GetChildren()) Add(child);
        }
        Add(whole);
        return all ?? new Aabb(-0.5f * LeastSize * Vector3.One, LeastSize * Vector3.One);
    }

    private void Fly(StoryEntity thing, Vector3 speed, Vector3 spin, float gravity)
    {
        if (!thing.Valid || thing.Body is not { } model) return;
        if (_flights.Remove(thing, out var before)) before.Body.QueueFree();
        thing.Attach(null, _things, true);
        Firm(thing, false);
        var box = Extent(model);
        var middle = new Transform3D(Basis.Identity, box.GetCenter());
        var body = new RigidBody3D
        {
            Name = "Flight", CollisionLayer = 0, CollisionMask = BoxWorld.Solid | BoxWorld.Made, Mass = 50f, GravityScale = gravity, PhysicsMaterialOverride = Loose, CanSleep = false,
            LinearDampMode = RigidBody3D.DampMode.Replace, AngularDamp = 0.3f, AngularDampMode = RigidBody3D.DampMode.Replace, ContinuousCd = true,
            ContactMonitor = true, MaxContactsReported = 4
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size.Clamp(LeastSize * Vector3.One, 100f * Vector3.One) } });
        AddChild(body);
        body.GlobalTransform = GameSpace.ToGodot(thing.Pose) * middle;
        (body.LinearVelocity, body.AngularVelocity) = (GameSpace.ToGodot(speed), GameSpace.ToGodot(spin));
        _flights[thing] = new Flight(body, middle);
    }

    private void AdvanceFlights(float step)
    {
        foreach (var (thing, flight) in _flights.ToArray())
        {
            if (!thing.Valid)
            {
                _flights.Remove(thing);
                flight.Body.QueueFree();
                continue;
            }
            thing.Pose = GameSpace.ToGodot(flight.Body.GlobalTransform.Orthonormalized() * flight.Middle.AffineInverse());
            var speed = flight.Body.LinearVelocity;
            thing.SetVector("VELOCITY", GameSpace.ToGodot(speed));
            flight.Quiet -= step;
            bool meets = flight.Body.GetContactCount() > 0;
            flight.Clear |= !meets || flight.Time > Release;
            if (meets && flight.Clear)
            {
                Clank(thing, thing.Place, flight.Speed.Length(), ref flight.Quiet);
                Bruise(thing, flight.Speed.Length());
            }
            foreach (var person in People)
                if (Touches(flight.Body, person.Person.Nearest(thing.Place)) && flight.Hit.Add(person))
                {
                    Collides(thing, person, GameSpace.ToGodot(speed));
                    Bruise(thing, (GameSpace.ToGodot(speed) - person.Fight.Speed).Length());
                }
            flight.Speed = speed;
            if (!flight.His && Touches(flight.Body, _hero.Place)) CollidesWithHero(thing);
            flight.Time += step;
            flight.Rest = speed.LengthSquared() + flight.Body.AngularVelocity.LengthSquared() <= RestSpeed ? flight.Rest + step : 0f;
            if (flight.Rest >= RestTime || flight.Time >= LongestFlight) Land(thing);
        }
    }

    private static bool Touches(RigidBody3D body, Vector3 at)
    {
        const float Girth = 0.45f;
        var half = 0.5f * ((BoxShape3D)body.GetChild<CollisionShape3D>(0).Shape).Size + Girth * Vector3.One;
        var local = (body.GlobalTransform.AffineInverse() * GameSpace.ToGodot(at)).Abs();
        return local.X < half.X && local.Y < half.Y && local.Z < half.Z;
    }

    private bool Collides(StoryEntity thing, StoryPerson person, Vector3 speed) => Collides(thing, person, person.Own, speed, person.Fight.Speed);

    private bool Collides(StoryEntity thing, StoryEntity other, ScriptInstance? own, Vector3 speed, Vector3 its)
    {
        static int[] Cells(Vector3 v) => [BitConverter.SingleToInt32Bits(v.X), BitConverter.SingleToInt32Bits(v.Y), BitConverter.SingleToInt32Bits(v.Z)];
        return own != null && _machine.Call(own, "prop_physics_collision(entity,entity,vector3d,vector3d)",
            [_machine.IdOf(thing), _machine.IdOf(other), .. Cells(speed), .. Cells(its)]);
    }

    private void CollidesWithHero(StoryEntity thing)
    {
        if (Var("gv_num_current_story") != LastBattle || _struck.Contains(thing)) return;
        Harm(_hero, new Blow(10f, Combat.Harm.Directed, _hero.Place - thing.Place, "Enter_Prop_Physics"));
        Array.Copy(_struck, 0, _struck, 1, _struck.Length - 1);
        _struck[0] = thing;
    }

    private void Land(StoryEntity thing)
    {
        if (!_flights.Remove(thing, out var flight)) return;
        flight.Body.QueueFree();
        Firm(thing, true);
        thing.SetVector("VELOCITY", Vector3.Zero);
        _machine.Raise("entity::PROP_PHYSICS_STOP", thing);
    }

    private sealed class ThingLoad(Story story, StoryEntity thing) : ILoad
    {
        private readonly Aabb _box = Extent(thing.Body!);

        public object Thing => thing;
        public bool Here => thing.Valid;
        public bool Usable => thing.Valid && !story.Flies(thing);
        public bool Is(object other) => other == thing;
        public Transform3D Pose => thing.Pose;
        public Vector3 Half => _box.Size * 0.5f;
        public Vector3 Middle => thing.Pose * (_box.GetCenter() * new Vector3(1f, 1f, -1f));
        public float Apart => thing.Handle(story._assets)?.Apart ?? 1f;
        public void Claim() { }
        public void Carry(Transform3D pose)
        {
            Firm(thing, false);
            thing.Pose = pose;
        }

        public void Throw(Vector3 speed, Vector3 spin, float gravity, Brawler? by)
        {
            story.Fly(thing, speed, spin, gravity);
            if (by == null && story._flights.TryGetValue(thing, out var flight)) flight.His = true;
            story._machine.Raise("entity::PROP_PHYSICS_START", thing);
        }

        public void Drop() => story.Fly(thing, Vector3.Zero, Vector3.Zero, 1f);
        public void Lose() => thing.Destroy();
    }

    internal IEnumerable<(Transform3D Pose, Func<ILoad> Load)> Loads() =>
        _entities.Where(t => t is not (StoryCar or StoryPerson) && t.Valid && !t.Rooted && !Flies(t) && t.Handle(_assets) != null).Select(t => (t.Pose, (Func<ILoad>)(() => new ThingLoad(this, t))));

    internal ILoad? Within(Vector3 spot, Vector3 ahead)
    {
        StoryEntity? best = null;
        float nearest = float.MaxValue;
        foreach (var thing in _entities)
        {
            if (thing is StoryCar or StoryPerson || !thing.Valid || thing.Rooted || Flies(thing)) continue;
            var way = thing.Place - spot;
            if (way.LengthSquared() >= nearest || way.Dot(ahead) < 0f || thing.Handle(_assets) is not { } handle || !handle.Reaches(thing.Pose, spot)) continue;
            (best, nearest) = (thing, way.LengthSquared());
        }
        return best == null ? null : new ThingLoad(this, best);
    }
}
