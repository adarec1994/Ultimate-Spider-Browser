using Godot;
using System;

namespace SpiderBrowser.Traffic;

internal sealed class GunCrew
{
    public int Zone, HitPoints, Shots;
    public float Interval, Reload, Damage, Window;
    private float _shot, _left, _dodge;
    private int _remaining;
    public bool FromLeft { get; private set; }
    public bool Sensed { get; private set; }
    private bool _dodged, _warned;

    public void Begin(Random random)
    {
        _shot = 0f;
        _remaining = Shots;
        _left = (random.NextSingle() * 2f - 1f) * 0.5f + 0.5f + Reload;
        _dodge = _left - Window;
        FromLeft = random.NextSingle() < 0.45f;
        _dodged = _warned = false;
    }

    public void Advance(float dt, float lean, Random random, ICarCombatEvents events)
    {
        if (Shots <= 0 || HitPoints <= 0) return;
        _dodge -= dt;
        _left -= dt;
        if (_left <= 0f) _shot -= dt;
        Sensed = _dodge <= 0f;
        if (!_warned && _left <= 2f)
        {
            _warned = true;
            events.Warn(FromLeft);
        }
        if (_dodge <= 0f && (FromLeft ? lean > 0.8f : lean < -0.8f))
        {
            if (!_dodged) events.Dodged(FromLeft);
            _dodged = true;
        }
        if (_left > 0f || _shot > 0f || Shots <= 0) return;
        _shot = (random.NextSingle() * 2f - 1f) * Interval * 0.25f + Interval * 0.5f + Interval;
        _dodge = _shot - Window;
        bool miss = _dodged;
        if (!miss && Zone != 0 && Shots * 0.5f < _remaining) miss = random.NextSingle() > 2f / Shots;
        events.Shot(FromLeft, miss, Damage);
        _warned = false;
        if (--_remaining <= 0) Begin(random);
    }
}

internal interface ICarCombatEvents
{
    void Warn(bool fromLeft);
    void Dodged(bool toRight);
    void Shot(bool fromLeft, bool missed, float damage);
}

internal sealed class CarCombat
{
    private static readonly Vector3[] Spots = [new(0f, 0.19f, 1.72f), new(0f, 0.89f, -0.9f)];
    private readonly GunCrew[] _crews = [new() { Zone = 0 }, new() { Zone = 1 }, new() { Zone = 2 }];
    public bool Enabled { get; set; } = true;
    public bool Open { get; set; }
    public const float Pause = 1f;
    public Func<Vector3, bool>? Reach { get; set; }
    public float Rest { get; set; }
    public bool Fought => Enabled || Open;
    public int Zone { get; private set; } = -1;
    public bool Sensed => Zone >= 0 && _crews[Zone].Sensed;

    public int Set(int zone, int hitPoints, float interval, int shots, float reload, float damage, float window, Random random)
    {
        if (zone is < 0 or > 2) return 0;
        var crew = _crews[zone];
        (crew.HitPoints, crew.Interval, crew.Shots) = (hitPoints, interval, shots);
        (crew.Reload, crew.Damage, crew.Window) = (reload, damage, window);
        crew.Begin(random);
        return _crews[0].HitPoints + _crews[1].HitPoints + _crews[2].HitPoints;
    }

    public bool Reaches(TrafficCar car, Vector3 hero, float roof, bool told) => Rest <= 0f && (told ? Reach?.Invoke(hero) == true : InReach(car, hero, roof));

    public static bool InReach(TrafficCar car, Vector3 hero, float roof)
    {
        var to = hero - car.Position;
        return to.Y >= 1f && to.Y <= MathF.Max(3f, roof + 1.3f) && MathF.Abs(to.Dot(new Vector3(car.Forward.Z, 0f, -car.Forward.X))) <= 2f && MathF.Abs(to.Dot(car.Forward)) <= 3f;
    }

    public void Advance(TrafficCar car, Vector3 hero, float dt, float lean, Random random, ICarCombatEvents events)
    {
        Zone = -1;
        if (!Enabled) return;
        Zone = 1;
        var right = new Vector3(car.Forward.Z, 0f, -car.Forward.X);
        float best = float.MaxValue;
        for (int i = 0; i < Spots.Length; ++i)
        {
            var spot = car.Position + right * Spots[i].X + Vector3.Up * Spots[i].Y + car.Forward * Spots[i].Z;
            float distance = Lane.Flat(hero - spot);
            if (Math.Abs(hero.Y - spot.Y) >= 4f || distance >= best) continue;
            (best, Zone) = (distance, i);
        }
        _crews[Zone].Advance(dt, lean, random, events);
    }
}
