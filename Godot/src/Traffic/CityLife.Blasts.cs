using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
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
}
