using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private Flight? _flight;
    private Vector3 _course, _gaze, _told;
    private float _pace, _asked, _since;
    private bool _bidden, _rests, _regards;
    private Vector3? _sight;

    public bool Glances { get; set; }

    public bool Bladed { get; set; }
    public Vector3 Told => _told;
    public float Asked => _asked;

    public void Regard(Vector3 point)
    {
        if (!point.IsEqualApprox(Position)) (_sight, _regards) = ((point - Position).Normalized(), true);
    }

    public void Fare(Vector3 goal, float speed, float near, float dt, bool free = false)
    {
        if (goal.DistanceTo(Position) <= near) Wait();
        else Hover(goal, speed, dt, free);
    }

    public void Drift(Vector3 goal, float speed, float dt) => Bid(goal - Position, speed, goal.DistanceTo(Position), dt);

    private void Bid(Vector3 way, float speed, float distance, float dt)
    {
        _since += dt;
        if (_told.IsZeroApprox() || _since >= Mathf.Lerp(1f / 30f, 1f / 6f, Math.Clamp((distance - 10f) / 40f, 0f, 1f)))
        {
            _told = way.Normalized();
            _since = 0f;
        }
        (_asked, _bidden) = (speed, true);
    }

    private bool _lifted;

    private void Lift(bool on)
    {
        if (_lifted == on) return;
        world.Calls(this, (_lifted = on) ? "flight_layer_activate" : "flight_layer_deactivate");
    }

    private void Fly(float dt)
    {
        if (!_bidden && (_rests || Mind == null || Stance != Stance.Idle)) (_told, _asked, _since) = (Vector3.Zero, 0f, 0f);
        var sight = Glances || _regards || !_bidden ? _sight : null;
        _bidden = _rests = _regards = false;
        _sight = null;
        if (_posed != 0 && Stance == Stance.Idle)
        {
            (_flight, _speed) = (null, Vector3.Zero);
            return;
        }
        if (Stance != Stance.Idle)
        {
            var other = Move == null ? null : moves.Flights.GetValueOrDefault(Move.State);
            if (other != null && _flight == null) (_course, _gaze, _pace) = (Forward, Forward, 0f);
            _flight = other;
            if (other == null)
            {
                _speed = Vector3.Zero;
                return;
            }
        }
        if (_flight == null || Stance == Stance.Idle && (Move == null || !Move.State.Equals(_flight.State, StringComparison.OrdinalIgnoreCase)))
        {
            if (Move != null && moves.Flights.GetValueOrDefault(Move.State) is { } on && (on.Rules.Length > 0 || moves.State("Fly_Idle") == null)) Enter(on);
            else Enter((moves.State("Fly_Idle") ?? moves.Kind("Fly").FirstOrDefault())?.State ?? "Fly_Idle");
        }
        if (_flight is not { } flight) return;
        if (Stance == Stance.Idle)
            foreach (var rule in flight.Rules)
            {
                if (!Array.TrueForAll(rule.When, w => Reading(w.What) is var now && now >= w.From && now <= w.To)) continue;
                Enter(rule.To);
                break;
            }
        var steering = _flight.Steering;
        float wanted = MathF.Min(_asked, steering.Most);
        _pace = wanted >= _pace ? MathF.Min(wanted, _pace + steering.Gains * dt) : MathF.Max(wanted, _pace - steering.Loses * dt);
        var way = _told.IsZeroApprox() ? _course : _told;
        _course = Bent(_course, way, 30f * steering.Bends * dt);
        _gaze = steering.Strafes ? Bent(_gaze, sight ?? way, 30f * steering.Looks * dt) : _course;
        var look = Level(_gaze);
        if (look.LengthSquared() > 0.0001f && Forward.Dot(look = look.Normalized()) <= 0.99f)
            Forward = Forward.Rotated(Vector3.Up, Forward.SignedAngleTo(look, Vector3.Up) * MathF.Min(1f, steering.Turns * dt)).Normalized();
        _speed = _course * _pace;
        Position += _speed * dt;
        Sink(steering.Sinks, dt);
    }

    private void Sink(float speed, float dt)
    {
        const float Least = 0.5f;
        if (!world.Solid) return;
        float over = Under is { } ground ? Position.Y - Stature - ground : Sees;
        if (Bottom is { } bottom) over = MathF.Min(over, Position.Y - Stature - bottom);
        Position += Vector3.Up * (over >= 0f ? -MathF.Min(over, speed * dt) : MathF.Min(-over, MathF.Max(Least, speed) * dt));
    }

    public const float Sees = 20f;
    public float? Under => world.Ground(Position, Sees);
    public float? Bottom { get; set; }

    private void Enter(string state)
    {
        if (moves.Flights.GetValueOrDefault(state) is { } flight) Enter(flight);
        if (Stance == Stance.Idle) Play(moves.State(state) ?? moves.State("idle"), true);
    }

    private void Enter(Flight flight)
    {
        if (_flight == null) (_course, _gaze, _pace) = (Forward, Forward, 0f);
        _flight = flight;
    }

    private uint _sought;

    private void Float()
    {
        if (Move == null || Move.Kind != Flying && _sought != Flying) Enter((Out(Flying) ?? moves.State("Fly_Idle") ?? moves.Kind("Fly").FirstOrDefault())?.State ?? "Fly_Idle");
        _sought = Flying;
    }

    private Move? Out(uint kind)
    {
        for (var (from, i) = (Move, 0); from != null && i < 2; ++i)
        {
            if (moves.Rules.Asked(from, kind, Asks) is { } leads) return moves.State(leads);
            from = moves.Rules.Onward(from.State).FirstOrDefault() is { } next ? moves.State(next) : null;
        }
        return null;
    }

    private static Vector3 Bent(Vector3 from, Vector3 to, float share)
    {
        share = MathF.Min(1f, share);
        var led = from.Lerp(to, share);
        float angle = from.AngleTo(to);
        var turned = MathF.Sin(angle) >= 0.0001f ? (from * MathF.Sin((1f - share) * angle) + to * MathF.Sin(share * angle)) / MathF.Sin(angle) : from;
        var mean = 0.5f * (led + turned);
        return mean.LengthSquared() > 1e-8f ? mean.Normalized() : from;
    }

    private float Reading(uint what)
    {
        float length = Move is { } move ? move.Length / move.Rate : 1f;
        return what switch
        {
            0 => _asked,
            0x35 => Bladed ? 1f : 0f,
            0x5B => _spent,
            0x5D => MathF.Min(1f, _spent / length),
            0x68 => MathF.Max(0f, length - _spent),
            0x5F or 0x7D or 0x7F => Level(_told).IsZeroApprox() ? 0f : Mathf.RadToDeg(Forward.SignedAngleTo(Level(_told).Normalized(), Vector3.Up)),
            0x72 => _told.IsZeroApprox() ? 0f : Mathf.RadToDeg(MathF.Asin(Math.Clamp(_told.Y, -1f, 1f))),
            _ => 0f
        };
    }
}
