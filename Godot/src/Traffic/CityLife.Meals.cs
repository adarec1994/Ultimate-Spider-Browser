using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Hauls = 23f / 30f, Swallows = 1f / 15f;

    bool IBrawlWorld.Hungers(Brawler who, float reach)
    {
        if (Whose(who) is not { } person) return false;
        Walker? best = null;
        float nearest = reach * reach;
        foreach (var walker in _walkers)
        {
            if (walker is not { Active: true, Mood: not (Mood.Down or Mood.Fed) } || who.Leash is var (middle, radius) && radius >= 0f && walker.Position.DistanceTo(middle) > radius) continue;
            float distance = walker.Position.DistanceSquaredTo(who.Position);
            if (distance < nearest) (nearest, best) = (distance, walker);
        }
        person.Meal = best == null ? null : new Meal(best);
        return best != null;
    }

    Vector3? IBrawlWorld.Stalks(Brawler who)
    {
        if (Whose(who) is not { Meal: { Held: false, Prey: { Active: true, Mood: not (Mood.Down or Mood.Fed) } prey } } person) return null;
        person.Quarry = prey;
        prey.Cower();
        return prey.Position;
    }

    private static Foe Seen(Walker other) => new(other.Position, true, other.Forward, Vector3.Zero);

    private bool Bites(CarPerson person, Attack attack, Walker prey)
    {
        if (!attack.Grips) return false;
        var meal = person.Meal ??= new Meal(prey);
        if (!meal.Held)
        {
            if (!prey.Active || prey.Mood is Mood.Down or Mood.Fed) return false;
            (meal.Held, meal.Time) = (true, 0f);
            meal.From = new Transform3D(Lap(person).Basis, GameSpace.ToGodot(prey.Position));
            prey.Seize("feed_start", meal.From);
            Cry(prey, "feed");
            return true;
        }
        if (!prey.Fed || prey.Flying) return false;
        if (!meal.Drains)
        {
            (meal.Drains, meal.Time, meal.From) = (true, 0f, prey.Held ?? Lap(person));
            prey.Seize("feed_loop", meal.From);
        }
        Cry(prey, "thug_hit");
        return prey.Bite(attack.Damage);
    }

    private void Dine(CarPerson person, float dt)
    {
        if (person.Meal is not { Held: true } meal) return;
        var prey = meal.Prey;
        if (!prey.Fed || prey.Flying)
        {
            person.Meal = null;
            return;
        }
        meal.Time += dt;
        if (person.Active && person.Fight.Blow is { Grips: true } && person.Fight.Move?.State.StartsWith("feed_close", StringComparison.OrdinalIgnoreCase) != true)
        {
            float share = Math.Clamp(meal.Time / (meal.Drains ? Swallows : Hauls), 0f, 1f);
            prey.Carry(meal.From.InterpolateWith(Lap(person), share));
            prey.Swallowed |= meal.Drains && share >= 1f;
            return;
        }
        prey.Fling(Lap(person));
        Cry(prey, "spat");
        person.Meal = null;
    }
}

internal sealed class Meal(Walker prey)
{
    public Walker Prey => prey;
    public bool Held, Drains;
    public float Time;
    public Transform3D From;
}
