using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class CarnageMemory(Mind mind)
    {
        private const float Recovers = 8f, Settled = 0.5f, Fastest = 10f, Soonest = 1f, Shaken = 0.1f, Guarded = 1f, Wakes = 1.5f, Changes = 2f, Claws = 5f, Tentacles = 20f, Behind = -0.5f;
        private const string Thrown = "Enter_Prop_Physics", Third = "Claw_3";
        private static readonly string[] Ways = ["dodge_left", "dodge_right", "jump_over"], Hands = ["Grab3_Punch_By_Venom", "Grab3_Grab_By_Venom", "Fd_Grab_By_Venom"];
        private static readonly string[] Kinds = ["dodge_odd_claw", "dodge_odd_tentacle", "dodge_odd_grab"];

        public static readonly (Vector3 Middle, Vector3 Half)[] Platforms =
            [(new(30.5f, -79f, 3173.5f), new(6f, 2f, 8.5f)), (new(4.8f, -88f, 3173.5f), new(3f, 2f, 5f)), (new(-19.5f, -89.25f, 3173.5f), new(6.5f, 2f, 2f))];
        public static readonly (Vector3 From, Vector3 To, float Wide)[] Aisles =
        [
            (new(-13.5f, -100f, 3191f), new(14.5f, -100f, 3193.5f), 15f), (new(-13.5f, -100f, 3157f), new(14.5f, -100f, 3155f), 15f),
            (new(16.25f, -100f, 3162f), new(16.25f, -100f, 3185f), 8f), (new(-6f, -100f, 3162f), new(-6f, -100f, 3185f), 8f), (new(-31f, -100f, 3162f), new(-31f, -100f, 3185f), 5f)
        ];

        private const float Heavy = 5f;
        public Mind Mind { get; private set; } = Weigh(mind);
        private static Mind Weigh(Mind mind)
        {
            mind.Body.Weight = Heavy;
            return mind;
        }

        public void Into(Mind other)
        {
            Mind = Weigh(other);
            _peril.Into(other);
        }

        public readonly Grudge Grudge = new(mind.Body);
        private readonly Peril _peril = new(mind);
        public readonly float[] Since = [.. Enumerable.Repeat(100f, 8)];
        public bool Waits;
        public float Side = 1f;
        private float _turns;
        public float Dodged;
        public bool Warned { get; private set; }
        private readonly float[] _odds = new float[3];
        private float _luck, _ready, _unhurt;
        private float _poise = 1f, _broken = 1000f, _whole = 1000f;
        private bool _slips;
        public Vector3 Goal, Spot;
        public float Near = 3f;
        public bool There;
        public int Tries, Most = 1;
        public int Aisle, Moves, Whips;
        public bool Lurks;
        public Vector3 Middle;
        public float Radius;
        public float Burst = 10000f;

        public Vector3 Here => Mind.Body.Position;

        public Vector3 Ahead(float speed) => Mind._foe is { } foe ? foe.Position + MathF.Min(Soonest, foe.Position.DistanceTo(Here) / speed) * foe.Speed.LimitLength(Fastest) : Here + Mind.Body.Forward;

        public bool Sees => Mind._foe is { } foe && !Mind.World.Obstructed(Here, foe.Position);

        public void Learns(MindState state)
        {
            for (int i = 0; i < Kinds.Length; ++i) _odds[i] = state.Number(Kinds[i], _odds[i]);
        }

        public void Readies(MindState state) => _ready = state.Number("can_dodge_timer");

        private int Comes => Mind._foe is not { Blow: { } blow } ? -1 : (int)blow.Style switch { Tentacle => 1, Grab => 2, _ => 0 };

        private bool Evades(int kind) => kind < 0 || _unhurt >= Settled && _ready != 0f && _luck <= _odds[kind];

        private bool Faced(int kind) => kind >= 0 && Mind._foe is { } foe && Here - foe.Position is var way && way.Length() <= (kind == 1 ? Tentacles : Claws) && way.Dot(foe.Forward) > Behind;

        public void Advance(float dt)
        {
            var body = Mind.Body;
            if (_slips && body.Stance != Stance.Reeling) _slips = false;
            bool reels = body.Stance == Stance.Thrown || body.Stance == Stance.Reeling && !_slips;
            int kind = Comes;
            _peril.Advance(dt);
            if (Dodged >= 0f) Dodged += dt;
            if (kind < 0) _luck = Mind.Chance;
            if (_ready > 0f) _ready = MathF.Max(0f, _ready - dt);
            if (_poise > 0f) _poise = MathF.Min(1f, _poise + dt / Recovers);
            _broken += dt;
            _whole += dt;
            _unhurt = reels ? 0f : _unhurt + dt;
            if (!reels && _poise <= 0f && _broken > Shaken) _poise = 1f;
            if (_poise <= 0f) _whole = 0f;
            Warned = Evades(kind) && (_peril.Comes || Faced(kind));
            if ((_turns -= dt) < 0f) (_turns, Side) = (Changes, Mind.World.Random.Next(2) == 0 ? 1f : -1f);
            Burst += dt;
            if (Waits && Mind._foe is { Reeling: false }) for (int i = 0; i < Since.Length; ++i) Since[i] += dt;
        }

        public string Way => Ways[Mind.World.Random.Next(Ways.Length)];

        private static bool Among(string name, params string[] names) => Array.Exists(names, n => n.Equals(name, StringComparison.OrdinalIgnoreCase));

        public Verdict Judge(in Blow blow, Timing when)
        {
            const float Blows = 0.35f, Hard = 0.9f, Held = 1.2f;
            var body = Mind.Body;
            string attack = blow.By?.Name ?? "";
            if (body.Steady) return Verdict.Lost;
            if (attack == "" && blow.Reaction == "" || Among(blow.Reaction, Thrown) || Among(attack, "Fd_Feed")) return Verdict.Lands;
            int kind = Comes;
            if (!(_broken <= Guarded || _whole >= Wakes) || Evades(kind) && !(kind == 1 && Mind.Distance > Tentacles))
            {
                var verdict = Mind.Counters(Way, blow, when);
                _slips = body.Stance == Stance.Reeling;
                return verdict;
            }
            bool third = Among(attack, Third);
            if (!third && Grudge.Due(0)) return Verdict.Lost;
            if (Grabs(attack, blow.Reaction))
            {
                if (Among(blow.Reaction, Hands)) Shakes(Held);
                return Verdict.Lands;
            }
            return Shakes(third ? Hard : Blows) ? Mind.Topples("wounded_physics", when) : Verdict.Lands;
        }

        private bool Shakes(float by)
        {
            if (_poise < 0f || (_poise -= by) > 0f) return false;
            _broken = 0f;
            return true;
        }

        public static int On(Vector3 place) => Array.FindIndex(Platforms, p => Upon(p, place, 0f));

        private static bool Upon((Vector3 Middle, Vector3 Half) platform, Vector3 place, float beside)
        {
            var off = (place - platform.Middle).Abs();
            return off.X <= platform.Half.X + beside && off.Y <= platform.Half.Y && off.Z <= platform.Half.Z + beside;
        }

        public Vector3? Over(Vector3 goal)
        {
            const float Beside = 2f, There = 1f;
            float least = Beside;
            (Vector3 Middle, Vector3 Half)? found = null;
            foreach (var platform in Platforms)
            {
                var past = Geometry3D.GetClosestPointToSegment(platform.Middle, Here, goal);
                var gap = past - (platform.Middle + (past - platform.Middle).Clamp(-platform.Half, platform.Half));
                if ((gap with { Y = 0f }).Length() is var off && off < least) (least, found) = (off, platform);
            }
            return found is { } over && !Upon(over, Here, There) ? over.Middle : null;
        }

        public static float Out(int aisle, Vector3 place)
        {
            var (from, to, wide) = Aisles[aisle];
            return Geometry3D.GetClosestPointToSegment(place, from, to).DistanceSquaredTo(place) - wide * wide;
        }

        public static int Beside(Vector3 place, float most = 10000f)
        {
            int best = Enumerable.Range(0, Aisles.Length).MinBy(i => Out(i, place));
            return Out(best, place) <= most * most ? best : -1;
        }

        public Vector3 Safest()
        {
            if (Mind._foe is not { } foe) return Here;
            return Platforms.Select(p => p.Middle).Concat(Aisles.Take(2).SelectMany(a => new[] { a.From, a.To })).MaxBy(p => p.DistanceSquaredTo(foe.Position));
        }

        public Vector3 Corner(Foe foe)
        {
            const float Turn = MathF.PI / 6f, Ideal = 15f, Least = 7.5f, Most = 20f, Clear = 5f, Counts = 3f;
            var here = Here;
            var way = (Middle - here) with { Y = 0f };
            way = way.LengthSquared() > 1e-4f ? way.Normalized() : Vector3.Zero;
            var start = Middle - Radius * way;
            float chord = Radius * MathF.Sqrt(3f), best = float.MaxValue;
            var found = here;
            foreach (var place in new[] { start + chord * way.Rotated(Vector3.Up, -Turn), start + chord * way.Rotated(Vector3.Up, Turn), start + 2f * Radius * way })
            {
                float off = place.DistanceSquaredTo(foe.Position), past = Geometry3D.GetClosestPointToSegment(foe.Position, here, place).DistanceSquaredTo(foe.Position);
                if (off is < Least * Least or > Most * Most) continue;
                float worth = MathF.Abs(off - Ideal * Ideal) - Counts * MathF.Min(Clear, past);
                if (worth < best) (best, found) = (worth, place);
            }
            return found;
        }
    }

    private readonly CarnageMemory? _carnage;
    private CarnageMemory Carnage => _carnage!;

    static partial void AddCarnage()
    {
        Known[0x34] = () => new CarnageHeals();
        Known[0x38] = () => new CarnageLurks();
        Known[0x3A] = () => new CarnageCircles();
        Known[0x3B] = () => new CarnageWaits(false, false);
        Known[0x3C] = () => new CarnageWaits(true, false);
        Known[0x3D] = () => new CarnageWaits(true, true);
        Known[0x40] = () => new CarnageDodges();
        Known[0x42] = () => new CarnageGoes(false);
        Known[0x43] = () => new CarnageRuns();
        Known[0x44] = () => new CarnageGoes(true);
        Known[0x45] = () => new CarnageHeals();
        Known[0x46] = () => new CarnageSetsOff();
        Known[0x47] = () => new CarnageBegins();
        Known[0x49] = () => new CarnageJumps();
        Known[0x4A] = () => new CarnageBounds();
        Known[0x4C] = () => new CarnagePasses();
        Known[0x4D] = () => new CarnagePrepares();
        Known[0x4E] = () => new CarnageHides();
        Known[0x50] = () => new CarnageRests();
        Known[0x51] = () => new CarnageFlies();
        Known[0x52] = () => new CarnageZips();
        Known[0x134] = () => new Uses();
        Known[0x181] = () => new Strike();
    }

    private abstract class CarnageStep : Step
    {
        protected CarnageMemory Him => Mind.Carnage;
        protected Vector3 Here => Body.Position;
        public override void Again() { }
    }

    private sealed class CarnageBegins : CarnageStep
    {
        public override void Begin()
        {
            Him.Grudge.Minds(State);
            Him.Learns(State);
        }

        public override Word Advance(float dt) => Word.Success;
    }

    private sealed class CarnageWaits(bool circles, bool roams) : CarnageStep
    {
        private const float Speed = 10f, Leads = 20f, Never = 10000f, Recently = 0.5f, Above = 2f;
        private static readonly string[] Timers = ["kick", "claw_close", "claw_far", "leap", "slam", "yank", "webzip", "jump"];

        private readonly record struct Option(int Timer, Word Word, float Near, float Far, float Soon, float Late, float High = 2f, float Now = 180f, float Then = 180f, int Side = 0);

        private static readonly Option[] Options =
        [
            new(0, Word.Melee1, 0f, 4f, 0f, 4f), new(1, Word.Melee2, 1f, 5f, 1f, 3f), new(2, Word.Melee3, 3f, 10f, 3f, 6f, Now: 100f, Then: 100f),
            new(3, Word.Melee4, 3f, 6f, 4f, 6f, Now: 30f, Then: 100f), new(3, Word.Melee5, 2f, 6f, 2f, 6f, Now: 120f, Then: 100f, Side: 1), new(3, Word.Melee6, 2f, 6f, 2f, 6f, Now: 120f, Then: 100f, Side: -1),
            new(4, Word.Grab1, 2f, 7f, 4f, 7f), new(5, Word.Grab2, 6f, 14f, 8f, 15f, Now: 60f, Then: 60f), new(6, Word.Webzip1, 7f, 20f, 10f, 25f, Now: 60f, Then: 60f),
            new(7, Word.Jump1, 20f, 50f, 15f, 40f, 50f, 60f, 60f)
        ];

        private readonly float[] _least = new float[Timers.Length];
        private float _now, _soonest;

        public override void Begin()
        {
            Him.Waits = true;
            for (int i = 0; i < Timers.Length; ++i) _least[i] = State.Number(Timers[i] + "_timer_min", Never);
            Him.Grudge.Minds(State);
            Him.Learns(State);
            Him.Readies(State);
            (_now, _soonest) = (State.Number("dist_attack_now", 2f), State.Number("min_time_to_attack"));
        }

        public override void End() => Him.Waits = false;

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe)
            {
                Body.Wait();
                return Word.Failure;
            }
            var soon = Him.Ahead(Leads);
            if (circles) Round(soon, dt);
            else if (Body.Go(soon, Speed, 2.5f, dt)) Body.Look(soon, dt);
            if (Him.Warned && Him.Dodged > Recently) return Word.Dodge;
            if (Him.Grudge.Due(0)) return Word.Retaliate1;
            if (Him.Grudge.Due(1)) return Word.Retaliate2;
            if (Choose(foe, soon) is { } option)
            {
                Him.Since[option.Timer] = 0f;
                return option.Word;
            }
            if (!roams) return Word.Stay;
            if (CarnageMemory.On(foe.Position) >= 0) return Word.Jump1;
            if (CarnageMemory.Out(CarnageMemory.Beside(foe.Position), foe.Position) <= Above * Above) return Word.Stay;
            Him.Goal = foe.Position;
            return Word.Patrol;
        }

        private void Round(Vector3 soon, float dt)
        {
            const float Far = 15f, Least = 5f, Turn = 20f, Closer = 1f, Near = 0.5f;
            var way = (Here - soon) with { Y = 0f };
            float distance = way.Length();
            if (distance is < Far and > 0.01f)
            {
                var spot = soon + way.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(Turn * Him.Side)) * MathF.Max(Least, distance - Closer);
                if (!Mind.World.Obstructed(Here, spot)) soon = spot;
            }
            Body.Go(soon, Speed, Near, dt);
        }

        private Option? Choose(Foe foe, Vector3 soon)
        {
            float floor = MathF.Min(foe.Position.Y, (Mind.World.Ground(foe.Position) ?? foe.Position.Y) + foe.Stature);
            if (floor - Here.Y > Above) return Array.Find(Options, o => o.Timer == Timers.Length - 1);
            Vector3 now = foe.Position - Here, then = soon - Here;
            float near = Flat(now);
            if (near > _now && Time < _soonest) return null;
            var fitting = Options.Where(o => Him.Since[o.Timer] >= _least[o.Timer] && near >= o.Near && near <= o.Far && Flat(then) is var late && late >= o.Soon && late <= o.Late &&
                MathF.Abs(now.Y) <= o.High && MathF.Abs(then.Y) <= o.High && Faces(now, o.Now, 0) && Faces(then, o.Then, o.Side)).ToArray();
            return fitting.Length > 0 ? fitting[Mind.World.Random.Next(fitting.Length)] : null;
        }

        private static float Flat(Vector3 way) => new Vector2(way.X, way.Z).Length();

        private bool Faces(Vector3 way, float degrees, int side)
        {
            way = (way with { Y = 0f }).Normalized();
            return way.Dot(Vector3.Up.Cross(Body.Forward)) * side >= 0f && way.Dot(Body.Forward) >= MathF.Cos(Mathf.DegToRad(degrees)) - 1e-4f;
        }
    }

    private sealed class CarnageDodges : CarnageStep
    {
        public override void Begin()
        {
            Body.Steady = true;
            if (!Resumed) Body.Show(Him.Way);
        }

        public override Word Advance(float dt)
        {
            Him.Dodged = -1f;
            if (Foe is { } foe) Body.Look(foe.Position, dt);
            return Resumed || Body.Shown ? Word.Success : Word.Stay;
        }

        public override void End() => (Body.Steady, Him.Dodged) = (false, 0f);
    }

    private sealed class CarnagePrepares : Prepare
    {
        public override void Begin()
        {
            base.Begin();
            if (Mind._carnage is not { } him) return;
            him.Readies(State);
            him.Learns(State);
        }
    }

    private class CarnageBounds : StdJump
    {
        private const float Heavy = 5f, Reach = 2f, Harms = 2f;
        private bool _touched;
        protected float Since;
        protected CarnageMemory Him => Mind.Carnage;
        protected override Vector3? Goal() => Him.Spot;
        protected override Vector3 After() => Foe is { } foe ? foe.Position - Body.Position : Ahead;

        public override void Begin()
        {
            (_touched, Since) = (false, 0f);
            Him.Readies(State);
            base.Begin();
        }

        protected override void Spring(Vector3 goal)
        {
            var way = goal - Body.Position;
            float high = Map(new Vector2(way.X, way.Z).Length(), 4f, 30f, 4f, 10f) + MathF.Max(0f, way.Y);
            Body.Spring(goal, Body.Position.Y + high, Heavy, Category, 0f);
        }

        protected override Word Aloft(Vector3 goal, float dt)
        {
            Since += dt;
            if (_touched || Foe is not { } foe || foe.Position.DistanceTo(Body.Position) >= Reach) return Word.Stay;
            _touched = true;
            Mind.World.Harms(Body, new Blow(Harms, Harm.Directed, foe.Position - Body.Position, "Wounded_Step_Back"));
            return Word.Stay;
        }
    }

    private sealed class CarnageJumps : CarnageBounds
    {
        private const float Leads = 30f, Early = 0.05f, Late = 0.75f, Corrects = 5f, Low = 8f;
        private Vector3 _goal;
        protected override Vector3? Goal() => _goal;

        public override void Begin()
        {
            _goal = Him.Ahead(Leads);
            base.Begin();
        }

        protected override Word Aloft(Vector3 goal, float dt)
        {
            base.Aloft(goal, dt);
            if (Foe is null) return Word.Stay;
            if (Since is >= Early and <= Late) _goal = _goal.Lerp(Him.Ahead(Leads), MathF.Min(1f, Corrects * dt));
            return Body.Speed.Y < 0f && Mind.World.Ground(Body.Position, 2f * Low) is { } ground && Body.Position.Y - ground - Body.Stature < Low ? Word.Melee : Word.Stay;
        }
    }

    private sealed class CarnageZips() : Start("carnage_webzip_attack")
    {
        private CarnageMemory Him => Mind.Carnage;

        public override void Begin()
        {
            Him.Readies(State);
            Mind._zip.Throw(Body.Position, Reach(Body.Position));
        }

        public override Word Watch()
        {
            Mind._zip.Aim(Reach(Mind._zip.From));
            return Word.Stay;
        }

        private Vector3 Reach(Vector3 from)
        {
            const float Leads = 30f, Over = 0.25f, Least = 5f, Most = 20f, Up = 1f;
            var way = Him.Ahead(Leads) + Over * Vector3.Up - from;
            var flat = way with { Y = 0f };
            if (!flat.IsZeroApprox()) flat = flat.Normalized() * Math.Clamp(flat.Length(), Least, Most);
            return from + flat with { Y = Math.Clamp(way.Y, 0f, Up) };
        }
    }

    private sealed class CarnageFlies : ZipFlies
    {
        private const float Soon = 0.2f, Wide = 2f;

        public override Word Advance(float dt)
        {
            if (Foe is { } foe)
            {
                var here = Body.Position with { Y = foe.Position.Y };
                var next = here + Soon * ZipMemory.Speed * ((Line.To - Body.Position) with { Y = 0f }).Normalized();
                if (Geometry3D.GetClosestPointToSegment(foe.Position, here, next).DistanceTo(foe.Position) < Wide) return Word.Melee;
            }
            return base.Advance(dt);
        }
    }

    private sealed class CarnageSetsOff : CarnageStep
    {
        public override void Begin() => Him.Burst = 10000f;
        public override Word Advance(float dt) => Word.Success;
    }

    private sealed class CarnagePasses : GoToNode
    {
        private CarnageMemory Him => Mind.Carnage;

        public override Word Advance(float dt)
        {
            if (Mind.Goal is not { } node) return Word.Failure;
            if (Him.Burst >= State.Number("attack_timer_min") && Foe is { Reeling: false } && Mind.Distance <= State.Number("attack_range") && Him.Sees)
            {
                Him.Burst = 0f;
                return Word.Melee1;
            }
            var word = base.Advance(dt);
            if (word != Word.Stay) return word;
            float hops = State.Number("dist_jump_min", 10000f), zips = State.Number("dist_webzip_min", 10000f);
            var way = node.Place - Body.Position;
            float left = MathF.Max(0f, way.Length() - State.Number("safe_dist"));
            var spot = Body.Position + left * way.Normalized();
            if (left >= hops || left >= zips && Mind.World.Obstructed(Body.Position, spot))
            {
                Him.Spot = spot;
                return Word.Jump;
            }
            if (left < zips) return Word.Stay;
            Mind._zip.Throw(Body.Position, spot);
            return Word.Webzip;
        }
    }

    private sealed class CarnageGoes(bool after) : Start("carnage_goto_point")
    {
        private CarnageMemory Him => Mind.Carnage;

        public override void Begin()
        {
            (Him.There, Him.Near) = (false, State.Number("radius_done", 3f));
            Him.Readies(State);
        }

        public override Word Watch()
        {
            if (after && Foe is { } foe) Him.Goal = foe.Position;
            Him.There |= State.Number("safe_timeout", -1f) is >= 0f and var most && Time > most || Body.Position.DistanceTo(Him.Goal) <= Him.Near;
            return Word.Stay;
        }
    }

    private sealed class CarnageRuns : CarnageStep
    {
        private const float Speed = 5f, Near = 3f, Onto = 4f, Far = 25f, Afar = 15f, High = 2f, Stuck = 0.2f;
        private Vector3 _goal;
        private bool _over;

        public override void Begin()
        {
            var over = Him.Over(Him.Goal);
            (_goal, _over) = (over ?? Him.Goal, over != null);
        }

        public override Word Advance(float dt)
        {
            if (Him.There) return Word.Success;
            var way = _goal - Here;
            if (_over && way.Length() < Onto) return Word.Patrol;
            if (way.Length() > Far || MathF.Abs(way.Y) > High)
            {
                Him.Spot = _goal;
                return Word.Jump;
            }
            if (way.Length() > Afar)
            {
                Mind._zip.Throw(Here, _goal);
                return Word.Webzip;
            }
            bool there = Body.Go(_goal, Speed, Near, dt);
            if (Body.Astray) return Word.Failure;
            return Time > Stuck && !there && Body.Speed.IsZeroApprox() ? Word.Failure : Word.Stay;
        }
    }

    private sealed class CarnageHeals : CarnageStep
    {
        private const string Clips = "healing";
        private bool _off, _begun;

        public override void Begin()
        {
            Him.Readies(State);
            Mind.World.Tells(Body, "HEAL_START");
            float start = State.Number("heal_start_dist_min", 6f), amount = State.Number("amount", 100f), lasts = State.Number("duration", 10f), first = State.Number("rate_start");
            _off = State.Number("initial_bailout_targ_close") != 0f && start > 0f && Mind.Distance <= start;
            if (first <= 0f && lasts > 0f) first = amount / lasts;
            if (first <= 0f || _off) return;
            _begun = true;
            Body.Health.Mend(amount, first, State.Number("rate_end"));
            Body.Show(Clips);
        }

        public override Word Advance(float dt)
        {
            if (_off || State.Number("heal_dist_min", -1f) is > 0f and var room && Mind.Distance <= room) return Word.Failure;
            if (Body.Shown) Body.Show(Clips);
            if (State.Has("face_target") && Foe is { } foe) Body.Look(foe.Position, dt);
            return Body.Health.Mends ? Word.Stay : Word.Success;
        }

        public override void End()
        {
            if (_begun) Body.Health.Mend(0f, 0f, 0f);
            _begun = false;
            Mind.World.Tells(Body, "HEAL_DONE");
        }
    }

    private sealed class CarnageRests() : Start("carnage_safe_heal")
    {
        public override void Begin() => (Mind.Carnage.Tries, Mind.Carnage.Most) = (0, (int)State.Number("max_attempt", 1f));
    }

    private sealed class CarnageHides : CarnageStep
    {
        public override void Begin()
        {
            if (++Him.Tries <= Him.Most && Body.Health.Points < Body.Health.Most) Him.Goal = Him.Safest();
            Him.Readies(State);
        }

        public override Word Advance(float dt) => Him.Tries > Him.Most || Body.Health.Points >= Body.Health.Most ? Word.Success : Word.Patrol;
    }

    private sealed class CarnageCircles() : Start("carnage_circle_attack")
    {
        private const float Inside = 3f;
        private CarnageMemory Him => Mind.Carnage;
        private float _points;

        public override void Begin()
        {
            _points = Body.Health.Points;
            (Him.Aisle, Him.Moves, Him.Whips) = (CarnageMemory.Beside(Body.Position), 0, 0);
            Middle();
        }

        private void Middle()
        {
            if (Foe is not { } foe) return;
            var (from, to, wide) = CarnageMemory.Aisles[Him.Aisle];
            (Him.Middle, Him.Radius) = (Geometry3D.GetClosestPointToSegment(foe.Position, from, to), wide - Inside);
        }

        public override Word Watch()
        {
            if (!Him.Lurks) return Word.Stay;
            Middle();
            if (Him.Moves >= State.Number("num_sequence_max", 1f) || State.Number("safe_timeout", -1f) is >= 0f and var most && Time > most) return Word.Success;
            return Foe is null || _points - Body.Health.Points > State.Number("hp_lost_max", 99999f) * Body.Health.Most ? Word.Failure : Word.Stay;
        }
    }

    private sealed class CarnageLurks : CarnageStep
    {
        private const float Out = 3f, First = 25f, Later = 20f, There = 5f, Zips = 15f;

        public override void Begin()
        {
            Him.Lurks = true;
            Him.Readies(State);
        }

        public override void End() => Him.Lurks = false;

        private void Move() => (Him.Moves, Him.Whips) = (Him.Moves + 1, 0);

        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Foe is not { } foe) return Word.Failure;
            Body.Look(foe.Position, dt);
            if (Him.Grudge.Due(0)) return Word.Retaliate1;
            if (CarnageMemory.On(foe.Position) is >= 0 and var platform)
            {
                Move();
                return platform == CarnageMemory.On(Here) ? Word.Melee1 : Word.Jump1;
            }
            if (CarnageMemory.Out(Him.Aisle, foe.Position) > Out * Out && CarnageMemory.Beside(foe.Position, Out) is >= 0 and var aisle)
            {
                Him.Aisle = aisle;
                Move();
                Him.Goal = foe.Position with { Y = CarnageMemory.Aisles[aisle].From.Y };
                return Word.Patrol;
            }
            if (Him.Whips == 0 && Mind.Distance <= First && Him.Sees) return Whip();
            var corner = Him.Corner(foe);
            float way = corner.DistanceTo(Here);
            if (way <= There) return Mind.Distance <= Later && Him.Sees ? Whip() : Word.Stay;
            Move();
            if (way > Zips)
            {
                Him.Spot = corner;
                return Word.Jump;
            }
            Mind._zip.Throw(Here, corner);
            return Word.Webzip;
        }

        private Word Whip()
        {
            Him.Whips++;
            return Word.Ranged;
        }
    }

    private sealed class Uses : Step
    {
        private IChore? _chore;

        public override void Begin()
        {
            _chore = Mind.World.Chore(Body, "");
            _chore?.Begin();
        }

        public override Word Advance(float dt) => _chore == null ? Word.Failure : _chore.Result switch { true => Word.Success, false => Word.Failure, _ => Word.Stay };
        public override void Again() { }
    }
}
