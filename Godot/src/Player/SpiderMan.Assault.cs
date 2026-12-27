using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private static readonly uint OnFoot = GameAssets.Hash("Idle_Walk_Run"), Landing = GameAssets.Hash("JUMP_LAND"), Crawling = GameAssets.Hash("Crawling"), CombatJump = GameAssets.Hash("Combat_Jump");
    private const uint Drawn = 0x1F0, Steered = 0x20A, Tipped = 0x211;
    private const float BounceReach = 12f, HeldFor = 0.2f, FrameTime = 1f / 30f;
    private const float Another = 3f;
    internal const float Varied = 2f;
    private const float Hasten = 1.5f, Slack = 5f, Swiftest = 4f * Mathf.Pi, GuideSpeed = 3f;
    private const int AirAttacks = 2;
    private const float Foreseen = 0.25f;
    private const float Committed = 1f / 15f;

    private enum Ground { None, Floor, Wall, Air, Web }

    private sealed class Assault(Attack attack, IMark? mark)
    {
        public readonly Attack Attack = attack;
        public IMark? Mark = mark;
        public readonly IMark? First = mark;
        public string State = "";
        public uint Kind, Way;
        public int Count;
        public float Time, Shown, Length, Lands, Age;
        public bool Later, Fresh = true, Missed, Hit;
        public Vector3 Goal, Heading, Perch, Off;
        public Basis Hung;
        public float Strayed = -1f, Rush, Rope;
        public bool Bouncing, Slung, Leapt;
    }

    internal IReadOnlyList<Attack> Repertoire { get; set; } = [];
    internal MoveRules Logic { get; set; } = new();
    internal Func<Attack, float, float, float>? Weighs { get; set; }
    internal IReadOnlyDictionary<string, uint> Ways { get; set; } = new Dictionary<string, uint>();
    internal IReadOnlyDictionary<string, float> Skips { get; set; } = new Dictionary<string, float>();

    private Assault? _assault;
    private (Attack Attack, IMark? Mark)? _next;
    private Ground _ground;
    private uint _taps, _pressed;
    private float _webHeld, _flair;
    private int _airAttacks;

    public string Assaulting => _assault?.State ?? "";
    public string Attacking => _assault?.Attack.Name ?? "";
    public string Following => _next?.Attack.Name ?? "";
    private protected bool Engaged => _assault?.Mark != null;
    public float Flair => _flair;
    private protected Vector3 Middle => GlobalPosition + RootOffset;
    private float Level => City?.CombatLevel ?? 4f;

    private Ground Standing => Line != WebLine.None ? Ground.Web : Wall != Vector3.Zero ? Ground.Wall : IsOnFloor() ? Ground.Floor : Ground.Air;

    private (string State, uint Then) _done;
    private uint Doing()
    {
        if (_assault is { } move) return move.Kind;
        uint kind = Motion.Selected == _done.State ? _done.Then : Kinds.GetValueOrDefault(Motion.Selected);
        return (kind == OnFoot || kind == Landing) && Standing == Ground.Air ? Kinds.GetValueOrDefault("JumpToFly") : kind;
    }

    protected void Tap(uint button) => _taps |= button;

    private void ReadButtons(float dt)
    {
        _webHeld = WebHeld ? _webHeld + dt : 0f;
        _pressed = _taps;
        _taps = 0;
        if (Controls.ThrowWeb && Tuning.Flag("loco_allow_web_splat", true)) _pressed |= Trigger;
        if (_webHeld >= HeldFor && Tuning.Flag("loco_allow_web_tie", true)) _pressed |= MoveTree.HoldWeb;
        if (Controls.Pending) _pressed |= MoveTree.Leap;
        _pressed |= Kept;
        if ((_pressed & (MoveTree.Punch | MoveTree.Kick)) != 0 && _airAttacks is > 0 and < AirAttacks) _pressed |= MoveTree.Again;
    }

    protected virtual bool WebHeld => Controls.Shot != 0;
    private protected virtual uint Trigger => MoveTree.Web;
    private protected virtual uint Kept => 0u;

    internal void Desist()
    {
        EndAssault();
        _next = null;
        _taps = _pressed = 0;
    }

    private void Plan(Vector3 direction)
    {
        if (_next != null || _pressed == 0 || _airAttacks >= AirAttacks || Repertoire.Count == 0 || City?.Life is not { } life) return;
        if ((Motion.Flags.GetValueOrDefault(Motion.Selected) & 3) != 0) return;
        bool target, aware = false;
        IMark? mark;
        if (_assault is { Attack.Keeps: true } held)
        {
            mark = held.Mark;
            target = mark != null && Here(mark);
        }
        else
        {
            var way = direction.IsZeroApprox() ? Facing.Slide(Up).Normalized() : direction.Normalized();
            if (Standing == Ground.Air) way = (direction.IsZeroApprox() ? 0.5f * way : way) - Up;
            (mark, int zone) = Seeks(life, way.IsZeroApprox() ? Vector3.Forward.Rotated(Up, Yaw) : way, WebHeld || (_pressed & MoveTree.Web) != 0);
            (aware, target) = (mark != null, zone <= Traffic.CityLife.Targeted);
        }
        bool wall = aware && (_pressed & (MoveTree.Punch | MoveTree.Kick)) != 0 && FindWall(direction, mark!.Place) != null;
        float since = _assault is { Lands: < float.PositiveInfinity } on ? on.Time - on.Lands : -100f;
        var now = new Moment(_pressed | MoveTree.Push(direction, Facing), Doing(), since, target ? mark!.Place - Middle : direction, target, aware, wall, Level);
        if (MoveTree.Pick(Repertoire, now, Random.Shared) is not { } attack || attack.Grips && !(target && Eats(mark!))) return;
        if (!target && attack.Cue.Wants != MoveTree.Anybody) mark = null;
        _next = (attack, mark);
        if (_assault is not { } before || before.Attack.Cue.Wants == MoveTree.Nobody || attack.Cue.Wants == MoveTree.Nobody || attack.With == 1) return;
        if (mark != before.Mark) _flair += Another;
        if (attack.Cue.Button != before.Attack.Cue.Button) _flair += Varied;
    }

    private protected virtual (IMark? Mark, int Zone) Seeks(Traffic.CityLife life, Vector3 way, bool web) => life.Seek(Middle, way, web);
    private protected virtual bool Eats(IMark mark) => false;
    private protected virtual bool Holds(IMark mark) => false;
    private bool Here(IMark mark) => mark.Around || Holds(mark);

    internal Action<string>? Told;
    private protected virtual void Starts(Attack attack)
    {
        if (attack.Script == "web_tie") Told?.Invoke("SPIDEY_SHOT_WEB");
    }
    private protected virtual void Runs(Attack attack, float before, float now, bool landed) { }
    private protected virtual void Ends(Attack attack) { }
    private protected virtual bool Takes(Attack attack, IMark mark, float amount) => false;

    protected virtual bool Lunges => false;
    private const float Settles = 0.15f;
    private protected virtual bool Hurries(Attack next) => false;

    protected virtual bool StrikesAtNobody => false;

    private Hit? FindWall(Vector3 push, Vector3 enemy)
    {
        if (push.IsZeroApprox()) return null;
        Vector3 way = push.Normalized(), aside = way.Cross(Up) * Radius;
        ReadOnlySpan<(Vector3 From, Vector3 To)> tries = [(default, default), (Up * 0.5f * Radius, Up * 0.5f * Radius), (Up * -0.125f * Radius, Up * -0.125f * Radius), (default, aside), (default, -aside)];
        foreach (var (from, to) in tries)
        {
            if (Ray(Middle + from, Middle + way * BounceReach + to, Swing.AnchorMask) is not { } hit || MathF.Abs(hit.Normal.Y) > 0.3f) continue;
            if (Ray(enemy, hit.Position - hit.Normal * 0.02f, Swing.AnchorMask) is not { } seen || seen.Collider != hit.Collider || seen.Normal.Dot(hit.Normal) <= 0.75f) continue;
            if (seen.Position.DistanceSquaredTo(hit.Position) < 0.04f) return hit;
        }
        return null;
    }

    private float Asks(Assault move, uint what) => what switch
    {
        MoveRules.Plight => move.Hit ? 2f : move.Missed ? 1f : 0f,
        MoveRules.Since or MoveRules.Moment => move.Time,
        MoveRules.Share => move.Length > 0f ? move.Time / move.Length : 1f,
        MoveRules.Left => 30f * (move.Length - move.Time),
        MoveRules.Off => move.Goal.DistanceTo(Middle),
        MoveRules.Climbs => Wall == Vector3.Zero ? 0f : Facing.Y,
        MoveRules.Leans => Wall == Vector3.Zero ? 0f : Facing.Cross(Wall).Y,
        MoveRules.Fists => move.Mark != null ? 1f : 0f,
        _ => 0f
    };

    private protected bool Begin(Attack attack, IMark? mark, Vector3 direction, string? from = null)
    {
        _next = null;
        if (attack.Cue.Wants is not (MoveTree.Nobody or MoveTree.Anyhow) && mark is not { Alive: true }) return false;
        var move = new Assault(attack, mark) { Goal = Middle, Heading = direction.IsZeroApprox() ? Vector3.Zero : direction.Normalized() };
        if (attack.Style == Style.Bounce)
        {
            if (FindWall(direction, mark!.Place) is not { } wall) return false;
            (move.Bouncing, move.Perch, move.Off) = (true, wall.Position, wall.Normal);
        }
        else if (attack.Approach == Approach.Pole)
        {
            if (mark == null || City?.Life?.Pole(Middle, Velocity) is not { } arm) return false;
            (move.Slung, move.Perch, move.Rope) = (true, arm, Middle.DistanceTo(mark.Place));
        }
        Aim(move, direction, 0f);
        string now = from ?? _assault?.State ?? Motion.Selected;
        uint kind = Kinds.GetValueOrDefault(now);
        string? state = Logic.Asked(GameAssets.Hash(now), kind, attack.Category, what => Asks(move, what)) ?? Logic.First(attack.Category, what => Asks(move, what));
        if (state == null || !Motion.Has(state)) state = Kinds.FirstOrDefault(k => k.Value == attack.Category && Motion.Has(k.Key)).Key;
        if (state == null) return false;

        bool free = _assault == null;
        if (free)
        {
            (_drift, _treads, _lift) = (IsOnFloor() ? Vector3.Zero : Velocity, IsOnFloor(), 0f);
            _held = Motion.Path(Motion.Selected)?.Floor(Motion.Position) ?? Hips;
            if (_ground == Ground.Air) _airAttacks++;
        }
        if (Wall != Vector3.Zero)
        {
            (move.Leapt, move.Hung, _drift, _treads) = (true, GameSpace.ToGodot(new Transform3D(Visual.Basis.Orthonormalized(), Vector3.Zero)).Basis, Vector3.Zero, false);
            Righted();
            if (Wall.Slide(Up) is var off && off.LengthSquared() > 0.01f) Facing = off.Normalized();
            LeaveWall();
            WallCooldown = 0.38f;
        }
        else if (_assault is { Leapt: true }) move.Leapt = !IsOnFloor();
        if (Line != WebLine.None) Release();
        move.Count = Combat.Blow.Next();
        _done = default;
        if (_assault is { } last) Ends(last.Attack);
        _assault = move;
        Starts(attack);
        _limbs.Clear();
        City?.BeginPropAttack();
        JumpBuffer = 0f;
        Enter(move, state);
        Charges(move);
        return true;
    }

    private void Enter(Assault move, string state)
    {
        (move.State, move.Kind, move.Way) = (state, Kinds.GetValueOrDefault(state), Ways.GetValueOrDefault(state));
        (move.Time, move.Shown, move.Length) = (Skips.GetValueOrDefault(state), 0f, Motion.Duration(state));
        move.Lands = First("attack_times") ?? First("action_times") ?? float.PositiveInfinity;
        if (move.Fresh) move.Later = Motion.Signals(state).Any(s => s.Is("FX_SMALL") && s.Time >= move.Time);
        (move.Fresh, move.Hit) = (false, false);
        (_heldFrom, _heldFor) = (_held, Motion.BlendTime(state));
        PlayOnce(state);
        ActionTime = float.PositiveInfinity;

        float? First(string kind)
        {
            foreach (float time in Motion.Times(state, kind))
                if (time >= move.Time) return time;
            return null;
        }
    }

    private void Aim(Assault move, Vector3 direction, float dt)
    {
        var attack = move.Attack;
        if (attack.Approach == Approach.Steer)
        {
            var way = move.Heading + direction * (GuideSpeed * dt);
            if (!way.IsZeroApprox()) move.Heading = way.Normalized();
            return;
        }
        if (move.Bouncing)
        {
            (move.Goal, move.Heading) = (move.Perch, move.Off);
            return;
        }
        if (move.Slung)
        {
            (move.Goal, move.Heading) = (move.Perch, (move.Perch - Middle).Slide(Up).Normalized());
            return;
        }
        if (move.Missed || move.Mark is not { Around: true } mark || attack.Approach == Approach.None) return;
        var gap = (mark.Place - Middle).Slide(Up);
        gap = gap.LengthSquared() > 1e-6f ? gap.Normalized() : mark.Ahead;
        move.Heading = gap;
        if (attack.Approach is not (Approach.Step or Approach.Leap or Approach.Bounce)) return;
        var goal = mark.Place - gap * attack.Apart;
        goal.Y = attack.Approach == Approach.Step ? Middle.Y : mark.Place.Y - MathF.Sign(mark.Place.Y - Middle.Y) * attack.Rise;
        move.Strayed = move.Strayed < 0f ? 0.0001f : move.Strayed + goal.DistanceTo(move.Goal);
        move.Goal = goal;
    }

    private bool Within(Assault move)
    {
        if (move.Bouncing || move.Slung || move.Mark is not { } mark || move.Attack.Approach is not (Approach.Step or Approach.Leap or Approach.Bounce)) return true;
        var gap = Middle - mark.Place;
        return MathF.Abs(gap.Slide(Up).Length() - move.Attack.Apart) < move.Attack.Slack && MathF.Abs(gap.Y - move.Attack.Rise) < move.Attack.Slack;
    }

    private bool AssaultStep(Vector3 direction, float dt)
    {
        if (Stricken || Down || RaceLocked || Mounted || Occupied)
        {
            if (_assault != null) EndAssault();
            (_next, _ground) = (null, Standing);
            return false;
        }
        if (_assault == null && (_pressed & MoveTree.Grab) != 0 && Standing == Ground.Floor && Prefers(direction)) _pressed &= ~MoveTree.Grab;
        Plan(direction);
        if (_assault == null)
        {
            if (Standing is var ground && ground != _ground) (_ground, _next) = (ground, null);
            if (ground != Ground.Air) _airAttacks = 0;
            if (_next is not var (attack, mark) || ground is Ground.Web || ground != Ground.Floor && (Leaping || mark == null && !StrikesAtNobody)) return false;
            if (!Begin(attack, mark, direction)) return false;
        }
        Advance(_assault!, direction, dt);
        return true;
    }

    protected virtual bool Occupied => false;

    protected virtual bool Prefers(Vector3 direction) =>
        !direction.IsZeroApprox() && Allows("crawl") && Ahead(out _) != null;

    private void Advance(Assault move, Vector3 direction, float dt)
    {
        float before = move.Time, lands = MathF.Min(move.Lands, move.Length);
        move.Time += dt;
        move.Age += dt;
        JumpBuffer = 0f;
        Controls.Zip = Controls.Pending = Controls.ThrowWeb = false;
        Aim(move, direction, dt);
        float soon = move.Lands - move.Time - dt;
        if (move.Strayed >= move.Attack.Slack && soon > 3f * dt) move.Missed = true;
        Vector3 step;
        Basis? tilt = null;
        if (move.Way == Tipped && Motion.Path(move.State) is { } path)
        {
            var (from, to) = (path.Frame(before), path.Frame(move.Time));
            var back = move.Hung * from.Basis.Inverse();
            step = GameSpace.ToGodot(back * (to.Origin - from.Origin));
            move.Hung = (back * to.Basis).Orthonormalized();
            float share = move.Length > 0f ? move.Time / move.Length : 1f;
            if (share > 0.75f && move.Hung.Y.Lerp(Up, share).Slide(move.Hung.Z) is var up && !up.IsZeroApprox())
            {
                up = up.Normalized();
                var right = up.Cross(move.Hung.Z);
                move.Hung = new Basis(right.Dot(move.Hung.X) < 0f ? -right : right, up, move.Hung.Z);
            }
            tilt = GameSpace.ToGodot(new Transform3D(move.Hung, Vector3.Zero)).Basis.Orthonormalized();
        }
        else if (move.Way == Drawn && before < lands && !(Lunges && move.First == null))
        {
            float left = lands - before, share = left > dt ? dt / left : 1f;
            step = move.Goal - Middle;
            if (move.Rush == 0f) move.Rush = Hasten * step.Length() / MathF.Max(left, dt) + Slack;
            step = (step * share).LimitLength(move.Rush * dt);
            Turn(move.Heading, share, Swiftest * dt);
        }
        else
        {
            if (move.Way == Steered && !move.Heading.IsZeroApprox() && !Facing.Slide(Up).IsZeroApprox())
                Facing = Turn(Facing.Slide(Up).Normalized(), move.Heading, Up, dt, TurnGain, TurnDeadzone);
            step = Carry(move.State, before, move.Time);
        }
        Tread(move, step, dt);
        var stance = Basis.LookingAt(Facing.Slide(Up).Normalized(), Up);
        Visual.Transform = new Transform3D(tilt ?? (move.Way == Drawn && before < lands || Lunges && before < Settles ? Visual.Basis.Orthonormalized().Slerp(stance, 1f - MathF.Exp(-20f * dt)).Orthonormalized() : stance), RootOffset);
        Motion.Step(move.State, move.Time - move.Shown, 1f, 0f, true);
        move.Shown = move.Time;
        if (Threatens(move) && move.Mark is { } mark && !move.Missed && soon is > 0f and < Foreseen &&
            (soon <= Committed && !Within(move) || mark.Expects(Blow(move, mark, 0f), soon))) Lose(mark);
        bool landed = Signals(move, before);
        FireSignals();
        move.Hit |= landed;
        if (_assault == move) Runs(move.Attack, move.Age - dt, move.Age, landed);
        if (_assault == move) Follow(move, direction, dt);
    }

    private protected virtual float Ties => 1f;
    private static bool Threatens(Assault move) => move.Attack.Cue.Wants != MoveTree.Nobody && !move.Bouncing && !move.Slung && move.Attack.Harms;

    private Blow Blow(Assault move, IMark mark, float amount)
    {
        var attack = move.Attack;
        var way = mark.Place - Middle;
        var level = way.Slide(Up);
        Vector3? spot = attack.Approach == Approach.Reel && !level.IsZeroApprox() ? Middle + level.Normalized() * attack.Apart : null;
        return new Blow(amount, attack.With == 1 ? Harm.Web : Harm.Directed, way, attack.Reaction, attack.Dodge, attack.Radius, true, attack, spot)
            { Count = move.Count, Binds = Tuning.Flag("always_apply_subdue") ? Ties : 0f };
    }

    private void Lose(IMark mark)
    {
        if (_assault?.Mark == mark) (_assault.Mark, _assault.Missed) = (null, true);
        if (_next?.Mark == mark) _next = (_next.Value.Attack, null);
        _flair = 0f;
    }

    private void Turn(Vector3 way, float share, float most)
    {
        way = way.Slide(Up);
        var from = Facing.Slide(Up).Normalized();
        if (way.LengthSquared() < 1e-4f || from.IsZeroApprox()) return;
        Facing = from.Rotated(Up, Math.Clamp(from.SignedAngleTo(way.Normalized(), Up) * share, -most, most)).Normalized();
    }

    internal Vector3 Carry(string state, float from, float to)
    {
        if (to <= from || Motion.Path(state) is not { } path) return Vector3.Zero;
        var (step, turn) = path.Between(from, to);
        var ahead = Facing.Slide(Up).Normalized();
        if (turn != 0f) Facing = ahead.Rotated(Up, -turn).Normalized();
        return ahead * step.Z + ahead.Cross(Up) * step.X + Up * step.Y;
    }

    private float _held, _heldFrom, _heldFor, _lift;
    private bool _treads;
    private Vector3 _drift;
    private const float Rising = 0.05f, Clear = 0.1f, Near = 0.2f, Loose = 1f, Springs = 1.2f, Deep = 30f;

    private void Tread(Assault move, Vector3 step, float dt)
    {
        float floor = Motion.Path(move.State)?.Floor(move.Time) ?? Hips, lifted = _lift;
        _held = move.Time < _heldFor ? Mathf.Lerp(_heldFrom, floor, move.Time / _heldFor) : floor;
        _lift = _held - Hips;
        if (!_treads && !move.Leapt)
        {
            float pull = 9.8f * (Air.GravityScale > 0f ? Air.GravityScale : Tuning.Get("physics_gravity_normal", 3.75f)) * dt;
            step += (_drift - Up * (0.5f * pull)) * dt;
            _drift -= Up * pull;
        }
        uint solid = CollisionMask;
        if (move.Slung && (Middle.Y > move.Perch.Y - 2f || move.Time < move.Lands)) CollisionMask &= Swing.AnchorMask;
        var goal = GlobalPosition + step;
        bool found = false;
        if (!move.Leapt)
        {
            var under = Ray(goal with { Y = MathF.Max(goal.Y, GlobalPosition.Y) + RootOffset.Y + Clear }, goal + Vector3.Down * Deep);
            float reach = _drift.Y > Rising ? Clear : _treads ? Loose : Near;
            found = under is { } ground && ground.Normal.Y > 0.5f && goal.Y - _lift - ground.Position.Y < reach;
            if (found) goal.Y = under!.Value.Position.Y + _lift;
        }
        if (found && _treads && _lift < 0.03f && lifted < 0.03f)
        {
            Velocity = step.Slide(Up) / dt - Up * 0.7f;
            StepUp(dt);
        }
        else Velocity = (goal - GlobalPosition) / dt;
        MoveAndSlide();
        CollisionMask = solid;
        _treads = found && _drift.Y <= Springs;
        if (_treads) _drift = Vector3.Zero;
        else if (IsOnFloor() && _drift.Y < 0f) _drift = Vector3.Zero;
        _peak = GlobalPosition.Y;
        _left = GlobalPosition;
    }

    private void Follow(Assault move, Vector3 direction, float dt)
    {
        string? to = Logic.Next(GameAssets.Hash(move.State), move.Kind, what => Asks(move, what));
        if (to != null && Motion.Has(to) && Kinds.GetValueOrDefault(to) == move.Attack.Category)
        {
            (move.Bouncing, move.Rush) = (false, 0f);
            Enter(move, to);
            return;
        }
        bool timed = move.Attack.Style == Style.Timed;
        if (timed && move.Time >= move.Length && Motion.Loops(move.State)) (move.Time, move.Shown) = (move.Time - move.Length, move.Shown - move.Length);
        bool over = to != null || timed && move.Age > move.Attack.Damage || move.Time >= move.Length + FrameTime;
        if (!over && _next is var (then, whom) && (Beats(move, dt) || Hurries(then)))
        {
            if (then.Cue.Wants is MoveTree.Nobody or MoveTree.Anyhow || whom is { Alive: true }) over = true;
            else _next = null;
        }
        if (!over || _next is var (attack, mark) && Begin(attack, mark, direction, to)) return;
        LeaveAssault(move, to ?? "", direction);
    }

    private bool Beats(Assault move, float dt)
    {
        foreach (float beat in Motion.Times(move.State, "chain_times"))
            if (beat > move.Time - dt && beat < move.Time + dt) return true;
        return false;
    }

    private void LeaveAssault(Assault move, string to, Vector3 direction)
    {
        uint kind = Kinds.GetValueOrDefault(to), was = move.Attack.Category;
        if (move.Leapt) ApplyFloorSnap();
        bool lands = move.Leapt && IsOnFloor(), stands = lands || _treads && _lift < Loose;
        EndAssault();
        _done = (move.State, stands ? OnFoot : Kinds.GetValueOrDefault("JumpToFly"));
        _ground = stands ? Ground.Floor : Ground.Air;
        Velocity = stands ? Vector3.Zero : _drift;
        if (lands) Land(0f, direction.IsZeroApprox() ? Vector2.Zero : Vector2.Up);
        if (stands) return;
        Coyote = 0f;
        if (Springboard(kind, was, direction)) return;
        Air.Begin();
        PlayOnce("JumpToFly");
    }

    protected virtual bool Springboard(uint kind, uint was, Vector3 direction)
    {
        if (kind != CombatJump && was != CombatJump) return false;
        Velocity = Vector3.Zero;
        GroundJump(direction);
        PlayOnce("JumpToFly");
        return true;
    }

    private void EndAssault()
    {
        _flair = 0f;
        if (_assault is not { } move) return;
        _assault = null;
        Ends(move.Attack);
        _limbs.Clear();
        if (Action == move.State) ActionTime = 0f;
        _peak = GlobalPosition.Y;
    }
}
