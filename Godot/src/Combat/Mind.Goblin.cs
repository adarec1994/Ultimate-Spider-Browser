using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class GoblinMemory(Mind mind)
    {
        private const float Never = 1000f, Lately = 3f, Near = 30f, Longer = 0.5f, Last = 3f;
        private const int Most = 5;
        private int _fight;
        private float _mocked = Never;
        public (float From, float To) Melee { get; private set; }
        public (float From, float To) Leap { get; private set; }
        public (float From, float To) Fire { get; private set; }
        public float Thinks { get; private set; }
        public float Pause { get; private set; }
        public float Dashes { get; private set; }
        public float Dash { get; private set; }
        public float Leapt;
        public int Fireballs, Leaps;
        public int Enough { get; private set; } = 1;
        private int _hits;
        public bool Floored { get; private set; }
        public bool Gathers, Provoked;
        public bool Looms;
        public void Into(Mind other) => mind = other;

        public void Advance(float dt)
        {
            Leapt += dt;
            _mocked += dt;
        }

        public void Enter(int fight, MindState state)
        {
            if (_fight == fight) return;
            _fight = fight;
            float draw = mind.Chance;
            Thinks = Mathf.Lerp(state.Number("move_timer_min"), state.Number("move_timer_max"), draw * draw);
            (Pause, Dashes, Dash) = (state.Number("jump_attack_frequency"), state.Number("crazy_run_attack_probability"), state.Number("crazy_run_attack_dist_max"));
            Melee = (state.Number("melee_dist_min"), state.Number("melee_dist_max"));
            Leap = (state.Number("jump_attack_dist_min"), state.Number("jump_attack_dist_max"));
            Fire = (state.Number("fireball_dist_min"), state.Number("fireball_dist_max"));
            (Leapt, _mocked) = (0f, Never);
            Gathers = Provoked = false;
            Breathe();
            Forget();
        }

        public void Forget() => (Enough, Fireballs, Leaps) = (mind.Chance < 0.33f ? 2 : 1, 0, 0);

        public void Breathe() => (_hits, Floored) = (0, false);

        public bool Gloats(Foe foe) => mind.Distance <= Near && foe.Unhurt <= Lately && foe.Unhurt < _mocked;
        public void Mocked() => _mocked = 0f;

        public Verdict Judge()
        {
            if (mind.Body.Health.Invulnerable && !Gathers) return Verdict.Lost;
            if (!Gathers) return Verdict.Lands;
            Provoked = true;
            return Verdict.Lost;
        }

        public void Feel()
        {
            if (mind.Body.Health.Invulnerable) return;
            _hits++;
            bool ends = mind.Body.Health.Fraction is >= 0.5f and <= 0.65f or <= 0.15f;
            if (_hits < Most && (ends || !Floored)) mind.Note("invulnerable_timer_set_delta", Longer);
            else if (!ends && !Floored)
            {
                Floored = true;
                mind.Note("invulnerable_timer_set_absolute", Last);
            }
        }
    }

    private GoblinMemory? _goblin;
    private GoblinMemory Goblin => _goblin ??= new GoblinMemory(this);

    public bool Looms => _goblin?.Looms == true || _sable?.Looms == true;

    private Foe? Prey => _foe ?? World.Known(Body, "HERO");

    private bool Beholds(Foe foe) => !World.Obstructed(Body.Position, foe.Position);

    private sealed class GoblinRuns : Step
    {
        private const float Pace = 10f, There = 4f, Leaps = 30f, Breath = 4f, Ahead = 10f, Throws = 30f;
        private bool _there;

        public override void Begin()
        {
            _there = false;
            if (Mind.Goal == null) Mind.NextNode();
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind.Goal is not { } node) return Word.Success;
            if (Body.Travel(node.Place, Pace, There, dt))
            {
                _there = node.State != "" || node.Call != "" || node.Settings.Count > 0;
                return _there || !Mind.NextNode() ? Word.Success : Word.Stay;
            }
            if (Mind.Prey != null && ((node.Place - Body.Position) with { Y = 0f }).Length() > Leaps) return Word.Jump;
            if (Foe is not { } foe || Time <= Breath || !Mind.Beholds(foe)) return Word.Stay;
            var gap = foe.Position - (Body.Position + Ahead * Body.Forward);
            return gap.Dot(Body.Forward) > 0f && gap.Length() <= Throws ? Word.Ranged : Word.Stay;
        }

        public override string Detour(Word word)
        {
            if (word != Word.Success || !_there || Mind.Goal is not { } node) return "";
            if (node.Call != "") Mind.World.Tells(Body, "call:" + node.Call);
            return node.State;
        }

        public override void End()
        {
            if (_there) Mind.NextNode();
        }
    }

    private sealed class GoblinBounds : StdJump
    {
        private const float Close = 60f, Afar = 200f, Long = 120f, Short = 30f, High = 15f, Low = 6f, Seen = 50f, Higher = 5f;
        private Vector3 _goal;
        private float _height, _gravity;

        public override void Begin()
        {
            Mind.Goblin.Fireballs = 0;
            Body.Pounces = false;
            var here = Body.Position;
            float lead = Mind.Prey is { } foe ? foe.Position.DistanceTo(here) : 0f;
            var way = Mind.Goal is { } node ? (node.Place - here) with { Y = 0f } : Vector3.Zero;
            float reach = MathF.Min(way.Length(), Map(lead, Close, Afar, Long, Short));
            _goal = here + reach * way.Normalized();
            _height = Map(reach, Short, Long, Low, High) + (lead > Seen ? Higher : 0f);
            _gravity = Map(lead, State.Number("dist_tgt_0"), State.Number("dist_tgt_1"), State.Number("grav_0"), State.Number("grav_1"));
            base.Begin();
        }

        protected override Vector3? Goal() => _goal;
        protected override Vector3 After() => _goal - From;
        protected override void Spring(Vector3 goal) => Body.Spring(goal, goal.Y + _height, _gravity, Category, -1f);
    }

    private class GoblinLeaps : StdJump
    {
        private const float Far = 30f, Strays = 5f, Within = 1.5f, Harm = 10f, Fastest = 10f, Leads = 1.5f, Sees = 0.4f, Over = 1.2f, Warns = 0.8f;
        private const string Burns = "Wounded_Fireball_GG";
        private Vector3? _first;
        private float _speed;
        private bool _touched;
        protected GoblinMemory Him => Mind.Goblin;

        protected virtual (float Height, float Time) Arc(float distance) => (Map(distance, 5f, 15f, 5.5f, 6.5f), 0.6f);

        public override void Begin()
        {
            (_first, _speed, _touched, Body.Touching) = (null, 0f, false, null);
            Body.Pounces = true;
            _first = Goal();
            base.Begin();
        }

        protected override Vector3? Goal()
        {
            if (Foe is not { } foe) return null;
            float time = _speed > 0f ? MathF.Min(Sees, foe.Position.DistanceTo(Body.Position) / _speed) : Arc(0f).Time;
            return foe.Position + (foe.Speed.LimitLength(Fastest) with { Y = 0f }) * time * Leads + Over * Vector3.Up;
        }

        protected override Vector3 After() => Foe is { } foe ? foe.Position - Body.Position : Ahead;

        protected override void Spring(Vector3 goal)
        {
            float Away(Vector3 to) => MathF.Min(Far, ((to - Body.Position) with { Y = 0f }).Length());
            var (height, time) = Arc(Foe is { } foe ? Away(foe.Position) : 0f);
            _speed = new Vector2(Away(goal), 4f * height).Length() / time;
            Body.Bound(goal, _first ?? goal, height, time, Far, Strays, Category);
        }

        protected override Word Aloft(Vector3 goal, float dt)
        {
            Him.Looms = Time < Warns;
            Touch();
            return Word.Stay;
        }

        public override void Glide(float dt)
        {
            base.Glide(dt);
            Touch();
        }

        private void Touch()
        {
            if (_touched || Foe is not { } foe || Body.Touching is not { } limb) return;
            if (Mind.World.Bone(Body, limb) is not { } bone || bone.Origin.DistanceTo(foe.Position) >= Within) return;
            _touched = true;
            Mind.World.Harms(Body, new Blow(Harm, Combat.Harm.Directed, foe.Position - Body.Position, Burns));
        }

        public override void End()
        {
            Body.Pounces = Him.Looms = false;
            Him.Leapt = 0f;
        }
    }

    private sealed class GoblinClears : GoblinLeaps
    {
        private const float High = 8f, Blind = 1e4f;
        private static readonly Vector3[] Places = [new(-215f, 0f, -13f), new(-180f, 0f, -13f), new(-144f, 0f, -13f)];

        protected override Vector3? Goal()
        {
            if (Foe is not { } foe) return null;
            var world = Mind.World;
            if (!world.Obstructed(From, foe.Position + High * Vector3.Up)) return foe.Position;
            var best = foe.Position;
            float least = float.MaxValue;
            foreach (var place in Places)
            {
                float cost = place.DistanceSquaredTo(foe.Position) + (world.Obstructed(place, foe.Position) ? Blind : 0f);
                if (cost < least) (least, best) = (cost, place);
            }
            return best;
        }
    }

    private sealed class GoblinCrosses : GoblinLeaps
    {
        private static readonly Vector3 Here = new(-265f, 0f, 155f), Yonder = new(-265f, 0f, 190f);

        protected override Vector3? Goal() => From.DistanceSquaredTo(Yonder) > From.DistanceSquaredTo(Here) ? Yonder : Here;
    }

    private sealed class GoblinBurns : GoblinLeaps
    {
        private const float Off_ = 1f, Soon = 0.5f, Sooner = 2f, Least = 0.4f, Longest = 6f;
        private Vector3? _middle;
        private bool _high;

        private bool Super => State.Number("fire_jump_is_super") != 0f;
        protected override bool Off => Super ? !Body.Charges(Category) : base.Off;

        protected override (float Height, float Time) Arc(float distance)
        {
            float Of(string what) => Map(distance, State.Number("fire_jump_dist_0"), State.Number("fire_jump_dist_1"), State.Number($"fire_jump_{what}_0"), State.Number($"fire_jump_{what}_1"));
            return (Of("height"), Of("time"));
        }

        protected override Vector3? Goal() => !Super ? base.Goal() : _middle ??= Foe is { } foe
            ? new Vector3(Math.Clamp(foe.Position.X, -270f, -260f), 1f, Math.Clamp(foe.Position.Z, 150f, 190f)) : null;

        protected override Word Down => Word.Melee1;

        protected override Word Aloft(Vector3 goal, float dt)
        {
            base.Aloft(goal, dt);
            float height = Mind.World.Ground(Body.Position) is { } ground ? Body.Position.Y - Body.Stature - ground : float.MaxValue;
            _high |= height > Off_;
            return Time > Longest || _high && Time > Least && height + Body.Speed.Y * dt < (Super ? Sooner : Soon) ? Word.Melee1 : Word.Stay;
        }
    }

    private sealed class GoblinFights : Step
    {
        private const float Walks = 2f, Near = 1f, Close = 0.75f, Blind = 0.25f, Settled = 0.5f;
        private float _blind;

        public override void Begin()
        {
            Mind.Goblin.Enter(2, State);
            _blind = 0f;
        }

        public override Word Advance(float dt)
        {
            var him = Mind.Goblin;
            if (Foe is not { } foe)
            {
                Body.Wait();
                return !Body.Health.Invulnerable ? Word.Recharge : Word.Failure;
            }
            if (Mind.Distance > Close * him.Melee.From) Body.Go(foe.Position, Walks, Near, dt);
            else Body.Wait();
            Body.Look(foe.Position, dt);
            if (!Body.Health.Invulnerable) return Word.Recharge;
            bool seen = Mind.Beholds(foe);
            if (!seen && (_blind += dt) > Blind) return Word.Jump2;
            return him.Gloats(foe) ? Word.Taunt : Chooses(him, foe, seen);
        }

        private Word Chooses(GoblinMemory him, Foe foe, bool seen)
        {
            float distance = Mind.Distance;
            bool climbs = foe.Clings && !foe.Swings;
            Word Any(List<Word> ways) => ways.Count == 0 ? Word.Stay : ways[Mind.World.Random.Next(ways.Count)];
            List<Word> fists = [Word.Melee1, Word.Melee2, Word.Melee3];
            if (distance <= him.Melee.From) return Any(fists);
            if (distance > him.Fire.To) return Time > Settled && seen && !climbs ? Word.Jump : Word.Stay;
            if (Time <= him.Thinks) return Word.Stay;
            var ways = distance <= him.Melee.To || distance < him.Dash && Mind.Chance < him.Dashes ? fists : [];
            if (distance >= him.Leap.From && distance <= him.Leap.To && him.Leapt > him.Pause && !climbs && seen) ways.Add(Word.Jump);
            if (distance >= him.Fire.From && distance <= him.Fire.To && seen) ways.Add(Word.Ranged);
            return Any(ways);
        }
    }

    private sealed class GoblinRages : Step
    {
        private const float Settled = 0.1f, Next = 0.15f;
        private const int Three = 3, Wary = 2;

        public override void Begin() => Mind.Goblin.Enter(3, State);

        public override Word Advance(float dt)
        {
            var him = Mind.Goblin;
            Body.Wait();
            if (Foe is { } eye) Body.Look(eye.Position, dt);
            if (!Body.Health.Invulnerable) return Word.Recharge;
            if (Time <= Settled || Foe is not { } foe) return Word.Stay;
            if (him.Gloats(foe))
            {
                him.Forget();
                return Word.Taunt;
            }
            if (him.Leaps == Three)
            {
                him.Forget();
                return Word.Jump2;
            }
            if (him.Leaps > 0)
            {
                if (Time <= Next) return Word.Stay;
                him.Leaps++;
                return Word.Jump1;
            }
            float distance = Mind.Distance;
            if (distance > him.Melee.From && Time <= him.Thinks) return Word.Stay;
            if (distance < him.Melee.To) return Word.Melee4 + Math.Min(2, Mind.World.Random.Next(4));
            if (distance >= him.Leap.From && distance <= him.Leap.To && !foe.Clings && him.Fireballs >= him.Enough)
            {
                him.Leaps++;
                return Word.Jump1;
            }
            if (foe.Swings && him.Fireballs >= Wary)
            {
                him.Fireballs = 0;
                return Word.Jump3;
            }
            if (distance < him.Fire.From || distance > him.Fire.To) return Word.Stay;
            him.Fireballs++;
            return Word.Ranged1;
        }
    }

    private sealed class GoblinThrows : Step
    {
        private const int Three = 3;

        public override Word Advance(float dt)
        {
            var him = Mind.Goblin;
            if (him.Fireballs >= Three)
            {
                him.Fireballs = 0;
                return Word.Ranged2;
            }
            him.Fireballs++;
            return Word.Ranged1;
        }
    }

    private sealed class GoblinMocks : Step
    {
        private const string Mocks = "Taunt";
        private const float Least = 2f;

        public override void Begin() => Body.Pose(Mocks);
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Body.Posing(Mocks)) return Word.Stay;
            Body.Wait();
            return Time > Least ? Word.Success : Word.Stay;
        }

        public override void End() => Mind.Goblin.Mocked();
    }

    private sealed class GoblinPants : Step
    {
        private const string Pants = "vulnerable", Falls = "KnockOut", Rises = "vulnerable_charging_state";
        private bool _over, _down;

        public override void Begin()
        {
            _over = false;
            _down = Mind.Goblin.Floored;
            Body.Pose(_down ? Falls : Pants);
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            var him = Mind.Goblin;
            if (_down)
            {
                if (Body.Posing(Falls)) return Word.Stay;
                if (!_over)
                {
                    _over = true;
                    Body.Pose(Pants, Rises);
                }
                return Body.Posing(Pants) ? Word.Stay : Over();
            }
            if (Body.Health.Invulnerable && !_over)
            {
                _over = true;
                Body.Unpose();
                him.Gathers = State.Number("vulnerable_counter_move_allowed") != 0f;
            }
            if (him.Provoked)
            {
                him.Provoked = false;
                him.Breathe();
                return Word.Melee3;
            }
            return !_over || Body.Posing(Pants) ? Word.Stay : Over();
        }

        private Word Over()
        {
            Mind.Goblin.Breathe();
            return Word.Recharge;
        }

        public override void End() => Mind.Goblin.Gathers = false;
    }

    private sealed class Readies : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait(State.Text("idle_als_category"));
            if (Foe is not { } foe) return Word.Failure;
            Body.Look(foe.Position, dt);
            return Mind._ready <= 0f && Mind.Beholds(foe) ? Word.Success : Word.Stay;
        }
    }

    private sealed class GoblinWaits(float least, float most, float near) : Step
    {
        private float _until;

        public override void Begin() => _until = Mathf.Lerp(least, most, Mind.Chance);

        public override Word Advance(float dt)
        {
            Body.Wait();
            if (near > 0f && Foe == null) return Word.Failure;
            return Mind.Distance <= near ? Word.Melee1 : Time > _until ? Word.Ranged : Word.Stay;
        }
    }

    private sealed class GoblinMinds : Step
    {
        private const float Near = 4f;

        public override Word Advance(float dt) => Mind.Distance > Near ? Word.Taunt : Word.Melee1;
    }

    static partial void AddGoblin()
    {
        Known[0x81] = () => new GoblinBurns();
        Known[0x82] = () => new GoblinThrows();
        Known[0x84] = () => new GoblinLeaps();
        Known[0x85] = () => new GoblinBounds();
        Known[0x86] = () => new GoblinRuns();
        Known[0x87] = () => new GoblinWaits(0.05f, 0.1f, 0f);
        Known[0x88] = () => new GoblinWaits(1f, 3f, 4f);
        Known[0x89] = () => new GoblinMinds();
        Known[0x8A] = () => new GoblinFights();
        Known[0x8B] = () => new GoblinClears();
        Known[0x8C] = () => new GoblinRages();
        Known[0x8D] = () => new GoblinCrosses();
        Known[0x8E] = () => new GoblinMocks();
        Known[0x8F] = () => new GoblinPants();
        Known[0x110] = () => new Readies();
    }
}
