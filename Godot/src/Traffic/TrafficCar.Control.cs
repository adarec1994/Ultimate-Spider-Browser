using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal enum Driver { Camera = -1, Ambient = 0, Pursuer = 1, Getaway = 2, Inactive = 3 }

[Flags]
internal enum Arrival { Announce = 1, PullUp = 2, KeepUp = 4, Stop = 8 }

internal sealed partial class TrafficCar
{
    private static readonly float[] Swerve = [0.5f, 1f, 0.5f, -1f, -1f, -1f, -1f, -1f];
    private static readonly Vector3 Nowhere = Vector3.One * -100000f;
    private readonly Stack<Vector3> _detour = [];
    private List<Lane>? _route;
    private Drive _resume;
    private float _swerveSide = 1f, _ramTimer, _goalRadius;
    private int _swerveFrames, _holds;
    private bool _reached;
    private Vector3 _goal = Nowhere;

    public Driver Driver { get; private set; }
    public float SpeedScale { get => _temper; set => _temper = value; }
    public bool Recyclable { get => _recyclable && !Idle; set => _recyclable = value; }
    private bool _recyclable = true;
    public bool Idle { get; private set; }
    public bool Scripted { get; private set; }
    public bool OpenToDrivers { get; set; } = true;
    public bool Siren { get; set; }
    public Arrival OnArrival { get; set; }
    public int Health { get; private set; }
    public int Hurt { get; private set; }
    public int NoseDamage { get; private set; }
    public int TailDamage { get; private set; }
    public TrafficCar? Follows { get; private set; }
    public Func<Vector3?>? FollowPoint { get; private set; }
    public TrafficCar? Chaser { get; private set; }
    public float Steering => _steer;
    public float Brake { get; private set; }
    public float Skid { get; private set; }
    public int SwerveFrames => _swerveFrames;
    public bool Parked => State == Drive.Parked;
    public bool Disabled => Health - Hurt <= 0;
    public bool Halted => State is Drive.Crippled or Drive.PulledUp;
    public bool Spent => Halted && Speed < 1e-4f && Disabled;

    private void ResetControl(int health)
    {
        SetDriver(Driver.Ambient);
        _detour.Clear();
        _route = null;
        _resume = Drive.Following;
        _swerveSide = 1f;
        _swerveFrames = _holds = 0;
        _ramTimer = _goalRadius = 0f;
        _goal = Nowhere;
        _reached = false;
        Recyclable = OpenToDrivers = true;
        Scripted = Siren = Idle = false;
        OnArrival = Arrival.Announce;
        Health = health;
        Hurt = NoseDamage = TailDamage = 0;
        Follows = Chaser = null;
        FollowPoint = null;
        Brake = Skid = 0f;
    }

    public void SetDriver(Driver driver)
    {
        if (Driver == driver) return;
        Driver = driver;
        if (driver == Driver.Camera) Recyclable = false;
        if (driver == Driver.Inactive) Speed = Skid = Brake = 0f;
        world.DriverChanged(this);
    }

    public void Park(Vector3 position, Vector3 forward, int health)
    {
        Reset();
        ResetControl(health);
        Active = true;
        Position = position;
        Forward = new Vector3(forward.X, 0f, forward.Z).Normalized();
        Target = position;
        State = Drive.Parked;
    }

    public void Drift(Vector3 position) => Position = position;

    public void SetHealth(int health)
    {
        Health = health;
        Hurt = 0;
        ShowDamage();
    }

    public void Repair(int points)
    {
        Hurt = Health - Math.Clamp(points, 0, Health);
        ShowDamage();
    }

    public bool Damage(int amount)
    {
        if (Disabled || amount <= 0) return false;
        Hurt = Math.Min(Hurt + amount, Health);
        if (Disabled)
        {
            Cripple();
            ShowDamage();
            OpenToDrivers = false;
            return true;
        }
        if (_swerveFrames == 0 && State == Drive.Following)
        {
            _swerveFrames = Swerve.Length;
            _swerveSide = -_swerveSide;
        }
        ShowDamage();
        return false;
    }

    private void ShowDamage() => NoseDamage = TailDamage = Math.Clamp((int)(Hurt / (Health + 1f) * 4f), 0, 3);

    public void SetNoseDamage(int stage) => NoseDamage = Math.Clamp(stage, 0, 3);
    public void SetTailDamage(int stage) => TailDamage = Math.Clamp(stage, 0, 3);
    public void SetSwerve(float amount)
    {
        if (_swerveFrames != 0 || State != Drive.Following) return;
        _swerveFrames = Math.Clamp((int)(amount * 8f), 0, 8);
        _swerveSide = -_swerveSide;
    }

    private void Interrupt(Drive state)
    {
        if (!Halted) _resume = State;
        State = state;
    }

    public void Cripple()
    {
        if (Parked) return;
        if (State != Drive.Crippled) _swerveSide = world.Random.NextSingle() * 2f - 1f;
        Interrupt(Drive.Crippled);
    }

    public void PullUp()
    {
        if (!Parked) Interrupt(Drive.PulledUp);
    }

    public void Resume()
    {
        if (Halted) State = _resume;
    }

    public void Hold()
    {
        if (_holds++ == 0) PullUp();
    }

    public void Unhold()
    {
        if (_holds > 0 && --_holds == 0) Resume();
    }

    public void Take()
    {
        Scripted = true;
        Recyclable = Idle = false;
    }

    public void Retire()
    {
        PullUp();
        Take();
        SetDriver(Driver.Inactive);
        Idle = true;
    }

    public void Goto(Vector3 point, float radius)
    {
        Scripted = true;
        _goal = point;
        _goalRadius = radius;
        _reached = false;
        Replan();
        Plan();
        Resume();
    }

    public void Follow(TrafficCar? car, Func<Vector3?>? point, float radius)
    {
        Scripted = true;
        Follows = car;
        FollowPoint = point;
        _goalRadius = radius;
        _reached = false;
        _route = null;
        Replan();
    }

    private void Plan() => _route = Lane == null || Parked ? null : world.Route(NextLane ?? Lane, _goal);

    private void Replan()
    {
        if (State is Drive.TurningOut or Drive.TurningIn) return;
        NextLane = null;
        Turn = 0;
    }

    public void Drop(Lane lane, Vector3 position, int segment, bool moving = true)
    {
        var saved = (Driver, _temper, Recyclable, OpenToDrivers, Siren, OnArrival, Health, Hurt, NoseDamage, TailDamage,
            _goal, _goalRadius, _reached, Follows, FollowPoint);
        Spawn(lane, position, segment, false, Health);
        (var driver, _temper, _, OpenToDrivers, Siren, OnArrival, Health, Hurt, NoseDamage, TailDamage,
            _goal, _goalRadius, _reached, Follows, FollowPoint) = saved;
        if (Health == 0) SetHealth(50);
        if (!moving) Speed = 0f;
        SetDriver(driver);
        Take();
    }

    private bool Trails => Follows != null || FollowPoint != null;

    private Vector3? Goal()
    {
        Vector3? at = null;
        if (Follows is { Active: false }) Follows = null;
        if (Follows != null) at = Follows.Target;
        else if (FollowPoint != null && (at = FollowPoint()) == null) FollowPoint = null;
        if (at is { } place) (_goal, _reached) = (place, false);
        return _reached || _goal == Nowhere ? null : _goal;
    }

    private void CheckRestart()
    {
        if (Disabled || _holds > 0 || (OnArrival & Arrival.KeepUp) == 0) return;
        if (Goal() is not { } goal || Lane.Flat(Position + Forward * 2f - goal) >= _goalRadius * _goalRadius) Resume();
    }

    private void CheckArrival(Vector3 nose)
    {
        if (_goal == Nowhere || _reached || Lane.Flat(nose - _goal) >= _goalRadius * _goalRadius) return;
        _reached = !Trails;
        if ((OnArrival & Arrival.Announce) != 0) world.Announce("FINISHED_TRAFFIC_GOTO", this);
        if ((OnArrival & Arrival.Stop) != 0) Cripple();
        else if ((OnArrival & Arrival.PullUp) != 0) PullUp();
    }

    private void KeepDistance(Vector3 nose, ref float scale, ref bool stop)
    {
        Vector3? at = Follows is { Active: true } car ? car.Position : FollowPoint?.Invoke();
        if (at is not { } target) return;
        float distance = MathF.Sqrt(Lane.Flat(target - nose));
        if (Follows is { State: Drive.Crippled } && distance < 15f)
        {
            Cripple();
            _swerveSide *= 0.5f;
        }
        else if (distance > 30f) scale *= 2f;
        else if (distance > 3f) scale *= (1f - (distance - 3f)) / 27f + (distance - 3f) * 2f / 27f;
        else
        {
            if (distance < 1.5f) scale = 0f;
            stop = true;
        }
    }

    private void ClearTheWay()
    {
        if (Lane == null || !world.Chasing) return;
        foreach (var lane in new[] { Lane, NextLane })
        {
            if (lane == null) continue;
            for (int i = lane.Cars.Count - 1; i >= 0; --i)
            {
                var other = lane.Cars[i];
                if (other != this && other is { Driver: Driver.Ambient, Recyclable: true }) other.GiveWay(this, lane == Lane);
            }
        }
    }

    private static int Side(Lane lane)
    {
        if (lane.End is not { } road) return 4;
        var way = road.In.FindAll(l => l.Kind == lane.Kind);
        if (way.Count <= 1) return 4;
        if (way[0] == lane) return 2;
        var back = road.Out.FindAll(l => l.Kind == lane.Kind);
        if (way[^1] == lane || back.Count > 0 && back[0] == lane) return 1;
        return back.Count > 0 && back[^1] == lane ? 2 : 4;
    }

    internal void Heed(TrafficCar siren)
    {
        const float Room = 400f;
        if (Driver != Driver.Ambient || Chaser != null || Parked || State is not (Drive.Following or Drive.Entering) || Lane is not { } lane) return;
        var nose = Position + Forward * 2f;
        if (lane.Nodes.Length > 2 || Lane.Flat(nose - Target) < Room || Lane.Flat(Position - lane.First) < 100f) return;
        Chaser = siren;
        Detour(Drive.Yielding, nose, 2.4f, 2f);
    }

    private bool Heeding => State == Drive.Yielding && _detour.Count < 3 && Chaser is { Active: true, Lane: null, Siren: true } siren && Lane.Flat(siren.Position - Position) < 2500f && (siren.Position - Position).Dot(Forward) < 7f;

    private void GiveWay(TrafficCar chaser, bool now)
    {
        if (Chaser != null || State == Drive.Yielding) return;
        bool room = !world.Escaping && State is not (Drive.TurningOut or Drive.TurningIn) && Lane!.Nodes.Length <= 2 && Side(Lane) != 1 &&
            !Lane.Cars.Exists(c => c.Chaser != null) && Lane.Cars.IndexOf(chaser) == Place + 1 &&
            Lane.Flat(Position + Forward * 2f - Target) > 625f && Lane.Flat(Position - Lane.First) > 625f;
        if (!room)
        {
            if (world.Escaping || Lane!.End is { Out.Count: <= 1 }) world.Discard(this);
            return;
        }
        Chaser = chaser;
        if (now) PullOver();
    }

    private void PullOver()
    {
        if (Chaser is not { Active: true } chaser)
        {
            EndDetour();
            return;
        }
        float gap = Lane.Flat(chaser.Position - Position);
        if (State == Drive.Yielding)
        {
            if (chaser.Lane == Lane && _detour.Count < 3 && gap < 400f && Lane != null && Lane.Cars.IndexOf(chaser) == Place + 1)
                chaser.Overtake(this);
            return;
        }
        if (State is not (Drive.Following or Drive.Entering)) return;
        var nose = Position + Forward * 2f;
        if (gap >= 900f && Lane.Flat(nose - Target) >= 729f) return;
        Detour(Drive.Yielding, nose, 4f, 3.5f);
    }

    private void Overtake(TrafficCar other)
    {
        if (State is not (Drive.Following or Drive.Entering) || _timer > 0f || Lane is not { } lane) return;
        int mine = lane.Cars.IndexOf(this), theirs = lane.Cars.IndexOf(other);
        if (mine < 0 || theirs < 0) return;
        (lane.Cars[mine], lane.Cars[theirs]) = (other, this);
        _timer = 3.5f;
        Detour(Drive.Overtaking, Position + Forward * 2f, -2.75f, -2.25f);
    }

    private void Detour(Drive state, Vector3 nose, float near, float far)
    {
        var right = new Vector3(Forward.Z, 0f, -Forward.X);
        _detour.Clear();
        _detour.Push(Target);
        _detour.Push(nose + Forward * 20f);
        _detour.Push(nose + Forward * 15f + right * far);
        State = state;
        Aim(nose + Forward * 5f + right * near);
    }

    private void EndDetour()
    {
        Chaser = null;
        if (State is not (Drive.Yielding or Drive.Overtaking)) return;
        Vector3 last = Target;
        while (_detour.Count > 0) last = _detour.Pop();
        State = Drive.Following;
        Aim(last);
    }

    private void ThinkDetour()
    {
        bool waiting = State == Drive.Yielding && Chaser is { Active: true } chaser && _detour.Count < 3 && world.Chasing &&
            Lane!.Cars.IndexOf(chaser) == Place + 1 && Lane.Flat(chaser.Position - Position) < 3600f;
        if (waiting || Heeding) return;
        if (_detour.Count > 0) Aim(_detour.Pop());
        if (_detour.Count == 0) EndDetour();
    }

    private void RamPeople(float dt)
    {
        if ((_ramTimer -= dt) > 0f || Halted) return;
        _ramTimer = 0.2f;
        float reach = Model == 1 ? 3.5f : 4.5f;
        if (Speed > 5f) reach += Speed / 15f;
        float force = Speed * Speed * 0.06f;
        if (force >= 1f) world.Ram(this, Position + Forward * (Radius - 0.5f), reach, Math.Min(force, 25f));
    }

    private float SwerveSteer(float steer)
    {
        if (_swerveFrames == 0 || Lane!.Nodes.Length > 2 || State != Drive.Following) return steer;
        float turn = _swerveSide * Swerve[Swerve.Length - _swerveFrames--] * 0.5f;
        return Speed > 15f ? turn * 15f / Speed : turn;
    }
}
