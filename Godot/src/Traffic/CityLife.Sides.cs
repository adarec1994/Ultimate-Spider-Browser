using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const float Keener = 0.7f;
    private static readonly bool[] Single = [false], Both = [false, true];

    private sealed class Outlook
    {
        public Vector3 Eye, Look = new(0f, 0f, 1f), Scanned = new(float.MaxValue, 0f, 0f);
        public Lane[] Near = [];
        public float Minimum = 10f;
    }

    private readonly Outlook _other = new();
    private bool _aside, _turned;
    private Vector3? _ours, _theirs;
    private int _tags = 1000;

    private Vector3? _hero => _aside ? _theirs : _ours;
    private SpiderMan? Him => _aside ? _city.Mate : _city.ActiveHero;
    private object Token => _aside ? CarPerson.Mate : CarPerson.Hero;
    private bool[] Sides => _theirs != null ? Both : Single;

    private void EachSide(Action does)
    {
        bool aside = _aside;
        foreach (bool side in Sides)
        {
            _aside = side;
            does();
        }
        _aside = aside;
    }

    private void MeetSides()
    {
        _aside = false;
        if (_city.Mate is not { } mate)
        {
            if (_theirs != null)
                foreach (var person in _people) person.Aside = false;
            _theirs = null;
            return;
        }
        _theirs = GameSpace.ToGodot(mate.GlobalPosition + Vector3.Up);
        (_other.Eye, _other.Look) = (GameSpace.ToGodot(_city.MateEye), GameSpace.ToGodot(_city.MateLook));
        if (_other.Eye.DistanceSquaredTo(_other.Scanned) <= LaneStep * LaneStep || _graph == null) return;
        _other.Scanned = _other.Eye;
        _other.Near = [.. _graph.Near(_other.Eye, Maximum, LaneKind.Traffic)];
    }

    private float Nearness(Vector3 place, Vector3 hero) => _theirs is { } there ? MathF.Min(Flat(place - hero), Flat(place - there)) : Flat(place - hero);
    private float Apart(Vector3 place) => _theirs != null ? MathF.Min(Flat(place - _eye), Flat(place - _other.Eye)) : Flat(place - _eye);

    private bool Watches(Vector3 place)
    {
        if (_theirs == null) return false;
        var to = (place - _other.Eye) with { Y = 0f };
        return to.Dot(_other.Look) >= 0.8660254f * to.Length();
    }

    private bool Nears(Vector3 place)
    {
        if (_theirs == null) return false;
        var to = place - _other.Eye;
        return Flat(to) <= 3025f * Reach * Reach && (Flat(to) <= 400f || to.Dot(_other.Look) >= 0f);
    }

    private bool Crowds(int here, int pool) => _theirs != null && Flat(_eye - _other.Eye) > Maximum * Maximum && here >= pool / 2;

    private void Beside(Action does) => Beside(() =>
    {
        does();
        return true;
    });

    private T Beside<T>(Func<T> does)
    {
        _turned = !_turned;
        if (_theirs == null || _turned) return does();
        Swap();
        try { return does(); }
        finally { Swap(); }
    }

    private void Swap()
    {
        (_eye, _other.Eye) = (_other.Eye, _eye);
        (_look, _other.Look) = (_other.Look, _look);
        (_near, _other.Near) = (_other.Near, _near);
        (_minimum, _other.Minimum) = (_other.Minimum, _minimum);
    }

    private void Aims(CarPerson person)
    {
        person.Aside = Prefers(person);
        _aside = person.Aside;
    }

    private bool Prefers(CarPerson person)
    {
        if (_theirs is not { } there || _city.Mate is not { } mate) return false;
        if (_ours is not { } here || _city.ActiveHero is not { } own) return true;
        if (person.Fight.Blow != null) return person.Aside;
        if (mate.Down != own.Down) return own.Down;
        string team = person.Fight.Team;
        bool ours = Teams.Hostile(team, own is Venom ? "VENOM" : "SPIDERMAN"), theirs = Teams.Hostile(team, mate is Venom ? "VENOM" : "SPIDERMAN");
        if (ours != theirs) return theirs;
        float near = person.Position.DistanceTo(here), far = person.Position.DistanceTo(there);
        return person.Aside ? near >= Keener * far : far < Keener * near;
    }
}
