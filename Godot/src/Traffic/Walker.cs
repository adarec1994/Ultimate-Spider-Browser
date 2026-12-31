using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

internal enum Mood { Walking, WaitingToCross, Dodging, Fleeing, Cowering, Pointing, Spotting, Looking, Cheering, Calming, Down, Fed }

internal interface IWalkerWorld
{
    Random Random { get; }
    TrafficSignals Signals { get; }
    PointsOfInterest Interests { get; }
    IReadOnlyList<Threat> Threats { get; }
    IReadOnlyList<Walker> Walkers { get; }
    bool Obstructed(Vector3 from, Vector3 to);
    (Vector3 Point, Vector3 Normal)? Meets(Vector3 from, Vector3 to);
    IEnumerable<Lane> LanesNear(Vector3 position, float radius);
    float ClipLength(Walker walker, string clip);
}

internal readonly record struct Threat(Vector3 Position, Vector3 Velocity);

internal sealed class Walker(IWalkerWorld world, int index, bool female) : IMark, IPrey
{
    private const float FullHealth = 60f, GotoRadius = 0.5f, FleeRadius = 2f, Fast = 8f, Slow = 4f, FleeDistance = 30f,
        MinFlee = 5f, CowerTime = 5f, NearFlee = 20f, StepSpeed = 2.2f, Close = 5f, Distant = 10f;
    public readonly int Index = index;
    public readonly bool Female = female;
    public bool Active { get; private set; }
    public Vector3 Position { get; set; }
    public Vector3 Forward { get; private set; } = new(0, 0, 1);
    public Mood Mood { get; private set; }
    public string Clip { get; private set; } = "";
    public int ClipSerial { get; private set; }
    public float Speed { get; private set; }
    public float Health { get; private set; }
    public int Look { get; private set; }
    public Lane? Lane { get; private set; }
    public float Stuck { get; private set; }

    private bool _reverse;
    private int _node, _frame;
    private float _side, _time, _pace, _haste, _cries;
    private bool _astray, _frozen;
    private Vector3 _target, _flee, _dodge;
    private PointsOfInterest.Point? _seen;
    private Vector3 _throw;
    public const string Chat = "City";
    public string? Cry { get; set; }
    public bool Limp { get; private set; }
    public Vector3 Toss { get; private set; }

    public void Slides(Vector3 hips, Vector3 ahead) => (Limp, Position, Forward) = (true, hips, ahead);
    public Action? Forwards { get; set; }

    public void Mirror(Vector3 position, Vector3 forward, Mood mood, string clip, int serial, float speed, int look, Transform3D? held, bool swallowed)
    {
        (Active, Position, Forward, Mood, Clip, ClipSerial, Speed, Look) = (true, position, forward, mood, clip, serial, speed, look);
        (Held, Swallowed, Health) = (held, swallowed, mood == Mood.Down ? 0f : FullHealth);
    }
    public Transform3D? Held { get; private set; }

    private static float Flat(Vector3 v) => v.X * v.X + v.Z * v.Z;
    private static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);

    public void Spawn(Lane lane, Vector3 position, int segment, bool reverse, float side)
    {
        Active = true;
        Flying = _frozen = _astray = Unheld = Limp = false;
        Look = world.Random.Next(ushort.MaxValue + 1);
        Health = FullHealth;
        _side = side;
        _seen = null;
        Stuck = Speed = _time = 0f;
        Position = position;
        _pace = Female ? (Look % 5) switch { 0 => 1f, 1 => 1.25f, _ => 2f } : Look % 6 == 0 ? 1.5f : 2f;
        Follow(lane, reverse, reverse ? segment : segment + 1);
        var ahead = Level(_target - Position);
        if (!ahead.IsZeroApprox()) Forward = ahead.Normalized();
        Enter(Mood.Walking);
        Cry = Chat;
    }

    public void Remove()
    {
        Active = Flying = Swallowed = false;
        Lane = null;
        Held = null;
        Cry = null;
        _throw = Vector3.Zero;
    }

    private void Follow(Lane lane, bool reverse, int node)
    {
        Lane = lane;
        _reverse = reverse;
        _node = Math.Clamp(node, 0, lane.Nodes.Length - 1);
        _target = Offset(lane, _node);
    }

    private Vector3 Offset(Lane lane, int node)
    {
        var along = lane.Node(node == 0 ? 1 : node) - lane.Node(node == 0 ? 0 : node - 1);
        var side = new Vector3(along.Z, 0f, -along.X).Normalized();
        return lane.Node(node) + side * _side;
    }

    private void Play(string clip)
    {
        Clip = clip;
        ClipSerial++;
    }

    private void Enter(Mood mood)
    {
        Mood = mood;
        Speed = 0f;
        switch (mood)
        {
            case Mood.Walking: Play("walk"); break;
            case Mood.WaitingToCross: Play("idle"); break;
            case Mood.Fleeing: Play(world.Random.Next(2) == 0 ? "run" : "runscream"); break;
            case Mood.Cowering:
                Play("cower_in");
                Cry = "Fear";
                _time = CowerTime;
                break;
            case Mood.Pointing or Mood.Spotting or Mood.Looking:
                Play(mood switch { Mood.Pointing => "point", Mood.Spotting => "spot", _ => "idle" });
                _time = 4f + 3f * world.Random.NextSingle();
                break;
            case Mood.Cheering:
                Play("cheer");
                _time = 2f;
                break;
            case Mood.Calming:
                Play("idle");
                _time = 1f + 2f * world.Random.NextSingle();
                break;
        }
    }

    private void Timed(Mood mood, string clip)
    {
        Mood = mood;
        Speed = 0f;
        Play(clip);
        _time = Math.Max(0.2f, world.ClipLength(this, clip));
    }

    public void Advance(float dt)
    {
        if (!Active || Mood == Mood.Fed) return;
        if (Mood == Mood.Down)
        {
            if (Limp) return;
            _drop = Unheld ? _drop + 9.8f * dt : 0f;
            Position += Vector3.Down * (_drop * dt);
            if (_throw.IsZeroApprox()) return;
            if (!world.Obstructed(Position, Position + _throw.Normalized() * 0.5f)) Position += _throw * dt;
            _throw = _throw.MoveToward(Vector3.Zero, 12f * dt);
            return;
        }
        if (Mood != Mood.Dodging)
        {
            if (FindDodge() is var (away, heading))
            {
                Dodge(away, heading);
                return;
            }
            Notice();
        }
        switch (Mood)
        {
            case Mood.Walking:
                Walk(dt);
                break;
            case Mood.WaitingToCross:
                Face(_target - Position, dt);
                if (MayCross()) Enter(Mood.Walking);
                break;
            case Mood.Dodging:
                if (_time > 0.35f) Position += _dodge * (StepSpeed * dt);
                if ((_time -= dt) <= 0f) Settle();
                break;
            case Mood.Fleeing:
                if ((_cries -= dt) <= 0f) (Cry, _cries) = _haste > Slow ? ("Terror", 4f) : ("Fear", 3f);
                if (Move(_flee, _haste, FleeRadius, dt)) React();
                else if (Stuck > 0.6f && (_astray || !Stray())) Enter(Mood.Cowering);
                break;
            case Mood.Cowering:
                if (Clip == "cower_in" && _time < CowerTime - world.ClipLength(this, "cower_in")) Play("cower");
                if ((_time -= dt) > 0f) break;
                if (_frozen && _seen != null) _time = 1f;
                else if (Clip != "cower_out")
                {
                    Play("cower_out");
                    _time = world.ClipLength(this, "cower_out");
                }
                else React();
                break;
            case Mood.Pointing or Mood.Spotting or Mood.Looking or Mood.Cheering or Mood.Calming:
                if (_seen is not { } point)
                {
                    Settle();
                    Cry ??= Chat;
                    break;
                }
                if (Mood != Mood.Calming) Face(point.Position - Position, dt);
                if ((_time -= dt) <= 0f) Wonder(point.Position.DistanceTo(Position), world.Random.NextSingle());
                break;
        }
    }

    private void Settle()
    {
        Stuck = 0f;
        if (RoadGraph.Closest(world.LanesNear(Position, 80f), Position) is not { } lane)
        {
            Enter(Mood.WaitingToCross);
            return;
        }
        RoadGraph.Nearest(lane, Position, out int segment);
        bool reverse = Forward.Dot(lane.Node(segment + 1) - lane.Node(segment)) < 0f;
        Follow(lane, reverse, reverse ? segment : segment + 1);
        Enter(Mood.Walking);
    }

    private void Walk(float dt)
    {
        if (Lane == null) { Settle(); return; }
        if (Stuck > 1.5f)
        {
            _reverse = !_reverse;
            Follow(Lane, _reverse, _node + (_reverse ? -1 : 1));
            Stuck = 0f;
        }
        if (!Move(_target, _pace, GotoRadius, dt)) return;
        int next = _node + (_reverse ? -1 : 1);
        if (next >= 0 && next < Lane.Nodes.Length)
        {
            _node = next;
            _target = Offset(Lane, next);
            return;
        }
        SelectLane();
    }

    private void SelectLane()
    {
        var arm = _reverse ? Lane!.Start : Lane!.End;
        for (int attempt = 0; arm != null && attempt < 3; ++attempt)
        {
            int turn = RoadGraph.ChooseTurn(arm, Lane, world.Random);
            if (turn == 0 || RoadGraph.Next(arm, Lane, turn, Position) is not { } next || next == Lane) continue;
            bool reverse = next.End?.Crossing == arm.Crossing &&
                (next.Start?.Crossing != arm.Crossing || Flat(next.Last - Position) < Flat(next.First - Position));
            Follow(next, reverse, reverse ? next.Nodes.Length - 1 : 0);
            _street = arm;
            if (!MayCross()) Enter(Mood.WaitingToCross);
            return;
        }
        Follow(Lane, !_reverse, _reverse ? 1 : Lane.Nodes.Length - 2);
    }

    private Road? _street;

    private bool MayCross()
    {
        var step = Level(_target - Position);
        if (_street == null || Lane == null || step.LengthSquared() < 64f) return true;
        var lane = _street.All.Find(l => l.Kind == LaneKind.Pedestrian) ?? _street.All[0];
        bool along = Math.Abs(step.Normalized().Dot(Level(lane.Last - lane.First).Normalized())) > 0.7071f;
        return world.Signals.For(along ? _street.Slot : _street.Slot + 1) == Light.Green;
    }

    private void Face(Vector3 direction, float dt)
    {
        direction = Level(direction);
        if (direction.LengthSquared() < 1e-4f) return;
        float angle = TrafficCar.Angle(Forward, direction);
        (float sin, float cos) = MathF.SinCos(Math.Clamp(angle, -7f * dt, 7f * dt));
        Forward = new Vector3(Forward.X * cos + Forward.Z * sin, 0f, Forward.Z * cos - Forward.X * sin).Normalized();
    }

    private bool Move(Vector3 target, float speed, float radius, float dt)
    {
        var way = Level(target - Position);
        float distance = way.Length();
        if (distance < radius) return true;
        way /= distance;
        foreach (var other in world.Walkers)
        {
            if (other == this || !other.Active || other.Speed <= 0f) continue;
            var gap = Level(other.Position - Position);
            if (gap.LengthSquared() is >= 4f or < 1e-4f || way.Dot(gap.Normalized()) <= 0.5f ||
                other.Forward.Dot(way) <= 0.8f || other.Speed >= speed) continue;
            speed = other.Speed;
        }
        Face(way, dt);
        Speed = speed * Math.Clamp(Forward.Dot(way), 0f, 1f);
        var step = way * Math.Min(Speed * dt, distance);
        if (Speed > 0f && world.Obstructed(Position, Position + way * 0.45f))
        {
            var slide = new Vector3(way.Z, 0f, -way.X) * (_side < 0f ? 1f : -1f);
            step = world.Obstructed(Position, Position + slide * 0.45f) ? Vector3.Zero : slide * (Speed * dt);
            Stuck += step.IsZeroApprox() ? dt : 0.25f * dt;
        }
        else Stuck = 0f;
        Position += step;
        return false;
    }

    private (Vector3 Away, Vector3 Heading)? FindDodge()
    {
        foreach (var threat in world.Threats)
        {
            var from = Position - threat.Position;
            float distance = from.LengthSquared(), speed = threat.Velocity.Length();
            if (distance >= 25f || speed <= 0.5f) continue;
            var heading = threat.Velocity / speed;
            if (distance < 0.64f && speed < 2f) return (Level(from), heading);
            var own = Forward * Speed;
            float time = 0f, along = 0f;
            Vector3 self = Position;
            for (int pass = 0; pass < 3; ++pass)
            {
                self = Position + own * time;
                along = (self - threat.Position).Dot(heading);
                time = Math.Max(0f, along) / speed;
            }
            if (along < 0f) continue;
            var passes = threat.Position + heading * along;
            if (Level(self - passes).LengthSquared() < 1f) return (Level(Position - passes), heading);
        }
        return null;
    }

    private float Aside()
    {
        if (Lane is not { } lane || lane.Nodes.Length < 2) return 0f;
        int before = Math.Clamp(_node + (_reverse ? 1 : -1), 0, lane.Nodes.Length - 1), after = before == _node ? before + (before == 0 ? 1 : -1) : _node;
        var ahead = Level(lane.Node(after) - lane.Node(before));
        return ahead.IsZeroApprox() ? 0f : Level(Position - _target).Dot(new Vector3(ahead.Z, 0f, -ahead.X).Normalized());
    }

    private void Dodge(Vector3 away, Vector3 heading)
    {
        const float Skew = 0.5f, Room = 0.1f;
        var right = new Vector3(Forward.Z, 0f, -Forward.X);
        var way = Forward * (away.Dot(Forward) > 0f ? 1f : -1f);
        if (MathF.Abs(Forward.Dot(heading)) > Skew)
        {
            bool left = away.Dot(right) < 0f, inner = (Lane?.Start ?? Lane?.End)?.All.Find(l => l.Kind == LaneKind.Pedestrian) == Lane != _reverse;
            float aside = Aside();
            if (left ? aside > (inner ? -Room : 0f) : aside < (inner ? 0f : Room)) way = left ? -right : right;
        }
        if (world.Obstructed(Position, Position + way * 1.2f)) way = -way;
        _dodge = way;
        Cry = "bump";
        float side = right.Dot(way);
        Timed(Mood.Dodging, side > 0.5f ? "dodge_right" : side < -0.5f ? "dodge_left"
            : Forward.Dot(way) > 0f ? "dodge_forward" : "dodge_back");
    }

    private void Notice()
    {
        if (++_frame % 3 != 0) return;
        var point = world.Interests.Strongest(Position);
        if (_seen is { } old && point != null && point.Priority <= old.Priority && world.Interests.Reaches(old, Position)) point = old;
        if (point == _seen) return;
        _seen = point;
        if (point != null) React();
        else if (Mood is not (Mood.Walking or Mood.WaitingToCross or Mood.Cowering)) Settle();
        else return;
        Cry ??= Chat;
    }

    private void React()
    {
        if (_seen is not { } point)
        {
            Settle();
            Cry ??= Chat;
            return;
        }
        float far = point.Position.DistanceTo(Position), luck = world.Random.NextSingle();
        switch (point.Kind)
        {
            case Interest.Danger when _frozen: Enter(Mood.Cowering); break;
            case Interest.Danger when Lane == null: Flee(Fast); break;
            case Interest.Danger when far < NearFlee: Flee(luck < 0.5f ? Fast : Slow); break;
            case Interest.Danger when luck < 0.5f && Mood != Mood.Fleeing: Enter(Mood.Cowering); break;
            case Interest.Danger: Flee(world.Random.NextSingle() < 0.75f ? Slow : Fast); break;
            case Interest.Applause: Enter(Mood.Cheering); break;
            default: Enter(far <= Close ? Mood.Looking : luck < 0.5f ? Mood.Pointing : Mood.Spotting); break;
        }
    }

    private void Wonder(float far, float luck)
    {
        switch (Mood)
        {
            case Mood.Pointing: Enter(far > Distant && luck < 0.7f ? Mood.Spotting : Mood.Looking); break;
            case Mood.Spotting: Enter(luck < 0.5f ? Mood.Looking : Mood.Pointing); break;
            case Mood.Looking: Enter(far > Distant && luck < 0.5f ? Mood.Spotting : far > Close ? Mood.Pointing : Mood.Looking); break;
            case Mood.Cheering: Enter(Mood.Calming); break;
            default: React(); break;
        }
    }

    private void Flee(float speed)
    {
        if (Mood != Mood.Fleeing) _cries = 2f * world.Random.NextSingle();
        _haste = speed;
        if (!Along() && !Stray()) Enter(Mood.Cowering);
        else if (Mood != Mood.Fleeing) Enter(Mood.Fleeing);
    }

    private bool Along()
    {
        if (Lane is not { } lane || _seen is not { } point) return false;
        var (node, away) = Escape(lane, point.Position, true);
        if (!away)
        {
            float best = 0f;
            bool sure = false;
            foreach (var road in (node * 2 < lane.Nodes.Length ? lane.Start : lane.End)?.Crossing.Roads ?? [])
                foreach (var other in road?.All ?? [])
                {
                    if (other == lane || other.Kind != LaneKind.Pedestrian) continue;
                    var (end, clear) = Escape(other, point.Position, false);
                    float far = other.Nodes[end].DistanceSquaredTo(point.Position);
                    if (sure && !clear || (clear == sure && far <= best)) continue;
                    (best, sure, lane, node) = (far, clear, other, end);
                }
            if (best == 0f) return false;
        }
        Follow(lane, node < lane.Nodes.Length / 2, node);
        (_flee, _astray) = (_target, false);
        return !world.Obstructed(Position, Position + Level(_flee - Position).Normalized());
    }

    private (int Node, bool Away) Escape(Lane lane, Vector3 from, bool own)
    {
        int here = 0, best = -1, any = 0;
        float near = float.MaxValue, nearest = float.MaxValue, least = float.MaxValue;
        for (int i = 0; i < lane.Nodes.Length; ++i)
            if (Flat(lane.Nodes[i] - Position) is var far && far < least) (here, least) = (i, far);
        for (int i = 0; i < lane.Nodes.Length; ++i)
        {
            if (own && Math.Abs(i - here) > 1) continue;
            float far = Flat(lane.Nodes[i] - Position);
            if (own && far < FleeRadius * FleeRadius) continue;
            if (Level(lane.Nodes[i] - Position).Dot(Level(from - Position)) <= 0f)
            {
                if (far < near) (best, near) = (i, far);
            }
            else if (far < nearest) (any, nearest) = (i, far);
        }
        return best >= 0 ? (best, true) : (nearest < float.MaxValue ? any : here, false);
    }

    private bool Stray()
    {
        const float Off = 1f, Good = 20f;
        var away = Level(Position - (_seen?.Position ?? Position + Forward));
        away = away.LengthSquared() < 1e-4f ? -Forward : away.Normalized();
        var side = new Vector3(-away.Z, 0f, away.X);
        float longest = 0f;
        foreach (var way in new[] { away, (away + side).Normalized(), (away - side).Normalized(), side, -side })
        {
            float free = world.Meets(Position, Position + way * FleeDistance) is { } wall ? Position.DistanceTo(wall.Point) - Off : FleeDistance;
            if (free <= longest || free < MinFlee) continue;
            (longest, _flee) = (free, Position + way * free);
            if (free >= Good) break;
        }
        if (longest == 0f) return false;
        (_astray, Lane, Stuck) = (true, null, 0f);
        return true;
    }

    public void Ram(float force, Vector3 direction)
    {
        if (!Active || Mood is Mood.Down or Mood.Fed) return;
        if (force < 2.5f)
        {
            Hit();
            return;
        }
        Health = Math.Max(0f, Health - force);
        direction = Level(direction).Normalized();
        Forward = -direction;
        _throw = direction * Math.Min(20f, 2f * force) * 0.5f;
        Toss = _throw + Vector3.Up * MathF.Min(5f, 0.4f * force);
        Mood = Mood.Down;
        Speed = 0f;
        Cry = "thug_hit";
        Play("knockdown");
    }

    public void Cower()
    {
        _frozen = true;
        if (Mood == Mood.Cowering) _time = CowerTime;
        else if (Active && Mood is not (Mood.Down or Mood.Fed)) Enter(Mood.Cowering);
    }

    Vector3 IMark.Place => Held is { } held ? held.Origin : GameSpace.ToGodot(Position);
    Vector3 IMark.Ahead => GameSpace.ToGodot(Forward);
    bool IMark.Around => Edible;
    bool IMark.Standing => Edible;
    bool IMark.Alive => Health > 0f;
    string IMark.Surface => "DEFAULT";
    bool IMark.Expects(in Blow blow, float soon) => false;
    bool IMark.Struck(in Blow blow)
    {
        if (!Edible) return false;
        Hit(blow.Way.IsZeroApprox() ? Vector3.Zero : blow.Way.Normalized() * 5f + blow.Push);
        return true;
    }
    void IMark.Hang(Vector3 from, float length, Material? web) { }

    public bool Edible => Active && Mood is not (Mood.Down or Mood.Fed);
    bool IPrey.Stays => true;
    public bool Fed => Mood == Mood.Fed;

    public void Seize(string clip, Transform3D at)
    {
        Mood = Mood.Fed;
        Speed = 0f;
        Held = at;
        Play(clip);
    }

    public void Carry(Transform3D at)
    {
        if (Mood == Mood.Fed) Held = at;
    }

    public bool Swallowed { get; set; }

    private static readonly Vector3 FlingTravel = new(0f, -0.867f, -4.566f);
    private const float FlingTime = 1.4f, FlingLands = 16f / 30f;
    private Transform3D _flung;
    private bool _landed;

    public void Fling(Transform3D from)
    {
        Seize("feed_end", from);
        _flung = GameSpace.ToGodot(from);
        _time = FlingTime;
        _landed = false;
        Flying = true;
        Health = 0f;
    }

    public bool Flying { get; private set; }
    public bool Unheld { get; set; }
    private float _drop;

    public bool Fly(float dt)
    {
        if (!Flying) return false;
        _time -= dt;
        float share = Math.Clamp(1f - _time / FlingTime, 0f, 1f);
        Held = GameSpace.ToGodot(_flung.TranslatedLocal(FlingTravel * share));
        Swallowed &= FlingTravel.Z * share > -0.6f;
        bool hit = !_landed && FlingTime - _time >= FlingLands;
        _landed |= hit;
        if (_time <= 0f) Discard();
        return hit;
    }

    public bool Bite(float damage)
    {
        Health = Math.Max(0f, Health - damage);
        return Health > 0f;
    }

    float IPrey.Points => Health;

    public void Discard()
    {
        if (Mood != Mood.Fed) return;
        if (Held is { } at)
        {
            Position = GameSpace.ToGodot(at.Origin);
            Forward = Level(GameSpace.ToGodot(-at.Basis.Z)).Normalized();
        }
        Health = 0f;
        Held = null;
        Flying = Swallowed = false;
        Mood = Mood.Down;
    }

    public void Vanish()
    {
        Health = 0f;
        Remove();
    }

    public void Hit(Vector3 toss = default)
    {
        if (!Active || Mood is Mood.Down or Mood.Fed) return;
        Toss = toss;
        if (Forwards != null)
        {
            Forwards();
            return;
        }
        (Health, Mood, Speed, Cry) = (0f, Mood.Down, 0f, "thug_hit");
        Play("knockdown");
    }
}
