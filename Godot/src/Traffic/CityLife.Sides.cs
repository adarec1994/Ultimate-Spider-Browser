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
    private const float Keener = 0.7f;

    private sealed class Outlook
    {
        public Vector3 Eye, Look = new(0f, 0f, 1f), Scanned = new(float.MaxValue, 0f, 0f);
        public Lane[] Near = [];
        public float Minimum = 10f;
    }

    private sealed class Flank(int number)
    {
        public readonly int Number = number;
        public readonly Outlook Sight = new();
        public readonly object Token = new();
        public readonly (Brawler? Holder, float Far)[] Ringed = new (Brawler?, float)[8];
        public SpiderMan Body = null!;
        public Vector3 Place;
    }

    private readonly List<Flank> _flanks = [];
    private int _aside, _turned;
    private Vector3? _ours;
    private int _tags = 1000;

    private Flank? FlankOf(int side) => side == 0 ? null : _flanks.Find(f => f.Number == side);
    private Vector3? _hero => _aside == 0 ? _ours : FlankOf(_aside)?.Place;
    private SpiderMan? Him => _aside == 0 ? _city.ActiveHero : FlankOf(_aside)?.Body;
    private object Token => FlankOf(_aside)?.Token ?? CarPerson.Hero;
    private int[] Sides { get; set; } = [0];

    private void EachSide(Action does)
    {
        int aside = _aside;
        foreach (int side in Sides)
        {
            _aside = side;
            does();
        }
        _aside = aside;
    }

    private void MeetSides()
    {
        _aside = 0;
        var mates = _city.Mates.ToArray();
        if (_flanks.RemoveAll(f => !Array.Exists(mates, m => m.Number == f.Number)) > 0)
            foreach (var person in _people)
                if (person.Aside != 0 && FlankOf(person.Aside) == null) person.Aside = 0;
        foreach (var mate in mates)
        {
            var flank = FlankOf(mate.Number);
            if (flank == null) _flanks.Add(flank = new Flank(mate.Number));
            (flank.Body, flank.Place) = (mate.Body, GameSpace.ToGodot(mate.Body.GlobalPosition + Vector3.Up));
            var sight = flank.Sight;
            (sight.Eye, sight.Look) = (GameSpace.ToGodot(mate.Latest.Eye), GameSpace.ToGodot(mate.Latest.Look));
            if (sight.Eye.DistanceSquaredTo(sight.Scanned) <= LaneStep * LaneStep || _graph == null) continue;
            sight.Scanned = sight.Eye;
            sight.Near = [.. _graph.Near(sight.Eye, Maximum, LaneKind.Traffic)];
        }
        if (Sides.Length != _flanks.Count + 1 || _flanks.Where((f, i) => Sides[i + 1] != f.Number).Any()) Sides = [0, .. _flanks.Select(f => f.Number)];
    }

    private float Nearness(Vector3 place, Vector3 hero)
    {
        float near = Flat(place - hero);
        foreach (var flank in _flanks) near = MathF.Min(near, Flat(place - flank.Place));
        return near;
    }

    private float Apart(Vector3 place)
    {
        float near = Flat(place - _eye);
        foreach (var flank in _flanks) near = MathF.Min(near, Flat(place - flank.Sight.Eye));
        return near;
    }

    private bool Watches(Vector3 place) => _flanks.Exists(f =>
    {
        var to = (place - f.Sight.Eye) with { Y = 0f };
        return to.Dot(f.Sight.Look) >= 0.8660254f * to.Length();
    });

    private bool Nears(Vector3 place) => _flanks.Exists(f =>
    {
        var to = place - f.Sight.Eye;
        return Flat(to) <= 3025f * Reach * Reach && (Flat(to) <= 400f || to.Dot(f.Sight.Look) >= 0f);
    });

    private bool Crowds(int here, int pool)
    {
        int far = _flanks.Count(f => Flat(_eye - f.Sight.Eye) > Maximum * Maximum);
        return far > 0 && here >= pool / (far + 1);
    }

    private void Beside(Action does) => Beside(() =>
    {
        does();
        return true;
    });

    private T Beside<T>(Func<T> does)
    {
        _turned = (_turned + 1) % (_flanks.Count + 1);
        if (_turned == 0) return does();
        var sight = _flanks[_turned - 1].Sight;
        Swap(sight);
        try { return does(); }
        finally { Swap(sight); }
    }

    private void Swap(Outlook other)
    {
        (_eye, other.Eye) = (other.Eye, _eye);
        (_look, other.Look) = (other.Look, _look);
        (_near, other.Near) = (other.Near, _near);
        (_minimum, other.Minimum) = (other.Minimum, _minimum);
    }

    private void Aims(CarPerson person)
    {
        person.Aside = Prefers(person);
        _aside = person.Aside;
    }

    private int Prefers(CarPerson person)
    {
        if (_flanks.Count == 0) return 0;
        if (person.Fight.Blow != null && _ours != null) return person.Aside;
        var foes = new List<(int Side, SpiderMan Body, Vector3 Place)>(3);
        if (_ours is { } here && _city.ActiveHero is { } own) foes.Add((0, own, here));
        foreach (var flank in _flanks) foes.Add((flank.Number, flank.Body, flank.Place));
        void Only(Func<SpiderMan, bool> fits)
        {
            if (foes.Exists(f => fits(f.Body))) foes.RemoveAll(f => !fits(f.Body));
        }
        Only(body => !body.Down);
        Only(body => Teams.Hostile(person.Fight.Team, Villain(body) ? "VENOM" : "SPIDERMAN"));
        var nearest = foes.MinBy(f => person.Position.DistanceTo(f.Place));
        int now = foes.FindIndex(f => f.Side == person.Aside);
        return now >= 0 && person.Position.DistanceTo(nearest.Place) >= Keener * person.Position.DistanceTo(foes[now].Place) ? person.Aside : nearest.Side;
    }
}
