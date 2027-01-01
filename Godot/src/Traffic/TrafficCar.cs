using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal enum Drive
{
    Spawned = 1, Entering = 2, Following = 3, ChangingLane = 4, Overtaking = 5, Yielding = 6,
    Stopping = 8, Waiting = 9, TurningOut = 10, TurningIn = 11, Crippled = 12, PulledUp = 13, Parked = 14
}

internal interface ITrafficWorld
{
    Random Random { get; }
    TrafficSignals Signals { get; }
    Vector3 Eye { get; }
    Vector3? Hero { get; }
    int LaneChanges { get; set; }
    bool DangerAt(TrafficCar car);
    List<Lane>? Route(Lane from, Vector3 goal);
    float? Ground(Vector3 position);
    bool Chasing { get; }
    bool Escaping { get; }
    bool Raced(Lane lane);
    void DriverChanged(TrafficCar car);
    void Announce(string signal, TrafficCar car);
    void Discard(TrafficCar car);
    void Ram(TrafficCar car, Vector3 nose, float reach, float force);
}

internal sealed partial class TrafficCar(ITrafficWorld world, int model)
{
    private const float ChangeTime = 2.5f;
    public readonly int Model = model;
    public bool Active { get; private set; }
    public bool Visible { get; set; }
    public Vector3 Position { get; private set; }
    public Vector3 Forward { get; private set; } = new(0, 0, 1);
    public float Speed { get; private set; }
    public float Radius { get; init; } = 2.7f;
    public float WheelBase { get; init; } = 3.18f;
    public Drive State { get; private set; }
    public Lane? Lane { get; private set; }
    public Lane? NextLane { get; private set; }
    public int Turn { get; private set; }
    public int Index { get; private set; }
    internal float Steers => _steer;
    public Vector3 Target { get; private set; }

    private Lane? _previous;
    private Crossing? _held;
    private int _heldTurn;
    private float _temper = 1f, _gap = 1.5f, _timer;
    private bool _arrived, _changed;

    private int Place => Lane?.Cars.IndexOf(this) ?? -1;

    private TrafficCar? Ahead()
    {
        int place = Place;
        if (place > 0) return Lane!.Cars[place - 1];
        return NextLane != null && NextLane != Lane && NextLane.Cars.Count > 0 ? NextLane.Cars[^1] : null;
    }

    public void Spawn(Lane lane, Vector3 position, int segment, bool inFront, int health = 50)
    {
        Reset();
        ResetControl(health);
        _temper = world.Random.NextSingle() * 2f * 0.5f + 0.5f;
        _gap = world.Random.NextSingle() * 2f * 0.5f + 1f;
        Active = true;
        Enter(lane, inFront);
        Speed = inFront ? 0f : (world.Random.NextSingle() * 2f - 1f) * 2.5f + 10f;
        State = Drive.Spawned;
        _arrived = true;
        Index = !inFront && lane.Nodes.Length <= 2 ? 0 : segment;
        Vector3 a = lane.Node(Math.Min(Index, lane.Nodes.Length - 2)), b = lane.Node(Math.Min(Index, lane.Nodes.Length - 2) + 1);
        Forward = (b - a).Normalized();
        float along = MathF.Sqrt(Lane.Flat(position - a));
        if (inFront) along -= 5f;
        Position = a + Forward * along;
        Target = b;
        _drift = Vector3.Zero;
    }

    public void Mirror(CarGlimpse from, Vector3 position, Vector3 forward, float dt)
    {
        if (!Active) ResetControl(from.Most);
        (Active, Position, Speed, _steer, Pitch, Roll) = (true, position, from.Speed, from.Steer, from.Pitch, from.Roll);
        if (!forward.IsZeroApprox()) Forward = forward.Normalized();
        (Health, Hurt, NoseDamage, TailDamage) = (from.Most, Math.Max(0, from.Most - from.Left), from.Damage & 15, from.Damage >> 4);
        State = from.Is(CarLooks.Parked) ? Drive.Parked : from.Left == 0 ? Drive.Crippled : Drive.Following;
        (Siren, Recyclable, OpenToDrivers) = (from.Is(CarLooks.Siren), false, false);
        Travelled += Speed * dt;
    }

    internal void Skids(float much) => Skid = much;

    public void Remove()
    {
        if (!Active) return;
        Reset();
        ResetControl(0);
        Active = false;
    }

    private void Reset()
    {
        ReleaseTurn();
        _previous?.Cars.Remove(this);
        Lane?.Cars.Remove(this);
        _previous = Lane = NextLane = null;
        Turn = Index = 0;
        Speed = _steer = Pitch = Roll = _timer = 0f;
        _arrived = _changed = false;
    }

    private void Enter(Lane lane, bool inFront = false)
    {
        if (Lane == lane) return;
        Lane?.Cars.Remove(this);
        Lane = lane;
        if (lane.Cars.Contains(this)) return;
        if (inFront) lane.Cars.Insert(0, this);
        else lane.Cars.Add(this);
    }

    private void Aim(Vector3 point)
    {
        Target = point;
        _arrived = false;
    }

    private void ReleaseTurn()
    {
        if (_held == null) return;
        _held.Release(_heldTurn);
        _held.Turning.Remove(this);
        _held = null;
    }

    private bool HoldTurn()
    {
        ReleaseTurn();
        if (Lane?.End is not { } arm || !arm.Crossing.Reserve(Turn)) return false;
        _held = arm.Crossing;
        _heldTurn = Turn;
        _held.Turning.Add(this);
        return true;
    }

    private bool Stopped() => Lane?.End is { } arm && world.Signals.For(arm.Slot) != Light.Green;

    private void PlanTurn()
    {
        if (Lane?.End is not { } arm) return;
        if (FollowRoute()) return;
        Turn = Goal() is { } goal ? RoadGraph.TurnTowards(arm, Lane, goal, Trails, world.Random)
            : RoadGraph.ChooseTurn(arm, Lane, world.Random);
        NextLane = Turn == 0 ? null : RoadGraph.Next(arm, Lane, Turn, Position);
        if (Driver == Driver.Ambient || NextLane?.Sibling() is not { } beside) return;
        if (Driver == Driver.Pursuer && Follows?.Lane is { } theirs && (theirs == NextLane || theirs == beside)) NextLane = theirs;
        else if (beside.Cars.Count < NextLane.Cars.Count) NextLane = beside;
    }

    private bool FollowRoute()
    {
        if (_route == null) return false;
        while (_route.Count > 0 && _route[^1] is var here && here.Start == Lane!.Start && here.End == Lane.End) _route.RemoveAt(_route.Count - 1);
        if (_route.Count > 0 && RoadGraph.TurnInto(Lane!, _route[^1]) is var turn && turn != 0)
        {
            (Turn, NextLane) = (turn, _route[^1]);
            return true;
        }
        _route = null;
        return false;
    }

    private void StartLane(Lane lane, bool turned)
    {
        if (turned) ReleaseTurn();
        _changed = false;
        Enter(lane);
        NextLane = null;
        Turn = 0;
        if (!turned && Lane.Flat(Position - lane.Node(1)) > 1f)
        {
            Index = 0;
            State = Drive.Entering;
            Aim(lane.First + (lane.Node(1) - lane.First).Normalized());
        }
        else
        {
            Index = 1;
            State = Drive.Following;
            Aim(lane.Node(1));
        }
    }

    private bool StartTurn()
    {
        if (Lane == null) return false;
        bool raced = world.Chasing && world.Raced(Lane);
        if (Driver == Driver.Ambient && world.Chasing && !raced)
        {
            ReleaseTurn();
            return false;
        }
        if (Turn == 0 || NextLane == null) PlanTurn();
        if (Turn == 0 || NextLane == null || (Driver == Driver.Ambient && Stopped()))
        {
            ReleaseTurn();
            State = Drive.Stopping;
            _timer = 0f;
            return false;
        }
        while (raced && NextLane.Blocked(false) && NextLane.Cars.Count > 0 && NextLane.Cars[^1] is { Speed: <= 2.5f, Driver: Driver.Ambient, Recyclable: true } slow)
            world.Discard(slow);
        if (NextLane.Blocked(false))
        {
            ReleaseTurn();
            State = Drive.Waiting;
            return false;
        }
        if (!HoldTurn())
        {
            if (Driver == Driver.Ambient) Turn = 0;
            State = Drive.Waiting;
            return false;
        }
        var next = NextLane;
        if (Turn == 2)
        {
            StartLane(next, false);
            return true;
        }
        Vector3 end = Lane.Last;
        if (Lane.Flat(end - next.First) >= 100f &&
            Cross(Lane.Node(Lane.Nodes.Length - 2), end, next.First, next.Node(1)) is { } corner)
        {
            var toward = new Vector3(corner.X - end.X, end.Y - Lane.Node(Lane.Nodes.Length - 2).Y, corner.Y - end.Z);
            if (Lane.Flat(toward) < 2500f && !toward.IsZeroApprox())
            {
                State = Drive.TurningOut;
                Aim(end + toward.Normalized() * (WheelBase * WheelBase * 0.1953125f));
                return true;
            }
        }
        StartLane(next, true);
        return true;
    }

    private static Vector2? Cross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector2 p = new(a.X, a.Z), r = new(b.X - a.X, b.Z - a.Z), q = new(c.X, c.Z), s = new(d.X - c.X, d.Z - c.Z);
        float det = r.Cross(s);
        return Math.Abs(det) < 1e-4f ? null : p + r * ((q - p).Cross(s) / det);
    }

    public void Advance(float dt)
    {
        if (!Active || Lane == null || Idle || Driver == Driver.Inactive) return;
        _timer -= dt;
        Think();
        if (Active && Lane != null) Steer(dt);
    }

    private void Think()
    {
        if (Halted)
        {
            ReleaseTurn();
            CheckRestart();
            return;
        }
        if (!_arrived)
        {
            if (State == Drive.Following && !_changed) CheckLaneChange();
            return;
        }
        switch (State)
        {
            case Drive.Spawned:
                Index++;
                Aim(Lane!.Node(Index));
                State = Drive.Following;
                _changed = false;
                if (Ahead() is { } leader) Speed = Math.Min(Speed, leader.Speed);
                break;
            case Drive.ChangingLane:
                _previous?.Cars.Remove(this);
                _previous = null;
                NextNode();
                break;
            case Drive.Entering:
            case Drive.Following:
                ReleaseTurn();
                Index++;
                NextNode();
                break;
            case Drive.Yielding:
            case Drive.Overtaking:
                ThinkDetour();
                break;
            case Drive.Stopping:
                ReleaseTurn();
                if (Driver != Driver.Ambient || Math.Abs(Speed) < 1e-4f) State = Drive.Waiting;
                break;
            case Drive.Waiting:
                ReleaseTurn();
                StartTurn();
                break;
            case Drive.TurningOut when NextLane != null:
                State = Drive.TurningIn;
                Aim(NextLane.First);
                break;
            case Drive.TurningIn when NextLane != null:
                StartLane(NextLane, true);
                break;
            default:
                State = Drive.Waiting;
                break;
        }
    }

    private void NextNode()
    {
        if (Index >= Lane!.Nodes.Length)
        {
            StartTurn();
            return;
        }
        State = Drive.Following;
        Aim(Lane.Node(Index));
    }

    private void CheckLaneChange()
    {
        if (Driver != Driver.Ambient || Chaser != null || world.LaneChanges > 0 || _timer > 0f || Lane!.Nodes.Length > 2) return;
        var nose = Position + Forward * 2f;
        if (Lane.Flat(nose - Target) <= 400f || Lane.Flat(nose - world.Eye) > 2025f) return;
        if (Lane.Sibling() is not { } lane || Ahead() is not { } leader || leader.State == Drive.ChangingLane) return;
        if (Lane.Flat(leader.Position - nose) < 56.25f) return;

        var way = (lane.Last - lane.First).Normalized();
        float here = (nose - lane.First).Dot(way);
        int place = 0;
        while (place < lane.Cars.Count && (lane.Cars[place].Position - lane.First).Dot(way) > here) place++;
        var behind = place < lane.Cars.Count ? lane.Cars[place] : null;
        var ahead = place > 0 ? lane.Cars[place - 1] : null;
        foreach (var other in new[] { behind, ahead })
            if (other != null && (other.State == Drive.ChangingLane || Lane.Flat(other.Position - nose) < 225f)) return;
        if (ahead != null && ahead.Speed <= leader.Speed) return;

        var beside = RoadGraph.Nearest(lane, nose, out int segment);
        if (Lane.Flat(beside - Lane.Node(Index)) <= 400f) return;
        var point = lane.First + way * ((beside - lane.First).Length() + Math.Min(15f, Math.Max(5f, 2f * Speed)));
        if (Math.Abs(Angle(Forward, point - nose)) > 2.3561945f) return;

        world.LaneChanges++;
        _changed = true;
        _previous = Lane;
        Lane = lane;
        lane.Cars.Insert(place, this);
        NextLane = null;
        Turn = 0;
        Index = Math.Min(segment + 1, lane.Nodes.Length - 1);
        _timer = ChangeTime;
        State = Drive.ChangingLane;
        Aim(point);
    }
}
