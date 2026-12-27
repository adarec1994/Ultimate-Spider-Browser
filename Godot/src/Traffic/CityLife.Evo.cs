using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const int Passerby = 5, Husk = 10, Least = 12, Richest = 400;
    private readonly HashSet<object> _quick = [];

    internal void Boom(Vector3 place)
    {
        if (Effect("fx_explo_groundmed") is not { } fire) return;
        fire.Left = 3f;
        AddChild(fire);
        fire.GlobalPosition = place;
        GetTree().CreateTimer(0.45, false).Timeout += () =>
        {
            if (IsInstanceValid(fire)) fire.Emitting = false;
        };
    }

    internal void Blasts(Vector3 place, float radius, float harm)
    {
        var at = GameSpace.ToGodot(place);
        foreach (var other in _people.ToArray())
        {
            if (other is not IMark { Around: true } mark || other.InsideCar || !Foul(other)) continue;
            float far = other.Nearest(at).DistanceTo(at);
            if (far > radius) continue;
            var way = GameSpace.ToGodot(other.Position - at + Vector3.Up * 0.3f);
            mark.Struck(new Blow(harm * Mathf.Lerp(1f, 0.45f, far / radius), Harm.Blast, way, radius > 2f ? "Blast_Up" : "Knock_Down_Blow", "", 0.3f, true) { Count = Blow.Next() });
        }
        Knock(at, radius);
        foreach (var ride in _cars.ToArray())
            if (ride.Car is { Active: true, Disabled: false } && at.DistanceTo(ride.Car.Position) <= radius + 1.5f) Hurt(ride, (int)(Dent * harm), ride.Car.Position);
        _city.Smash(place, place, place, radius * 0.6f, harm);
        _city.Shake(place, 0f, radius * 1.5f, harm);
    }

    internal Vector3? Along(Vector3 from, Vector3 to, float spare)
    {
        Vector3 a = GameSpace.ToGodot(from), b = GameSpace.ToGodot(to);
        Vector3? met = null;
        float nearest = float.MaxValue;
        foreach (var walker in _walkers)
            if (walker.Edible) Meet(walker.Position, 0.35f);
        foreach (var person in _people)
            if (person.Active && !person.InsideCar && !person.Hidden && !person.Fight.Beaten && !((IPrey)person).Fed) Meet(person.Position, 0.4f);
        return met;

        void Meet(Vector3 place, float wide)
        {
            var bottom = place + Vector3.Down * 0.7f;
            var close = Geometry3D.GetClosestPointsBetweenSegments(a, b, bottom, place + Vector3.Up * 0.75f);
            float far = a.DistanceSquaredTo(close[0]);
            if (close[0].DistanceTo(close[1]) > wide + spare || far >= nearest) return;
            (nearest, met) = (far, GameSpace.ToGodot(close[0]));
        }
    }

    internal IMark? Beside(Vector3 from, IMark now, bool right, float reach)
    {
        var line = (now.Place - from).Slide(Vector3.Up).Normalized();
        IMark? best = null;
        float least = 1.6f;
        foreach (var person in _people)
        {
            if (person == now || !Foul(person) || person is not IMark { Standing: true, Alive: true } mark || person.Fight.Beaten) continue;
            var gap = mark.Place - from;
            float turn = line.SignedAngleTo(gap.Slide(Vector3.Up).Normalized(), Vector3.Up) * (right ? -1f : 1f);
            if (turn <= 0.01f || turn >= least || gap.Length() > reach || Obstructed(GameSpace.ToGodot(from), person.Position + Vector3.Up * 0.3f)) continue;
            (best, least) = (mark, turn);
        }
        return best;
    }

    internal void Tally(Vector3 at, float radius, Action<Vector3, int> fell)
    {
        foreach (var walker in _walkers)
        {
            if (!walker.Active) _quick.Remove(walker);
            else if (walker.Edible) _quick.Add(walker);
            else if (walker.Mood == Mood.Down) Fell(walker, walker.Position, Passerby);
        }
        foreach (var person in _people)
        {
            if (!person.Active || person.Hidden) _quick.Remove(person);
            else if (((IPrey)person).Fed) continue;
            else if (!person.Fight.Beaten)
            {
                if (Foul(person) && !person.InsideCar) _quick.Add(person);
            }
            else Fell(person, person.Position, Math.Clamp((int)(0.3f * person.Fight.Health.Most), Least, Richest));
        }
        foreach (var ride in _cars)
        {
            if (!ride.Car.Active) _quick.Remove(ride);
            else if (!ride.Car.Disabled) _quick.Add(ride);
            else Fell(ride, ride.Car.Position, Husk);
        }

        void Fell(object who, Vector3 place, int worth)
        {
            if (!_quick.Remove(who)) return;
            place = GameSpace.ToGodot(place);
            if (place.DistanceTo(at) <= radius) fell(place, worth);
        }
    }
}
