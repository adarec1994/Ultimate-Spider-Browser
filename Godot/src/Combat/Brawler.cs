using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal enum Stance { Idle, Closing, Aiming, Striking, Blocking, Reeling, Thrown, Out, Rising, Arresting, Cuffed, Thanking, Eaten, Hung, Acting, Leaping, Led }

internal readonly record struct Foe(Vector3 Position, bool Standing, Vector3 Forward = default, Vector3 Speed = default, bool Clings = false, bool Aloft = false,
    bool Reeling = false)
{
    public bool Played { get; init; }
    public Attack? Blow { get; init; }
    public bool Limp { get; init; }
    public bool Swings { get; init; }
    public float Unhurt { get; init; } = float.MaxValue;
    public float Points { get; init; }
    public float Stature { get; init; } = 0.9f;
}

internal interface ILoad
{
    object Thing { get; }
    bool Usable { get; }
    bool Here { get; }
    bool Is(object thing);
    Transform3D Pose { get; }
    Vector3 Half { get; }
    Vector3 Middle { get; }
    float Apart { get; }
    void Claim();
    void Carry(Transform3D pose);
    void Throw(Vector3 speed, Vector3 spin, float gravity, Brawler? by);
    void Drop();
    void Lose();
}

internal interface IBrawlWorld
{
    Random Random { get; }
    Vector3? Hero { get; }
    (Vector3 Eye, Vector3 Look) Camera { get; }
    float? Ground(Vector3 position, float reach = 10f);
    bool Solid { get; }
    bool Obstructed(Vector3 from, Vector3 to);
    (Vector3 Point, Vector3 Normal)? Barred(Brawler who, Vector3 from, Vector3 to);
    (Vector3 Point, Vector3 Normal)? Meets(Vector3 from, Vector3 to);
    Foe? FoeOf(Brawler who);
    Regard? Looks(Brawler who, bool round);
    (Brawler? Holder, float Far)[] Ring { get; }
    bool MayAttack(Brawler who);
    bool HasTurn(Brawler who);
    void Begins(Brawler who);
    void Yields(Brawler who);
    bool Threatens(Brawler who, Attack attack, float soon);
    bool Allowed(Vector3 place);
    bool Strikes(Brawler who, Attack attack, HashSet<object> touched);
    bool Fires(Brawler who, Attack attack);
    bool Sweeps(Brawler who, Attack attack, Dictionary<string, Vector3?> limbs, HashSet<object> touched);
    Foe? Culprit(Brawler who);
    bool Arrests(Brawler who);
    void Subdued(Brawler who);
    void Dropped(Brawler who);
    void Says(Brawler who, string cue, Cuts cuts = Cuts.In, int rank = Tongue.Low);
    void Cries(Brawler who, string group, Cuts cuts, int rank);
    void Daunts(Brawler who, Fright what, float share);
    Foe? Runaway(Brawler who, float within);
    bool MayScold(Brawler who);
    void Scolds(Brawler who);
    IEnumerable<INook> Nooks { get; }
    Foe? Sees(Brawler other);
    void Sounds(Brawler who, string group);
    Vector3 Crowding(Brawler who);
    void Tells(Brawler who, string signal);
    void Jolts();
    void Stomps(Brawler who, string limb);
    void Trails(Brawler who, string limb);
    void Calls(Brawler who, string function, params object[] with);
    void Holds(Brawler who, bool held);
    void Acts(Brawler who, Attack attack, float time, float dt, float lands = 0f);
    bool Harms(Brawler who, in Blow blow);
    ILoad? Load(Brawler who, Vector3? target);
    void Hurls(Brawler who, string thing, Vector3 speed, float gravity, float stray);
    Vector3? InWay(Brawler who, Vector3 goal);
    (Transform3D Pose, Aabb Box)? Stands(string thing);
    void Scatter(Brawler who, float radius, float speed, float damage);
    Transform3D? Bone(Brawler who, string name);
    Vector3[]? Route(Vector3 from, Vector3 to);
    bool Straight(Vector3 from, Vector3 to);
    void Near(Brawler who, Vector3 centre, float radius, List<Hurdle> into);
    Vector3? Stroll(Brawler who);
    IChore? Chore(Brawler who, string thing);
    Foe? Known(Brawler who, string name);
    void Pursues(Brawler who, string name);
    bool Hungers(Brawler who, float reach);
    Vector3? Stalks(Brawler who);
    (Transform3D Pose, float Points)? Thing(Brawler who, string name);
    bool Boxes(Brawler who, string name, Vector3 at);
    void Heaves(ILoad load, bool flies);
    (int Count, ILoad? Load, bool Flies) Heaved { get; }
}

internal readonly record struct Named(string Name);
internal readonly record struct Stuff(string Name);

internal interface IChore
{
    Vector3 Place { get; }
    bool Ready { get; }
    void Begin();
    bool? Result { get; }
}

internal sealed partial class Brawler(IBrawlWorld world, MoveSet moves)
{
    private const float Engage = 1.75f, Sight = 40f, Patience = 5f, PistolFar = 16f, TurnRate = 9f;
    private const float Hailing = 5f, Pause = 0.7f;
    internal const float ArrestGap = 1.456f;
    private const float Ledge = 1.5f, Cliff = 5f;
    public MoveSet Moves => moves;
    public Health Health { get; } = new(moves.Health.Points);
    public Stance Stance { get; private set; }
    public Vector3 Position { get; set; }
    public Vector3 Forward { get; set; } = new(0, 0, 1);
    public Move? Move { get; private set; }
    public int Serial { get; private set; }
    public bool Loops { get; private set; }
    public bool Webbed { get; private set; }
    public bool Arrested => _watched > 0f || Stance == Stance.Cuffed;
    public bool Finished => Done || Stance == Stance.Cuffed && Loops || Stance == Stance.Hung;
    public bool Done => Beaten && (Webbed || Health.Bound);
    public bool Grateful { get; set; }
    public bool Armed { get; } = moves.Has("Shoot");
    public bool Standing => Stance is not (Stance.Thrown or Stance.Out or Stance.Eaten or Stance.Cuffed or Stance.Hung);
    public Fall? Falling { get; private set; }
    public Ragdoll? Doll { get; private set; }
    public Vector3? Perch { get; private set; }
    public bool Beaten => Health.Gone;
    public float Slept => Stance == Stance.Out ? Math.Clamp(_time / SleepTime, 0f, 1f) : 0f;
    private const float Cuffed = 15f;
    private float SleepTime => Arrested ? MathF.Max(8f, 4f * moves.OutFor) : moves.OutFor < 0f ? float.MaxValue : moves.OutFor;

    internal float Fierce => Coop.On && Teams.Hostile(Team, "SPIDERMAN") ? Coop.Harder : 1f;
    private float _clock, _time, _rest, _patience, _watched, _battered, _guard, _haul, _rope;
    private Attack? _attack;
    public Vector3 AimsAt { get; private set; } = Vector3.Back;
    private Move? _next;
    private Vector3 _hauled, _blown, _flung;
    private bool _revived;
    private Vector3 _spot;
    private float _strayed, _rush;
    private bool _evaded;
    public Course Course { get; private set; } = new();
    public bool Clasps { get; private set; }
    private float Rest => moves.Habits.Find(h => h.Attack == _attack)?.Pause ?? moves.Recovery;

    private static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);

    private bool _warned;

    public void Mirror(Stance stance, Vector3 position, Vector3 forward, bool loops, bool webbed, bool tied, bool asleep, bool warns, float points, float most)
    {
        (Stance, Position, Forward, Loops, Webbed, Asleep, _warned) = (stance, position, forward, loops, webbed, asleep, warns);
        Health.Mirror(points, most, tied);
    }

    public void Place(Vector3 position, Vector3 forward)
    {
        Position = position;
        Course = new Course();
        (_feet, _hop) = (position.Y - Stature, 0f);
        if (!Level(forward).IsZeroApprox()) Forward = Level(forward).Normalized();
        Health.Refill(moves.Health);
        Webbed = Grateful = false;
        (_chain, _acts, Airborne, _leapt) = (null, null, false, false);
        (Falling, Doll, Perch, _slump) = (null, null, null, null);
        _watched = _battered = _guard = _haul = _fallen = 0f;
        (_from, _doomed) = (position.Y, false);
        _rest = 0.5f + world.Random.NextSingle();
        Calm();
    }

    private void Play(Move? move, bool loop)
    {
        if (move == null) return;
        if (loop && Loops && Move == move) return;
        (Move, Loops, Twist, _slump) = (move, loop, 1f, null);
        _clock = _spent = _sinks = 0f;
        Serial++;
        _hop = Position.Y - _feet - Held;
        _settle = _hop;
    }

    public float Twist { get; set; } = 1f;

    private float Held => Move?.Path?.Floor(_clock) ?? Stature;
    private float _feet, _hop, _settle;
    private const float Depth = 1.5f;

    private void Calm()
    {
        _next = null;
        if (Airborne)
        {
            Fall();
            return;
        }
        Stance = Stance.Idle;
        if (Flies && !_down && moves.Flights.Count > 0) Float();
        else Play(moves.State(Armed || Peaceful ? "idle" : "combat_idle") ?? moves.State("idle"), true);
        Mind?.Again();
    }

    private void Face(Vector3 point, float dt)
    {
        var way = Level(point - Position);
        if (way.LengthSquared() < 1e-4f) return;
        Forward = Turned(Forward, way, MathF.Min(1f, TurnRate * dt));
    }

    internal static Vector3 Turned(Vector3 from, Vector3 to, float share) =>
        from.Rotated(Vector3.Up, share * MathF.Atan2(from.Z * to.X - from.X * to.Z, from.X * to.X + from.Z * to.Z)).Normalized();

    private bool Shift(Vector3 step, bool walks = false)
    {
        const float Room = 0.35f, Hips = 0.3f;
        if (step.LengthSquared() < 1e-8f) return true;
        var way = Level(step).Normalized();
        var from = Position;
        if (!walks && Stance is Stance.Striking or Stance.Acting && world.Bone(this, "BIP01 PELVIS")?.Origin.Y is { } hips) from.Y = MathF.Max(from.Y, hips - Hips);
        (Vector3 Point, Vector3 Normal)? Wall() => walks ? world.Barred(this, from, from + step + way * Room) : world.Meets(from, from + step + way * Room);
        if (Wall() is var (_, normal))
        {
            var off = Level(normal).Normalized();
            step -= off * MathF.Min(0f, step.Dot(off));
            way = Level(step).Normalized();
            if (step.LengthSquared() < 1e-8f || Wall() != null) return false;
        }
        if (Careful && Drops(Position + step + way * Room)) return true;
        _balked = 0;
        Position += step;
        return true;
    }

    private bool Drops(Vector3 place)
    {
        const int Moment = 60;
        if (Airborne || _hop >= 0.5f) return false;
        float drop = _feet - (world.Ground(place) ?? float.MinValue);
        return drop > Ledge && world.Ground(Position) > _feet - Ledge && (drop > Cliff || ++_balked < Moment);
    }

    private int _balked;

    private bool Guards(Attack? attack)
    {
        if (attack == null || !Standing || Health.Gone) return false;
        if (moves.Blocks(attack)) return true;
        if (attack.Style == Style.Heavy) _guard = 0f;
        return _guard > 0f && attack.Style == Style.Blow;
    }

    public void Brace(Attack attack, Vector3 way)
    {
        if ((moves.Kind(attack.Dodge).FirstOrDefault() ?? moves.Kind("Dodge").FirstOrDefault()) is not { } block) return;
        if (Stance == Stance.Blocking && _clock < 0.5f * block.Length) return;
        if (!Level(way).IsZeroApprox()) Forward = -Level(way).Normalized();
        Mind?.Interrupt();
        Stance = Stance.Blocking;
        _attack = null;
        _next = null;
        Play(block, false);
    }

    private void Batter()
    {
        if (_guard > 0f || moves.Guard.Hold <= 0f) return;
        _battered = MathF.Max(0f, _battered) + moves.Guard.Step;
        if (_battered < moves.Guard.Limit) return;
        (_guard, _battered) = (moves.Guard.Hold, 0f);
    }

    private int _seen, _felt;
    private const float Notices = 1f / 6f, GivesWay = 1f / 15f;

    private bool Untouchable => Stance is Stance.Eaten or Stance.Hung || Stance == Stance.Led && !Toils || Asleep;

    public bool Expects(in Blow blow, float soon)
    {
        if (soon > Notices || Untouchable) return false;
        bool close = soon <= GivesWay;
        _seen = blow.Count;
        var verdict = Mind?.Judge(blow, close ? Mind.Timing.Close : Mind.Timing.Early) ?? Mind.Verdict.Lands;
        if ((verdict & Mind.Verdict.Floors) != 0)
        {
            _felt = blow.Count;
            Give(blow, "", Mind!.Falls);
        }
        if ((verdict & (Mind.Verdict.Lost | Mind.Verdict.Refused)) != 0) return true;
        if (Guards(blow.By))
        {
            Brace(blow.By!, blow.Way);
            return true;
        }
        if (!close || _felt == blow.Count) return false;
        _felt = blow.Count;
        Give(blow, blow.By?.Name ?? "");
        return false;
    }

    private bool _laced;
    public bool Laced => _laced && Stance == Stance.Reeling;
    private const float Wrapped = 0.75f;

    public bool Suffer(in Blow blow, string attack = "")
    {
        bool web = blow.Kind == Harm.Web;
        if (Untouchable || web && Done) return false;
        bool seen = blow.Count != 0 && _seen == blow.Count, felt = blow.Count != 0 && _felt == blow.Count;
        if (Health.Invulnerable) return false;
        var verdict = seen ? Mind.Verdict.Lands : Mind?.Judge(blow, Mind.Timing.Struck) ?? Mind.Verdict.Lands;
        if ((verdict & Mind.Verdict.Refused) != 0) return false;
        if (!seen && Guards(blow.By))
        {
            Brace(blow.By!, blow.Way);
            return false;
        }
        if (blow.By is { Style: Style.Blow }) Batter();
        bool lived = !Health.Gone;
        float had = Health.Points + Health.Armour;
        if (!web && blow.Amount > 0f && Health.Take(blow) <= 0f && !Health.Gone) return false;
        bool done = Done;
        Health.Bind(web ? blow.Amount : blow.Binds);
        if (!web && blow.Amount > 0f)
        {
            Mind?.Feel(had > 0.001f ? MathF.Min(1f, Health.LastBlow / had) : 0f);
            world.Tells(this, "DAMAGED");
            if (Health.Gone && lived) world.Tells(this, "DESTROYED");
        }
        if (Stance == Stance.Out && Done && !done)
        {
            Webbed |= web;
            Fail(true);
            return true;
        }
        if ((verdict & Mind.Verdict.Floors) != 0) Give(blow, attack, Mind!.Falls);
        else if (!felt && ((verdict & Mind.Verdict.Lost) == 0 || Health.Gone)) Give(blow, attack);
        else if (Health.Gone && lived && Standing && Stance != Stance.Reeling) Fail(false);
        if (Stance == Stance.Reeling && Health.Tied > Wrapped) Webbed = true;
        return true;
    }

    private void Give(in Blow blow, string attack, string falls = "")
    {
        if ((Steady || Aloof || Stance == Stance.Led) && !Health.Gone || Mind is { Reacts: false }) return;
        if (Stance == Stance.Led) LetGo();
        string reaction = falls != "" ? falls : blow.Reaction == "" ? "Wounded_Upper" : blow.Reaction;
        if (!Health.Gone && (moves.Unfelt.Contains(GameAssets.Hash(reaction)) || falls == "" && Mind is { Flinches: false })) return;
        Mind?.Reels();
        var into = Move is { } now && Standing ? moves.Rules.Asked(now, GameAssets.Hash(reaction), Asks) : null;
        var answer = into != null ? moves.State(into) : moves.Answer(reaction, attack, world.Random);
        if (!Standing)
        {
            if (Stance == Stance.Out) _time = 0f;
            return;
        }
        (_shaken, _struck, _laced, Webbed) = (0f, blow.Way, blow.Kind == Harm.Web, Health.Tied > Wrapped);
        if (falls == "" && blow is { ByHero: true, Count: not 0, By.With: <= 2 }) world.Jolts();
        if ((into != null ? moves.Limp(into) : moves.Falls.GetValueOrDefault(GameAssets.Hash(reaction))) is { } fall)
        {
            Mind?.Say("THUG_TDMG");
            GoLimp(fall, blow.Way, blow.Push);
            return;
        }
        if (Loose && !blow.Paired && blow.Spot == null && blow.Kind != Harm.Web && (Health.Gone || Ragdolls.Floors(answer?.Kind ?? GameAssets.Hash(reaction))))
        {
            Mind?.Say("THUG_TDMG");
            GoLimp(Health.Gone ? Ragdolls.Drop : Ragdolls.Topple, blow.Way, blow.Push);
            return;
        }
        var way = Level(blow.Way);
        if (!way.IsZeroApprox()) Forward = -way.Normalized();
        Mind?.Say("THUG_TDMG");
        _next = null;
        if (answer != null)
        {
            Mind?.Interrupt();
            Stance = Stance.Reeling;
            Play(answer, false);
            _haul = blow.Spot != null ? answer.When("ANIM_ACTION") ?? 0f : 0f;
            if (_haul > 0f) _hauled = Level(blow.Spot!.Value - Position) / _haul;
        }
        else if (Health.Gone) Fail(false);
    }

    private void Fail(bool lying)
    {
        if (!Done)
        {
            PassOut();
            return;
        }
        GiveUp(lying);
        world.Subdued(this);
    }

    internal void Counter(string category, Vector3 way, bool struck)
    {
        if (struck)
        {
            bool lived = !Health.Gone;
            Health.Lose(0.5f);
            world.Tells(this, "DAMAGED");
            if (Health.Gone && lived) world.Tells(this, "DESTROYED");
        }
        if (First(category) is not { } answer) return;
        if (!Level(way).IsZeroApprox()) Forward = -Level(way).Normalized();
        (_shaken, _struck) = (0f, way);
        Finish();
        Mind?.Interrupt();
        (_attack, _next, _haul) = (null, null, 0f);
        Stance = Stance.Reeling;
        Play(answer, false);
    }

    private bool Loose => Ragdolls.On && moves.Mortal && !Webbed && !Flies && moves.Falls.ContainsKey(Ragdolls.Topple.Category);
    private Ragdoll? _slump;
    public Ragdoll? Slump => Stance == Stance.Out ? _slump : null;

    private void GoLimp(Fall fall, Vector3 way, Vector3 flung = default)
    {
        Mind?.Interrupt();
        (Stance, Falling, Doll, Airborne) = (Stance.Thrown, fall, null, false);
        (_blown, _flung) = (fall.Push(way), flung);
        _limped = 0f;
        _attack = null;
        _next = null;
        _time = _haul = 0f;
        _down = false;
    }

    private const float Lost = 5f;
    private float _limped;

    public void Drop(Ragdoll doll)
    {
        if (Falling is not { } fall) return;
        Doll = doll;
        if (fall.Keep != 1f) doll.SetSpeed(doll.Speed * fall.Keep);
        if (_flung != Vector3.Zero) doll.SetSpeed(_flung);
        doll.Kick(_blown);
        (doll.Anchor, doll.Rope) = (Perch, _rope);
    }

    private void Tumble(float dt)
    {
        _time += dt;
        if (Doll is not { } doll) return;
        if (Perch != null) doll.Rope = _rope += dt * (8f - 2f * _rope);
        doll.Advance(dt);
        (Position, Forward) = (doll.Hips, doll.Facing);
        if (Stance == Stance.Hung) return;
        float? ground = world.Solid ? world.Ground(Position) : Position.Y;
        float height = Position.Y - (ground ?? -10000f);
        if (_doomed && ground == null && doll.Age > Lost)
        {
            (Falling, Doll, Move) = (null, null, null);
            GiveUp(true);
            world.Subdued(this);
            return;
        }
        if (Falling!.Next(new(doll.Age - _limped, height, doll.Rests, Health.Gone ? 2f : 3f)) is not { } goes) return;
        uint kind = Falling.Category;
        bool slumps = Health.Gone && Loose, toppled = Falling == Ragdolls.Topple;
        if (moves.Limp(goes) is { } further)
        {
            if (further != Falling && further.Category == kind && Array.Exists(further.Exits, e => moves.Limp(e.Target) == null)) (Falling, _limped) = (further, doll.Age);
            return;
        }
        (Falling, Doll) = (null, null);
        Move = null;
        Lie(ground ?? Position.Y);
        if (!Health.Gone && moves.State(goes) is { } up && up.Kind == kind)
        {
            Stance = Stance.Reeling;
            Play(up, false);
            return;
        }
        if (Done)
        {
            GiveUp(true);
            world.Subdued(this);
        }
        else if (Health.Gone) PassOut(slumps ? doll : null);
        else if (toppled && moves.State("unconscious_to_idle") != null) Rise(false);
        else
        {
            _rest = MathF.Max(_rest, 0.4f);
            Mind?.Recovered();
            Calm();
        }
    }

    private void PassOut(Ragdoll? slump = null)
    {
        bool lying = slump != null || Move is { Lying: true };
        if (!lying && Loose)
        {
            GoLimp(Ragdolls.Drop, _struck);
            return;
        }
        Mind?.Interrupt();
        world.Tells(this, "UNCONSCIOUS");
        world.Daunts(this, Fright.FriendDown, 1f);
        if (!lying && moves.OutFor < 0f && moves.Falls.TryGetValue(Senseless, out var faint))
        {
            GoLimp(faint, _struck);
            return;
        }
        Stance = Stance.Out;
        _time = 0f;
        var stages = moves.Kind("unconscious");
        Play(lying ? stages.ElementAtOrDefault(1) : stages.FirstOrDefault(), lying);
        _next = lying ? null : stages.ElementAtOrDefault(1);
        _slump = slump;
        Mind?.Say("THUG_SBDU");
    }

    private void GiveUp(bool lying)
    {
        Mind?.Interrupt();
        Stance = Stance.Out;
        _time = 0f;
        var stages = moves.Kind("SUBDUED");
        Play(lying ? stages.ElementAtOrDefault(1) : stages.FirstOrDefault(), lying);
        _next = lying ? null : stages.ElementAtOrDefault(1);
    }

    private void Rise(bool revived)
    {
        Stance = Stance.Rising;
        _revived = revived;
        Play(moves.State("unconscious_to_idle"), false);
    }

    public void Hang(Vector3 from, float length)
    {
        Webbed = true;
        if (moves.Falls.TryGetValue(GameAssets.Hash("Web_Pole_By_Spider"), out var fall))
        {
            GoLimp(fall, Vector3.Zero);
            (Perch, _rope) = (from, length);
        }
        else GiveUp(true);
        Stance = Stance.Hung;
        world.Subdued(this);
    }

    public void Watch() => _watched = 0.5f;

    public void Cuff(Move? clip)
    {
        Stance = Stance.Cuffed;
        _next = moves.Kind("Arrested_Idle").FirstOrDefault() ?? Move;
        Play(clip ?? _next, false);
    }

    public void Arrest(Move? clip, Vector3 position, Vector3 forward)
    {
        Stance = Stance.Arresting;
        Position = position + forward * ArrestGap;
        Forward = -forward;
        Play(clip, false);
    }

    private static bool Hits(Move move, ClipSignal signal) =>
        signal.Is("FX_SMALL") || signal.Is("FX_BIG") || move.When("FX_SMALL") == null && (signal.Is("ATTACK") || signal.Is("ANIM_ACTION"));

    public int Count { get; private set; }

    public string Limb { get; private set; } = "";

    private bool _seized;
    private const float Sudden = 0.1f;

    private void Signal(Move move, float before)
    {
        bool struck = false;
        foreach (var signal in move.Signals)
        {
            if (signal.Time < before || signal.Time >= _clock) continue;
            if (signal.Type is not ("SOUND_GROUP" or "SAY_GAB" or "SAY_SOUND_GROUP" or "ATTACK_WHOOSH_SOUND"))
            {
                Mind?.Mark(signal.Type);
                world.Tells(this, signal.Type.ToUpperInvariant());
            }
            if (signal.Is("ATTACK")) world.Sounds(this, "ATTACK");
            if (signal.Is("MO_START")) world.Trails(this, signal.Actor);
            else if (signal.Is("ATTACK_BEGIN")) _limbs[Touching = signal.Actor] = null;
            else if (signal.Is("ATTACK_END"))
            {
                _limbs.Remove(signal.Actor);
                Touching = null;
            }
            else if (signal.Is("TERRAIN_FX")) world.Stomps(this, signal.Actor);
            else if (signal.Is("SAY_GAB")) world.Says(this, signal.Arg(0), Tongue.How(signal.Arg(1)), Tongue.Worth(signal.Arg(2)));
            else if (signal.Is("SAY_SOUND_GROUP")) world.Cries(this, signal.Arg(0), Tongue.How(signal.Arg(1)), Tongue.Worth(signal.Arg(2)));
            else if (signal.Is("SOUND_GROUP") || signal.Is("ATTACK_WHOOSH_SOUND")) world.Sounds(this, signal.Arg(0));
            else if (signal.Is("ATTACK") && !_seized && _attack is { Harms: true } grab && Stance == Stance.Striking && move.When("FX_SMALL") > signal.Time + Sudden)
            {
                _seized = true;
                if (!_evaded) _landed |= world.Strikes(this, grab with { Damage = 0f }, _touched);
            }
            else if (struck || _attack == null || Stance != Stance.Striking || !Hits(move, signal)) continue;
            else
            {
                (struck, Limb) = (true, signal.Actor);
                if (_seized)
                {
                    if (_landed) world.Harms(this, new Blow(MathF.Truncate(_attack.Damage), Harm.Directed, Forward));
                }
                else if (_attack.Arms.Length > 0) _landed |= world.Fires(this, _attack);
                else if (_attack.Approach != Approach.Range && !_evaded && _touched.Count == 0) _landed |= world.Strikes(this, _attack, _touched);
                (_lands, _misses) = (_attack.Arms.Length > 0 ? 0f : 1f, _misses || !_landed && _attack.Arms.Length == 0);
            }
        }
    }

    public void Advance(float dt)
    {
        Health.Advance(dt);
        Go(dt);
        Mind?.Settle(dt);
        if (moves.Mortal) Perish(dt);
    }

    private const float Fast = 10f, Long = 0.5f, Deadly = 32000f, Ties = 0.5f;
    private float _from, _fallen;
    private int _checks;
    private bool _doomed;

    private void Perish(float dt)
    {
        float before = _from;
        _from = Position.Y;
        if (Asleep || dt <= 0f || Mind is not { Reacts: true } || Stance is Stance.Eaten or Stance.Hung or Stance.Cuffed or Stance.Led)
        {
            _fallen = 0f;
            return;
        }
        if (!_doomed)
        {
            _fallen = (_from - before) / dt < -Fast ? _fallen + dt : 0f;
            _doomed = _fallen > Long && moves.Number("allow_fall_death", 1f) != 0f || ++_checks % 5 == 0 && moves.Number("allow_house_death", 1f) != 0f && !world.Allowed(Position);
        }
        if (!_doomed) return;
        if (!Health.Gone)
        {
            if (Health.Take(new Blow(Deadly, Harm.Plain, Vector3.Down)) <= 0f) return;
            Health.Bind(Ties);
            world.Tells(this, "DAMAGED");
            world.Tells(this, "DESTROYED");
        }
        if (Standing && !Airborne && Stance != Stance.Reeling) Fail(false);
    }

    private void Go(float dt)
    {
        if (Stance == Stance.Eaten)
        {
            Finish();
            Endure(dt);
            return;
        }
        if (Asleep)
        {
            Finish();
            return;
        }
        if (Falling != null)
        {
            Finish();
            Tumble(dt);
            return;
        }
        if (Stance == Stance.Led)
        {
            Finish();
            if (Still != null || Move is not { } held) return;
            float then = _clock;
            _clock += dt * held.Rate;
            Signal(held, then);
            if (Loops && _clock >= held.Length) _clock -= held.Length;
            return;
        }
        if (_under is { } under)
        {
            if (Stance != Stance.Striking) Finish();
            else world.Acts(this, under, _blowTime += dt, dt, _misses ? -1f : _lands);
            _lands = 0f;
        }
        float before = _clock, rate = Move?.Rate ?? 1f;
        _clock += dt * rate;
        _spent += dt;
        _shaken += dt;
        _striking += dt;
        _rest -= dt * Fierce;
        _watched -= dt;
        _battered -= dt;
        _guard -= dt;
        if (Move is { } move)
        {
            if (Stance == Stance.Striking && !_evaded && !_seized && _attack is { Harms: true, Arms.Length: 0, Approach: not Approach.Range } threat &&
                (move.When("ATTACK") ?? move.When("ANIM_ACTION")) - _clock is > 0f and < Notices and var soon && world.Threatens(this, threat, soon)) (_evaded, _misses) = (true, true);
            Signal(move, before);
            if (_limbs.Count > 0)
            {
                if (_attack is { Harms: true } blow && Stance == Stance.Striking) _landed |= world.Sweeps(this, blow, _limbs, _touched);
                else _limbs.Clear();
            }
            if (Loops && _clock >= move.Length) _clock -= move.Length;
            else if (_haul > 0f)
            {
                Position += _hauled * MathF.Min(dt, _haul);
                _haul -= dt;
            }
            else if (!Loops && !Rooted && _loose == 0 && Stance != Stance.Leaping && move.Path is { } path && (Stance != Stance.Striking || !Guided || before >= Lands(move)))
            {
                var (step, turn) = path.Between(before, _clock);
                Shift(Forward * step.Z + new Vector3(Forward.Z, 0f, -Forward.X) * step.X);
                if (turn != 0f) Forward = Forward.Rotated(Vector3.Up, turn * Twist).Normalized();
            }
        }
        bool over = !Loops && (Move == null || _clock >= Move.Once);
        Hold();
        if (over && _posed == 0 && Stance == Stance.Idle && Move != null && moves.Next(Move) is { } goes && goes.State is not ("idle" or "combat_idle"))
        {
            Play(goes, false);
            over = false;
        }
        if (Stance is Stance.Striking or Stance.Acting) Mind?.Glide(dt);
        var foe = Peaceful ? null : world.FoeOf(this);
        switch (Stance)
        {
            case Stance.Idle or Stance.Leaping when Mind is { } mind && !(Grateful && Stance == Stance.Idle) && !_plunges:
                mind.Advance(foe, dt);
                break;
            case Stance.Acting:
                Act(over);
                break;
            case Stance.Idle when Grateful:
                if (world.Hero is not { } friend || Level(friend - Position).Length() > Hailing) break;
                Grateful = false;
                Stance = Stance.Thanking;
                _time = 0f;
                _next = moves.Kind("ThanksSpidey").FirstOrDefault();
                break;
            case Stance.Thanking:
                _time += dt;
                if (_next == null)
                {
                    if (over) Calm();
                    break;
                }
                if (world.Hero is { } him) Face(him, dt);
                if (_time < Pause) break;
                Play(_next, false);
                _next = null;
                break;
            case Stance.Idle:
                if (foe is not { } seen) break;
                Face(seen.Position, dt);
                if (_rest > 0f || Level(seen.Position - Position).Length() > Sight || MathF.Abs(seen.Position.Y - Position.Y) > 6f) break;
                if (!seen.Standing)
                {
                    if (Armed) Pursue();
                    break;
                }
                if (!world.MayAttack(this))
                {
                    _rest = 0.5f;
                    break;
                }
                world.Says(this, "THUG_ATKN");
                Pursue();
                break;
            case Stance.Closing:
                Close(foe, dt);
                break;
            case Stance.Aiming:
                if (foe is { } marked) Face(marked.Position, dt);
                if (over) Fire();
                break;
            case Stance.Striking:
                if ((_aim ?? foe?.Position) is { } target && _attack is { } attack)
                {
                    if ((target - Position).Normalized() is var way && way != Vector3.Zero) AimsAt = way;
                    if (attack.Approach != Approach.Aim) _sight = AimsAt;
                    if (Move is { } blow && Lands(blow) - _clock is > 0f and var left)
                    {
                        if (Guided) Reach(target, attack, left, dt);
                        else if (!Clasps && !Flies && attack.Approach != Approach.Aim) Face(target, dt);
                    }
                }
                if (Follows(over) || !_quits && !Spent(over)) break;
                if (Armed && Mind == null && moves.Kind("PostShoot").FirstOrDefault() is { } holster && Move?.State != holster.State && _attack?.Name == "Shoot")
                {
                    Play(holster, false);
                    break;
                }
                _rest = Rest;
                _attack = null;
                Calm();
                break;
            case Stance.Blocking:
                if (over) Calm();
                break;
            case Stance.Reeling:
                if (!Overcomes(over)) break;
                if (Done)
                {
                    GiveUp(Move is { Lying: true });
                    world.Subdued(this);
                    break;
                }
                Webbed = false;
                if (Health.Gone) PassOut();
                else if (Move is { Lying: true } && !_stands) Rise(false);
                else
                {
                    _rest = MathF.Max(_rest, 0.4f);
                    Mind?.Recovered();
                    Calm();
                }
                break;
            case Stance.Out:
                _time += dt;
                if (over && _next != null)
                {
                    Play(_next, true);
                    _next = null;
                }
                if (_time < SleepTime || Webbed || Done) break;
                if (Arrested)
                {
                    Health.Bind(Cuffed);
                    if (Done) Fail(true);
                    break;
                }
                Rise(true);
                break;
            case Stance.Rising:
                if (!over) break;
                if (_revived) Health.Refill(Health.Most);
                Calm();
                break;
            case Stance.Arresting:
                if (!over) break;
                _rest = 0.5f;
                Calm();
                break;
            case Stance.Cuffed:
                if (!over || _next == null) break;
                Play(_next, true);
                _next = null;
                world.Subdued(this);
                break;
        }
        Lift(Flies && !_down && !Airborne && Stance is not (Stance.Reeling or Stance.Thrown or Stance.Out or Stance.Rising));
        if (Airborne)
        {
            Soar(dt);
            return;
        }
        if (Clings()) return;
        if (Standing && !Rooted && !Braced) Shift(world.Crowding(this));
        _down &= Stance is Stance.Reeling or Stance.Out or Stance.Rising;
        if (Flies && !_down)
        {
            if (Stance is Stance.Reeling or Stance.Out) Sink(dt);
            else Fly(dt);
            return;
        }
        if (Weightless)
        {
            _feet = Position.Y - Held;
            return;
        }
        if (!_leapt) _hop = Mathf.MoveToward(_hop, 0f, MathF.Abs(_settle) * dt / 0.15f);
        else if (!_rises) _leapt = (_hop = MathF.Max(0f, _hop - (_drop += Gravity * dt) * dt)) > 0f;
        _rises = false;
        if (world.Ground(Position + MathF.Max(0f, Held - Stature) * Vector3.Down) is not { } ground || _feet - ground > Depth)
        {
            if (Stance is Stance.Idle or Stance.Striking or Stance.Closing or Stance.Aiming && !Rooted && world.Solid && Position.Y > -100f) Plunge();
        }
        else _feet = MathF.Abs(ground - _feet) < 0.6f ? ground : Mathf.MoveToward(_feet, ground, 9f * dt);
        Position = Position with { Y = _feet + Held + _hop };
    }

    private void Reach(Vector3 target, Attack attack, float left, float dt)
    {
        if (_evaded) return;
        var gap = Level(target - Position);
        var way = gap.Length() > 0.01f ? gap.Normalized() : Forward;
        var spot = target - way * attack.Apart;
        if (_strayed >= 0f) _strayed += spot.DistanceTo(_spot);
        else (_strayed, _rush) = (0f, 1.5f * MathF.Abs(gap.Length() - attack.Apart) / left + 5f);
        _spot = spot;
        if (_strayed >= attack.Slack && left > 4f * dt)
        {
            _evaded = true;
            return;
        }
        float share = MathF.Min(1f, dt / left);
        Forward = Turned(Forward, way, share);
        Shift(way * Math.Clamp((gap.Length() - attack.Apart) * share, -_rush * dt, _rush * dt));
        if (attack.Approach != Approach.Leap || target.Y + attack.Rise - _feet - Held is not (> 0.3f and var high)) return;
        _hop += (high - _hop) * share;
        (_leapt, _rises, _drop) = (true, true, 0f);
    }

    private bool _leapt, _rises;
    private float _drop;

    private float Lands(Move blow) => blow.When("FX_SMALL") ?? blow.When("ATTACK") ?? blow.When("ANIM_ACTION") ?? 0.5f * blow.Length;

    private void Pursue()
    {
        Stance = Stance.Closing;
        _patience = Patience;
    }

    private void Close(Foe? foe, float dt)
    {
        if (foe is not { } target || (!target.Standing && !Armed) || (_patience -= dt) <= 0f)
        {
            _rest = 1f;
            Calm();
            return;
        }
        bool arresting = Armed && !target.Standing;
        var goal = Leashed(arresting ? target.Position + target.Forward * ArrestGap : target.Position);
        var way = Level(goal - Position);
        float distance = way.Length();
        float near = arresting ? 0.3f : !Armed ? Engage : world.Obstructed(Position, target.Position) ? 2f : PistolFar;
        if (distance <= near && MathF.Abs(target.Position.Y - Position.Y) < 3f)
        {
            if (arresting)
            {
                if (world.Arrests(this)) return;
                _rest = 1f;
                Calm();
            }
            else if (Armed && distance >= 2.5f)
            {
                Stance = Stance.Aiming;
                Play(moves.Kind("PreShoot").FirstOrDefault(), false);
            }
            else Attack(Armed ? "Pistol_Whip" : null);
            return;
        }
        var run = moves.State("RUN");
        Play(run, true);
        float speed = run is { Pace: > 0f } ? run.Pace : 5f;
        Press(Past(Via(goal, near, dt) ?? goal, goal, near, dt), MathF.Min(speed * dt, MathF.Max(0f, distance - near * 0.8f)), dt);
    }

    private void Fire() => Attack("Shoot");

    private Attack? Habit()
    {
        float draw = world.Random.NextSingle() * moves.Habits.Sum(h => h.Weight);
        foreach (var habit in moves.Habits)
            if ((draw -= habit.Weight) <= 0f) return habit.Attack;
        return null;
    }

    private void Attack(string? name)
    {
        _attack = name != null ? moves.Attacks.FirstOrDefault(a => a.Name == name) : Habit() ?? moves.Attacks.FirstOrDefault(a => a.Name.StartsWith("Punch", StringComparison.OrdinalIgnoreCase));
        if (_attack == null)
        {
            Calm();
            _rest = moves.Recovery;
            return;
        }
        Begin(_attack);
    }

    private void Begin(Attack attack, bool clasped = false)
    {
        Finish();
        Clasps = clasped;
        (_attack, _under, _blowTime, _landed, _seized, Count) = (attack, attack, 0f, false, false, Combat.Blow.Next());
        (_lands, _misses, _meets, _quits) = (0f, false, false, false);
        _limbs.Clear();
        _touched.Clear();
        world.Acts(this, attack, 0f, 0f);
        Stance = Stance.Striking;
        _strayed = -1f;
        _evaded = false;
        var way = Flies ? Out(_sought = GameAssets.Hash(attack.Name)) : null;
        var stages = _stages = way == null ? moves.Stages(attack.Name) : way.Kind == GameAssets.Hash(attack.Name) ? moves.Stages(attack.Name, way) : [way, .. moves.Stages(attack.Name)];
        _stage = 0;
        if (stages.Count == 0)
        {
            Finish();
            LoseGrip();
            return;
        }
        Play(stages[0], attack.Lasts > 0f && stages[0].Rolls);
    }
}
