using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Hears = 48f, Widens = 0.3f, Scatters = 0.5f;
    private float _scatters;

    internal (Vector3 Place, Vector3 Ahead)? Collars(Vector3 at, float reach)
    {
        var here = GameSpace.ToGodot(at);
        CarPerson? caught = null;
        float nearest = reach * reach;
        foreach (var person in _people)
        {
            if (person is not { Active: true, Hidden: false, InsideCar: false } || person.Body.Role != Cast.Thug || person.Fight is not { Stance: Stance.Out, Webbed: false }) continue;
            if (Flat(person.Position - here) is var gap && gap < nearest && MathF.Abs(person.Position.Y - here.Y) < 2f) (caught, nearest) = (person, gap);
        }
        if (caught == null) return null;
        if (!Mirrored) caught.Fight.Cuff(caught.Body.Moves.Clip(PersonModel.ArrestedClip));
        return (GameSpace.ToGodot(caught.Position), GameSpace.ToGodot(caught.Forward));
    }

    internal IMark? InLine(Vector3 eye, Vector3 way, float reach, float wide)
    {
        IMark? best = null;
        float nearest = reach;
        void Try(IMark mark, float spread)
        {
            var gap = mark.Place - eye;
            float ahead = gap.Dot(way);
            if (ahead < 0.5f || ahead >= nearest) return;
            var off = gap - way * ahead;
            if (new Vector2(off.X, off.Z).Length() > spread || MathF.Abs(off.Y) > spread + 0.55f || Obstructed(GameSpace.ToGodot(eye), GameSpace.ToGodot(mark.Place))) return;
            (best, nearest) = (mark, ahead);
        }
        foreach (var person in _people)
            if (Foul(person) && person is IMark { Around: true } mark && !person.Fight.Beaten && !person.InsideCar) Try(mark, wide);
        foreach (var ride in _cars)
            if (Rogue(ride) && (ride.Target ??= new Target(this, ride)) is { Around: true } car) Try(car, wide + 0.9f);
        return best;
    }

    internal PatrolCar? Patrol()
    {
        foreach (var (model, sounds) in _fleet.Values)
        {
            if (!model.IsModular) continue;
            var car = new TrafficCar(this, 1) { WheelBase = model.WheelBase, Radius = model.Bounds.Size.Z * 0.5f };
            var view = new CarView(model) { Name = "PatrolCar" };
            view.Fit(new CarSounds(sounds, null, _random));
            AddChild(view);
            view.Wear(CarStyle.PoliceCar);
            return new PatrolCar(this, car, view);
        }
        return null;
    }

    internal float Loudness => _gain;
    internal bool Dark => _city.IsNight;
    internal float EyeGap(Vector3 position) => MathF.Sqrt(Flat(position - _eye));
    internal void Blinks(CarView view, bool on)
    {
        if (on == view.Flashes) return;
        if (on) LightUp(view);
        else view.Beacons([]);
    }

    private static Lane? Before(Lane lane)
    {
        if (lane.Start is not { } start) return null;
        var ahead = (lane.Node(1) - lane.First).Normalized();
        Lane? best = null;
        float most = -0.3f;
        foreach (var arm in start.Crossing.Roads)
        {
            if (arm == null || arm == start) continue;
            foreach (var other in arm.In)
            {
                if (other.Kind != LaneKind.Traffic || other.Last.DistanceTo(lane.First) > 70f) continue;
                float straight = (other.Last - other.Node(other.Nodes.Length - 2)).Normalized().Dot(ahead) - other.Last.DistanceTo(lane.First) * 0.005f;
                if (straight > most) (best, most) = (other, straight);
            }
        }
        return best;
    }

    internal Vector3[]? WayTo(Vector3 to, float from)
    {
        if (_graph?.OnRoad(GameSpace.ToGodot(to)) is not { } road) return null;
        var way = new List<Vector3> { road.Point };
        float left = from;
        var (lane, at) = (road.Lane, road.Point);
        int i = road.Segment;
        for (int lanes = 0; lanes < 3; ++lanes)
        {
            for (; left > 0f && i >= 0; --i)
            {
                var node = lane.Node(i);
                float length = node.DistanceTo(at);
                if (length > left) node = at + (node - at) * (left / length);
                if (length > 0.5f) way.Insert(0, node);
                (left, at) = (left - length, node);
            }
            if (left < 4f || Before(lane) is not { } earlier) break;
            (lane, i) = (earlier, earlier.Nodes.Length - 1);
        }
        return [.. way.Select(GameSpace.ToGodot)];
    }

    internal bool Clear(Vector3 at)
    {
        var point = GameSpace.ToGodot(at);
        foreach (var (car, _) in _cars)
            if (car.Active && Flat(car.Position - point) < 30f) return false;
        return true;
    }

    internal bool Sees(Vector3 at) => InView(GameSpace.ToGodot(at));

    internal void Passes(PatrolCar patrol, float dt)
    {
        var car = patrol.Car;
        if (!Mirrored && car.Siren)
            foreach (var (other, _) in _cars)
            {
                if (!other.Active || other.Parked) continue;
                var gap = other.Position - car.Position;
                if (Flat(gap) < Hears * Hears && gap.Dot(car.Forward) > 0f && other.Forward.Dot(car.Forward) > 0.5f) other.Heed(car);
            }
        if ((_scatters -= dt) > 0f || MathF.Abs(car.Speed) < 7f) return;
        _scatters = Scatters;
        Interest(car.Position + car.Forward * Math.Clamp(car.Speed * 0.6f, 6f, 16f), Traffic.Interest.Danger, 9f, 1f, 0.8f);
    }

    private bool Rogue(Ride ride) => ride.Combat is { Fought: true } || _people.Exists(p => p.Ride == ride && p.InsideCar && p.Active && Foul(p));

    internal bool Bumps(CarView view, Vector3 at, Vector3 way, float speed)
    {
        if (_cars.Find(r => r.View == view) is not { Car.Active: true } ride) return false;
        if (Mirrored) return true;
        if (Rogue(ride)) Hurt(ride, (int)Math.Clamp(speed * 2.5f, 4f, 45f), ride.Car.Position, true);
        else if (speed > 9f) Hurt(ride, (int)Math.Clamp(speed * 0.6f, 3f, 20f), ride.Car.Position);
        if (speed > 17f && ride.Combat == null && !ride.Car.Scripted) Toss(ride, (way.Slide(Vector3.Up).Normalized() * speed * 0.55f + Vector3.Up * 2f), 0.4f, 1f);
        else
        {
            var push = GameSpace.ToGodot(way.Slide(Vector3.Up).Normalized());
            var move = push * MathF.Min(0.5f, 0.04f * speed);
            if (ride.Combat == null && !ride.Car.Scripted)
            {
                var side = new Vector3(push.Z, 0f, -push.X);
                move += side * ((ride.Car.Position - GameSpace.ToGodot(at)).Dot(side) < 0f ? -0.07f : 0.07f) + push * 0.03f;
            }
            ride.Car.Drift(ride.Car.Position + move);
        }
        if (speed > 5f) Interest(ride.Car.Position, Traffic.Interest.Danger, 18f, 1f, 3f);
        return true;
    }

    internal void Mows(PatrolCar patrol, Vector3 nose, float force) => ((ITrafficWorld)this).Ram(patrol.Car, nose, 1.9f, force);

    internal void Presses(Transform3D pose, Vector3 size, object car, Vector3 speed, float damage, HashSet<object> done) => _city.Crash(pose, size, car, speed, damage, done);
    internal GameEffect? Flames() => Effect("fx_fire_1m");
}
