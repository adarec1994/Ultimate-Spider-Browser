using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private readonly (Brawler? Holder, float Far)[] _ringed = new (Brawler?, float)[8], _ringedAside = new (Brawler?, float)[8];

    (Brawler? Holder, float Far)[] IBrawlWorld.Ring
    {
        get
        {
            var ring = _aside ? _ringedAside : _ringed;
            for (int i = 0; i < ring.Length; ++i)
                if (ring[i].Holder is { } holder && (Whose(holder) is not { Active: true } person || person.Aside != _aside)) ring[i] = default;
            return ring;
        }
    }

    Regard? IBrawlWorld.Looks(Brawler who, bool round)
    {
        if (Whose(who) is not { } person) return null;
        var eye = person.Eye;
        eye.Anew();
        if (person.Quarry is { } quarry)
        {
            Vector3? there = quarry == CarPerson.Hero ? HeroFoe?.Position : quarry is CarPerson { Active: true } set ? set.Position : quarry is Walker { Active: true } prey ? prey.Position : null;
            if (there is { } at) Weigh(person, eye, quarry, at);
            return eye;
        }
        if (eye.Whom is { } whom) Consider(whom);
        if (!round) return eye;
        Consider(CarPerson.Hero);
        foreach (var other in _people) Consider(other);
        return eye;

        void Consider(object one)
        {
            if (Fair(person, one) is { } place) Weigh(person, eye, one, place);
        }
    }

    private Vector3? Fair(CarPerson person, object one)
    {
        if (one == CarPerson.Hero)
            return Teams.Hostile(person.Fight.Team, HeroTeam) && !person.Spared.Contains(one) && HeroFoe is { Standing: true } hero ? hero.Position : null;
        if (one is not CarPerson other || other == person || !other.Active || other.Hidden || other.Overlooked || other.State != Step.Fighting || person.Spared.Contains(other) ||
            !Teams.Hostile(person.Fight.Team, other.Fight.Team)) return null;
        var fight = other.Fight;
        if (fight.Asleep || fight.Health.Gone || fight.Stance is Stance.Eaten or Stance.Cuffed) return null;
        return other.Position;
    }

    private void Weigh(CarPerson person, Regard eye, object one, Vector3 place)
    {
        const float Behind = 1f, Longest = 75f, Beyond = 95f;
        var who = person.Fight;
        Vector3 own = who.Position, ahead = who.Forward;
        if (N("perfect_perception", 0f) != 0f)
        {
            eye.Take(one, 3, place.DistanceTo(own), place);
            return;
        }
        var way = place - own + Behind * ahead;
        float far = way.Length(), straight = far > 0.01f ? way.Dot(ahead) / far : way.Dot(ahead);
        float range = MathF.Min(N("vision_range", 20f), Longest);
        int level = Regard.Unseen;
        if (far < range)
        {
            var off = (place - own - ahead * 0.5f * N("ellipse_length", 7f));
            float along = off.Dot(ahead) / (0.5f * N("ellipse_length", 7f)), aside = (off - ahead * off.Dot(ahead)).Length() / (0.5f * N("ellipse_width", 4f));
            level = along * along + aside * aside < 1f ? 0
                : straight > Within("close_vision_ang", 60f) && far < N("close_vision_range", 3f) ? 1
                : straight > Within("vision_ang", 45f) ? 2
                : far < N("touch_range", 1f) ? 3 : Regard.Unseen;
        }
        if (level == Regard.Unseen && far < N("viable_radius", 8f) && far < Beyond) level = Regard.Plain;
        if (level < Regard.Unseen && eye.Better(level, far) && Obstructed(own, place)) level = Regard.Unseen;
        if (level == Regard.Unseen && far < MathF.Min(N("aware_radius", 20f), Longest)) level = Regard.Vague;
        if (level < Regard.Unseen) eye.Take(one, level, far, place);

        float N(string name, float usual) => who.Mind is { } mind ? mind.Number(name, usual) : who.Moves.Number(name, usual);
        float Within(string name, float usual) => N(name, usual) is var angle && angle < 360f ? MathF.Cos(Mathf.DegToRad(angle)) : -1f;
    }

    private Foe? Chosen(CarPerson person) => Picked(person) is { } other ? Against(person, other) : person.Eye.Whom == CarPerson.Hero ? HeroFoe : null;

    private static CarPerson? Picked(CarPerson person) => person.Eye.Whom is CarPerson { Active: true } other ? other : null;

    Foe? IBrawlWorld.Culprit(Brawler who)
    {
        float nearest = 0f;
        return Whose(who) is { } person && Rival(person, ref nearest) is { } lying ? Against(person, lying) : null;
    }
}
