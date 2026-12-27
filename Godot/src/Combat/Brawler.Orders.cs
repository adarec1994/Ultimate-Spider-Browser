using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private const float Gravity = 9.81f;

    public Mind? Mind { get; set; }
    public string Team { get; set; } = moves.Team;
    public bool Asleep { get; set; }
    public bool Rooted { get; set; }
    public bool Braced { get; set; }
    public bool Careful { get; set; }
    public bool Peaceful { get; set; }
    public bool Flies { get; set; }
    public bool Steady { get; set; }
    public float Stature { get; set; } = 0.88f;

    private Attack? _under;
    private float _blowTime;
    private bool _landed;
    private float _lands;
    private bool _misses;
    private readonly Dictionary<string, Vector3?> _limbs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<object> _touched = [];
    public string? Touching { get; set; }

    public void Finish()
    {
        if (_under is not { } done) return;
        _under = null;
        world.Acts(this, done, -1f, 0f);
    }

    private Chain? _chain;
    private int _hit, _stage;
    private IReadOnlyList<Move> _stages = [];
    private IReadOnlyList<Move>? _acts;
    private Vector3 _speed;
    private float _gravity;

    private bool Guided => !Rooted && !Clasps && _attack is { Approach: Approach.Step or Approach.Leap or Approach.Bounce } && Move is not { Guides: false };
    public bool Busy => Stance != Stance.Idle;
    public Attack? Blow => Stance == Stance.Striking ? _attack : null;
    public Vector3 Speed => _speed;

    private (float From, float To)[] _warnings = [];
    private float _striking;
    public bool Warns => _warned || Stance == Stance.Striking && Array.Exists(_warnings, w => _striking >= w.From && _striking <= w.To) || Mind?.Looms == true;

    private Vector3? _aim;

    public void Strike(Chain chain, Vector3? at = null)
    {
        _chain = chain;
        _hit = 0;
        _aim = at;
        (_warnings, _striking) = (chain.Warnings, 0f);
        world.Tells(this, "ATTACK_STARTING");
        Begin(chain.Hits[0]);
    }

    public void LoseGrip()
    {
        if (Stance != Stance.Striking) return;
        (_chain, _attack) = (null, null);
        _rest = moves.Recovery;
        Calm();
    }

    private bool Spent(bool over) => _attack is not { Lasts: > 0f } timed ? over :
        _blowTime > timed.Lasts || over && _stage + 1 >= _stages.Count && Move is { } last && moves.Rules.Leads(last);

    private bool _meets, _quits;
    public void Meets() => _meets = true;

    private bool Turns(IReadOnlyList<Move> stages)
    {
        float plight = _meets ? 2f : _misses || _evaded ? 1f : 0f;
        _meets = false;
        if (Move is not { } now || !moves.Rules.Asking(now.State, MoveRules.Plight).Any()) return false;
        if (moves.Rules.Next(now, what => what == MoveRules.Plight ? plight : Asks(what)) is not { } goes) return true;
        for (int i = 0; i < stages.Count; ++i)
        {
            if (!stages[i].State.Equals(goes, StringComparison.OrdinalIgnoreCase)) continue;
            Play(stages[_stage = i], false);
            return true;
        }
        _quits = true;
        return true;
    }

    private bool Follows(bool over)
    {
        if (_attack == null || Armed && _chain == null) return false;
        var stages = _stages;
        float lasts = _attack.Lasts;
        int stood = _stage;
        bool turns = Turns(stages);
        if (_stage != stood) return true;
        bool Missed(int stage) => stages[stage].State.Contains("Fail", StringComparison.OrdinalIgnoreCase);
        if (_stage + 1 < stages.Count && moves.Airy(Move))
        {
            if (Drifts()) _stage = Math.Max(_stage, stages.ToList().IndexOf(Move!));
            return true;
        }
        if (over && !turns && _stage < stages.Count && !Missed(_stage))
        {
            int next = _stage + 1;
            if (stages.Any(s => s.State.Contains("Fail", StringComparison.OrdinalIgnoreCase)))
                while (next < stages.Count && Missed(next) == _landed) next++;
            if (next < stages.Count)
            {
                Play(stages[_stage = next], lasts > 0f && stages[next].Rolls);
                return true;
            }
        }
        if (_chain == null) return false;
        bool goes = _hit + 1 < _chain.Hits.Length && Beat(_chain.Hits[_hit + 1]) != null;
        if (!turns && lasts <= 0f && _stage + 1 < stages.Count && !(Missed(_stage + 1) ? _landed : goes)) return false;
        if (_hit + 1 < _chain.Hits.Length && (_landed || !(_attack.Grips || _attack.Keeps && stages.Any(s => s.When("GRAB_START") != null))))
        {
            if (_quits && _clock < Ready(_chain.Hits[_hit + 1]))
            {
                _chain = null;
                return false;
            }
            if (!_quits && !Spent(over) && (lasts > 0f || _clock < (Beat(_chain.Hits[_hit + 1]) ?? Move?.Once ?? 0f))) return true;
            bool holds = _attack.Keeps && _landed;
            Begin(_chain.Hits[++_hit], holds);
            if (holds && _attack is { } next) world.Harms(this, new Blow(0f, Harm.Directed, Forward, next.Reaction) { Paired = true });
            return true;
        }
        if (_quits || Spent(over)) _chain = null;
        return false;
    }

    private float? Beat(Attack next)
    {
        float from = Ready(next);
        return Move?.Signals.Where(s => s.Is("CMBT_CHAIN") && s.Time >= from).Select(s => (float?)s.Time).Min();
    }

    private float Ready(Attack next) =>
        next.Cue.After.Length == 0 || Array.Exists(next.Cue.After, l => l.Kind == _attack?.Category && !l.Timed) ? 0f : Move?.When("ATTACK") ?? Move?.When("ANIM_ACTION") ?? 0f;

    public void Wait(string category = "")
    {
        if (Stance == Stance.Striking) return;
        if (Flies && Stance == Stance.Idle && moves.Flights.Count > 0 && (category == "" || category.StartsWith("Fly", StringComparison.OrdinalIgnoreCase)))
        {
            _rests = true;
            return;
        }
        if (category != "" && moves.Kind(category) is { Count: > 1 } acts && moves.Next(acts[0]) is { } pose && pose != acts[0] && acts.Contains(pose))
        {
            if (Move == pose || Move == acts[0] && !Loops && _clock >= acts[0].Once) Play(pose, true);
            else if (Move != acts[0] || Loops) Play(acts[0], false);
            return;
        }
        var move = category == "" || category.Equals("Idle_Walk_Run", StringComparison.OrdinalIgnoreCase)
            ? (Peaceful ? null : moves.State("combat_idle")) ?? moves.State("idle") : moves.Kind(category).FirstOrDefault() ?? moves.State(category);
        Play(move ?? moves.State("idle"), true);
    }

    public bool Rounds(string category)
    {
        if (Stance != Stance.Idle || moves.Kind(category) is not { Count: > 1 } acts || !moves.Circles(acts[0])) return false;
        bool among = Move is { } now && acts.Contains(now);
        if ((among ? moves.Rules.Next(Move!, Asks) is { } next ? moves.State(next) : null : acts[0]) is { } move) Play(move, false);
        Loops = !moves.Rules.Asking(Move!.State, MoveRules.Left).Any();
        return true;
    }

    public bool Perform(string category)
    {
        var acts = Clips(category);
        if (acts.Count == 0 && moves.State(category) is { } single) acts = [single];
        if (acts.Count == 0) return false;
        _acts = acts;
        _stage = 0;
        Stance = Stance.Acting;
        Play(acts[0], false);
        return true;
    }

    public bool Show(Move? move)
    {
        if (move == null) return false;
        Play(move, false);
        return true;
    }

    public bool Show(string category) => Show(moves.Kind(category).FirstOrDefault() ?? moves.State(category));
    public bool Shown => !Loops && (Move == null || _clock >= Move.Once);
    public bool Shows(string category) => Move is { } move && (moves.Kind(category).Contains(move) || move.State.Equals(category, StringComparison.OrdinalIgnoreCase));
    public float Moment => _clock;
    public bool Ridden { get; set; }
    public bool Holds(object thing) => Mind?.Wants(thing) == true;

    private void Act(bool over)
    {
        if (!over) return;
        if (_acts != null && ++_stage < _acts.Count)
        {
            Play(_acts[_stage], false);
            return;
        }
        _acts = null;
        Stance = Stance.Idle;
    }

    public (Vector3 At, float Radius)? Leash { get; set; }

    private Vector3 Leashed(Vector3 goal)
    {
        if (Leash is not { } leash) return goal;
        var way = Level(goal - leash.At);
        return way.LengthSquared() <= leash.Radius * leash.Radius ? goal : (leash.At + way.Normalized() * leash.Radius) with { Y = goal.Y };
    }

    private Move? Pace(ref float speed)
    {
        if (moves.Gait(speed) is not { } gait) return (speed < 3f ? moves.State("Walk") : null) ?? moves.State("RUN") ?? moves.State("Run_State") ?? moves.State("Walk");
        speed = gait.Pace;
        return gait;
    }

    private void Steer(Vector3 way, float most)
    {
        if (Level(way).IsZeroApprox()) return;
        float angle = Forward.SignedAngleTo(Level(way).Normalized(), Vector3.Up);
        Forward = Forward.Rotated(Vector3.Up, Math.Clamp(angle, -most, most)).Normalized();
    }

    public bool Run(Vector3 way, float speed, float turn, float dt)
    {
        var gait = Pace(ref speed);
        Play(gait, true);
        Steer(way, turn * dt);
        var before = Position;
        if (!Rooted) Shift(Forward * speed * dt);
        _speed = (Position - before) / dt;
        return Position != before;
    }

    public bool Astray { get; private set; }

    private bool Halts()
    {
        _speed = Vector3.Zero;
        Wait();
        return true;
    }

    public bool Go(Vector3 goal, float speed, float near, float dt, float turn = 0f, bool loose = false)
    {
        goal = Leashed(goal);
        var way = Flies ? goal - Position : Level(goal - Position);
        float distance = way.Length();
        Astray = false;
        if (distance <= near)
        {
            _speed = Vector3.Zero;
            Wait();
            return true;
        }
        if (Rooted) return false;
        if (Flies)
        {
            Hover(goal, MathF.Min(speed, distance * 2f), dt);
            return false;
        }
        if (Via(goal, near, dt, loose) is not { } corner) return Astray = Halts();
        var run = Pace(ref speed);
        Play(run, true);
        var before = Position;
        way = Past(corner, goal, near, dt);
        if (turn > 0f)
        {
            Steer(way, turn * dt);
            Stride(Forward * MathF.Min(speed * dt, distance - near * 0.8f), dt);
        }
        else Press(way, MathF.Min(speed * dt, distance - near * 0.8f), dt);
        _speed = (Position - before) / dt;
        return false;
    }

    private Vector3[]? _route;
    private Vector3 _bound, _left, _stood;
    private int _corner, _glance;
    private float _stuck;
    private bool _nowhere;

    private Vector3? Via(Vector3 goal, float near, float dt, bool loose = true)
    {
        const float Turned = 0.5f, Strayed = 1f, Lost = 0.5f;
        const int Glances = 6;
        (_stood, _stuck) = Position.DistanceTo(_stood) > dt ? (Position, 0f) : (_stood, _stuck + dt);
        if (_route == null || goal.DistanceTo(_bound) > near || Position.DistanceTo(_left) > Strayed || _stuck > Lost)
        {
            var route = world.Route(Position, goal);
            (_route, _bound, _corner, _stuck, _nowhere) = (route ?? [], goal, 0, 0f, route == null);
        }
        else if (_corner < _route.Length - 1 && (_detour.Taken || Level(_route[_corner] - Position).Length() < Turned || ++_glance % Glances == 0 && world.Straight(Position, _route[_corner + 1]))) ++_corner;
        _left = Position;
        return _nowhere && !loose ? null : _corner < _route.Length - 1 ? _route[_corner] : goal;
    }

    public float Girth { get; set; } = Detour.Slim;
    public bool Reckless { get; set; }
    public Vector3 Clear(Vector3 goal, float room) => _detour.Clear(this, goal, room);
    private readonly Detour _detour = new();
    private Vector3 _way, _goes;
    private float _heeds;

    private Vector3 Past(Vector3 corner, Vector3 goal, float near, float dt)
    {
        const float Close = 10f, Far = 50f, Often = 1f / 30f, Seldom = 1f / 6f;
        return Heed(corner, corner == goal, near, dt, Mathf.Lerp(Often, Seldom, MathF.Sqrt(Math.Clamp((Level(corner - Position).LengthSquared() - Close) / (Far - Close), 0f, 1f))));
    }

    private Vector3 Heed(Vector3 goal, bool last, float near, float dt, float often)
    {
        _detour.Look(this, world);
        _heeds += dt;
        if (!_detour.Turned && _heeds < often && !_way.IsZeroApprox() && _goes.DistanceTo(goal) < near) return _way;
        (_heeds, _goes) = (0f, goal);
        return _way = _detour.Steer(this, Level(goal - Position).Normalized(), goal with { Y = Position.Y }, last, near, dt);
    }

    private void Press(Vector3 way, float step, float dt)
    {
        Face(Position + way, dt);
        Stride(way * step * MathF.Max(0f, Forward.Dot(way)), dt);
    }

    public Vector3 Strides { get; private set; }

    private void Stride(Vector3 step, float dt)
    {
        const float Slips = 4f;
        Strides = step / dt;
        if (!Shift(step, true) && _detour.Out(Position) is { } way) Position += way.LimitLength(Slips * dt);
    }

    public void Crouch(string category, Vector3 place, Vector3 ahead, float dt)
    {
        const float Hurry = 4f;
        Wait(category);
        Face(Position + ahead, dt);
        var gap = Level(place - Position);
        if (!Rooted) Position += gap.LimitLength(Hurry * dt);
        _speed = Vector3.Zero;
    }

    private static readonly string[] Sides = ["", "Strafe_Right_Forward", "Strafe_Right", "Strafe_Right_Back", "Strafe_Back", "Strafe_Left_Back", "Strafe_Left", "Strafe_Left_Forward"];

    public bool Sidle(Vector3 goal, Vector3 eye, float speed, float near, float dt)
    {
        goal = Leashed(goal);
        var way = Level(goal - Position);
        float distance = way.Length();
        Astray = false;
        if (distance <= near || Rooted) return Halts();
        Face(eye, dt);
        if (Via(goal, near, dt, false) is not { } corner) return Astray = Halts();
        way = Heed(corner, corner == goal, near, dt, 0f);
        int side = (int)MathF.Round(MathF.Atan2(way.X * -Forward.Z + way.Z * Forward.X, way.Dot(Forward)) * 4f / MathF.PI) & 7;
        if (side == 0 || moves.State(Sides[side]) is not { Path: not null } sideways) sideways = Pace(ref speed);
        if (!(Loops && _clock < 0.5f && Array.Exists(Sides, s => s.Equals(Move?.State, StringComparison.OrdinalIgnoreCase)))) Play(sideways, true);
        if (Move is { Path.Travel: var travel } now) speed = Level(travel).Length() / now.Length;
        var before = Position;
        Stride(way * MathF.Min(speed * dt, distance), dt);
        _speed = (Position - before) / dt;
        return Position == before;
    }

    public bool Travel(Vector3 goal, float speed, float near, float dt)
    {
        var way = goal - Position;
        if (!Flies) way = Level(way);
        float distance = way.Length();
        if (distance <= near) return true;
        if (Rooted) return false;
        if (Flies)
        {
            Hover(goal, speed, dt, true);
            return false;
        }
        var gait = Pace(ref speed);
        var step = way / distance * MathF.Min(speed * dt, distance);
        Position += step;
        _speed = step / dt;
        if (Stance != Stance.Idle) return false;
        Face(goal, dt);
        Play(gait, true);
        return false;
    }

    private void Hover(Vector3 goal, float speed, float dt, bool free = false)
    {
        var way = goal - Position;
        float distance = way.Length();
        if (distance < 0.01f) return;
        if (!free && world.Obstructed(Position, Position + way / distance * MathF.Min(distance, MathF.Max(2f, speed * 0.5f)))) way = Vector3.Up;
        Bid(way, speed, distance, dt);
    }

    public void Look(Vector3 point, float dt) => Face(point, dt);
    public void Turn(Vector3 way, float most) => Steer(way, most);

    public bool Airborne { get; private set; }

    public void Leap(Vector3 to, float time, float height, string category = "jump")
    {
        time = MathF.Max(time, 0.1f);
        _gravity = 8f * height / (time * time);
        Launch((Level(to - Position)) / time + Vector3.Up * ((to.Y - Position.Y) / time + 0.5f * _gravity * time), category);
    }

    public void Vault(Vector3 to, float apex, float gravity, string category = "jump")
    {
        _gravity = Gravity * gravity;
        float up = MathF.Sqrt(2f * _gravity * MathF.Max(0.1f, apex - Position.Y)), down = MathF.Sqrt(2f * _gravity * MathF.Max(0.1f, apex - to.Y));
        Launch(Level(to - Position) * (_gravity / (up + down)) + Vector3.Up * up, category);
    }

    private void Launch(Vector3 speed, string category, bool drawn = false)
    {
        if (Rooted) speed = Vector3.Zero;
        _speed = speed;
        _plunges = false;
        _acts = Clips(category);
        _stage = 0;
        _goal = null;
        Airborne = true;
        (_loose, Wall) = (0, null);
        Stance = Stance.Leaping;
        if (!Level(speed).IsZeroApprox()) Forward = (_acts is [{ Backward: true }, ..] ? -1f : 1f) * Level(speed).Normalized();
        if (!drawn) Play(_acts.FirstOrDefault() ?? moves.State("Falling") ?? moves.State("RUN"), false);
    }

    public float Weight { get; set; } = 1f;

    private void Plunge()
    {
        _gravity = Gravity * Weight;
        (_attack, _next, _chain) = (null, null, null);
        Launch(Vector3.Zero, "Falling");
        _plunges = true;
    }

    private bool _plunges;
    public bool Pounces { get; set; }

    private void Soar(float dt)
    {
        bool up = _speed.Y > 0f;
        _speed += Vector3.Down * _gravity * dt;
        Bend(dt);
        const float Wide = 0.4f, Head = 0.9f;
        bool Blocked(Vector3 way) => !way.IsZeroApprox() && world.Obstructed(Position, Position + way + Wide * way.Normalized());
        var step = Level(_speed) * dt;
        if (Blocked(step)) step = !Blocked(step with { Z = 0f }) ? step with { Z = 0f } : !Blocked(step with { X = 0f }) ? step with { X = 0f } : Vector3.Zero;
        Position += step;
        if (_speed.Y > 0f && world.Obstructed(Position, Position + (Head + _speed.Y * dt) * Vector3.Up)) _speed.Y = 0f;
        Position += _speed.Y * dt * Vector3.Up;
        if (Stance == Stance.Leaping && moves.Airy(Move)) Drifts();
        else if (Stance == Stance.Leaping && _acts is { Count: > 1 } acts)
        {
            bool over = Move == null || _clock >= Move.Once;
            int last = acts.Count > 3 ? 2 : acts.Count - 2;
            if (_stage < last && (over || !up && !Pounces)) Play(acts[++_stage], false);
            if (!up && Move is { } fly && fly != acts[^1] && moves.Lands(fly) is { } soon && Until(Stature) <= soon) Play(acts[^1], false);
        }
        if (_speed.Y > 0f || world.Ground(Position) is not { } ground || Position.Y > ground + Stature) return;
        Position = Position with { Y = ground + Stature };
        bool settles = Stance == Stance.Leaping && moves.Airy(Move);
        for (int i = 0; settles && i < 4 && Drifts(); ++i) { }
        _speed = Vector3.Zero;
        Airborne = _plunges = _leapt = false;
        _feet = ground;
        _hop = _settle = Stature - Held;
        world.Tells(this, "LANDED");
        if (Stance != Stance.Leaping) return;
        Stance = Stance.Idle;
        if (settles && Move is { } landing && moves.Settles(landing))
        {
            (_acts, _stage, Stance) = ([landing], 0, Stance.Acting);
            return;
        }
        if (_acts is not { Count: > 1 } all) return;
        bool down = Move == all[^1];
        _acts = [Pounces && Move != null && moves.Rules.Next(Move, Asks) is { } blow && moves.State(blow) is { } fists && fists.Kind == Move.Kind && fists != Move
            ? fists : all[Math.Min(3, all.Count - 1)]];
        _stage = 0;
        Stance = Stance.Acting;
        if (!down) Play(_acts[0], false);
    }

    private bool Drifts()
    {
        if (Move is not { } move || moves.Rules.Next(move, Asks) is not { } next || moves.State(next) is not { } state || state.Kind != move.Kind || state == move) return false;
        Play(state, false);
        return true;
    }

    private void Fall()
    {
        Stance = Stance.Leaping;
        _acts = moves.Kind("jump");
        _stage = Math.Min(2, Math.Max(0, _acts.Count - 2));
        Play(_acts.ElementAtOrDefault(_stage) ?? moves.State("falling_state"), false);
    }

    public void Subdue()
    {
        if (Finished || Stance == Stance.Eaten) return;
        bool lying = !Standing;
        Health.Set(0f);
        Webbed = true;
        if (Falling == null) GiveUp(lying);
        world.Subdued(this);
    }

    public void Put(Vector3 position, Vector3? forward = null)
    {
        Position = position;
        if (forward is { } way && !Level(way).IsZeroApprox()) Forward = Level(way).Normalized();
        _feet = position.Y - Held - _hop;
        if (!_plunges) return;
        _plunges = Airborne = false;
        Calm();
    }

    public Transform3D? Led { get; private set; }
    public float? Still { get; private set; }

    public void Lead(Transform3D frame, Move? move = null, bool loop = false, float? still = null)
    {
        if (Stance != Stance.Led)
        {
            (_chain, _acts, _attack, _next) = (null, null, null, null);
            Airborne = false;
            Stance = Stance.Led;
        }
        if (move != null) Play(move, loop);
        (Led, Still) = (frame, still);
        Position = frame.Origin;
        if (!Level(frame.Basis.Z).IsZeroApprox()) Forward = Level(frame.Basis.Z).Normalized();
        _speed = Vector3.Zero;
    }

    public bool Toils { get; set; }

    public void LetGo()
    {
        Toils = false;
        if (Stance != Stance.Led) return;
        (Led, Still) = (null, null);
        Stance = Stance.Idle;
        if (world.Ground(Position) is { } ground && Position.Y < ground + Stature + 1f) Position = Position with { Y = ground + Held };
        Put(Position);
    }

    public void LetGo(Vector3 hips)
    {
        if (Stance != Stance.Led) return;
        Position = hips;
        LetGo();
        Play(moves.State("Idle_No_Blend") ?? moves.State("idle"), true);
    }

    public void Reset()
    {
        if (Falling != null || Stance is Stance.Eaten or Stance.Hung or Stance.Cuffed or Stance.Led || Health.Gone && Stance is Stance.Reeling or Stance.Out) return;
        (_chain, _acts, _attack, _next) = (null, null, null, null);
        Airborne = _plunges = false;
        Calm();
    }
}
