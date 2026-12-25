using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private static readonly Vector3 Middle = new(477.5f, -82f, -1388f), Cage = new(21f, 17f, 21f), Hall = new(43f, 35f, 43f);
    private const float Deep = -101f;

    private static Vector3 Within(Vector3 place, Vector3 half, float wide, float high)
    {
        var most = half * new Vector3(wide, high, wide);
        return Middle + (place - Middle).Clamp(-most, most);
    }

    private sealed class BeetleMemory(Mind mind)
    {
        private const float Recovers = 12f;
        public Mind Mind { get; private set; } = mind;
        public void Into(Mind other)
        {
            Mind = other;
            Peril.Into(other);
        }

        public readonly Peril Peril = new(mind);
        private float _poise = 1f;
        public readonly Grudge Grudge = new(mind.Body);
        public ILoad? Mark;
        public int Charges;
        public bool Inside;
        public int Sweeps, Most;
        public float Kept;
        public (float May, float Must, float Mines, float Smoke) Drops = (0f, 1000f, 1f, 1f);
        public int Corner, Better;
        public float Stayed;
        public static readonly Vector3[] Corners = [.. new[] { new Vector3(1f, 0f, 1f), new(1f, 0f, -1f), new(-1f, 0f, -1f), new(-1f, 0f, 1f) }.Select(c => Middle + 0.75f * Cage * c + 10f * Vector3.Down)];

        public void Advance(float dt)
        {
            Peril.Advance(dt);
            _poise = MathF.Min(1f, _poise + dt / Recovers);
            Kept += dt;
            Stayed += dt;
            if (Mark is { Here: false }) Mark = null;
            if (Mind.Prey is { } foe) Look(foe);
            Mind.Body.Bottom = Deep;
        }

        private void Look(Foe foe)
        {
            const float Luck = 10f, Ahead = 0.5f, Behind = 50f * 50f;
            var body = Mind.Body;
            var soon = foe.Position + Ahead * foe.Speed;
            float best = 0f;
            for (int i = 0; i < Corners.Length; ++i)
            {
                float turned = (Corners[i] - body.Position).Normalized().Dot(body.Forward), back = Math.Clamp((turned + 1f) / (1f + MathF.Cos(Mathf.DegToRad(150f))), 0f, 1f);
                float worth = Luck * Mind.Chance + Corners[i].DistanceSquaredTo(soon) + Behind * back;
                if (worth > best) (best, Better) = (worth, i);
            }
        }

        public void Take()
        {
            if (Corner != Better) (Corner, Stayed) = (Better, 0f);
        }

        public Verdict Judge(in Blow blow, Timing when)
        {
            const float Reach = 15f, Shakes = 0.4f, Claws = 0.7f, Again = 0.5f;
            var body = Mind.Body;
            string attack = blow.By?.Name ?? "", reaction = blow.Reaction;
            bool Is(string name) => reaction.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (attack == "" && reaction == "") return Verdict.Lands;
            if (body.Steady || attack.Equals("Fd_Feed", StringComparison.OrdinalIgnoreCase)) return Verdict.Lost;
            if (Is("Grab2_By_Venom") && (body.Stance == Stance.Reeling || Mind.Distance <= Reach)) return Verdict.Lands;
            if (Grabs(attack, reaction)) return Mind.Counters("Dodge_Car", blow, when);
            if (Grudge.Due(0)) return Verdict.Lost;
            if (_poise < 0f || (_poise -= attack.Equals("Claw_3", StringComparison.OrdinalIgnoreCase) ? Claws : Shakes) > 0f) return Verdict.Lands;
            _poise = Again;
            return Mind.Topples("Big_Hit", when);
        }
    }

    private readonly BeetleMemory? _beetle;
    private BeetleMemory Beetle => _beetle!;

    static partial void AddBeetle()
    {
        Known[0x11] = () => new BeetleBombs();
        Known[0x12] = () => new BeetleDrops();
        Known[0x13] = () => new BeetleRounds();
        Known[0x17] = () => new BeetlePasses();
        Known[0x18] = () => new BeetleStalks();
        Known[0x19] = () => new BeetleReturns();
        Known[0x1B] = () => new BeetleCorners();
        Known[0x1C] = () => new BeetleCharges();
        Known[0x1D] = () => new BeetleFlees();
        Known[0x1F] = () => new BeetleRuns();
        Known[0x20] = () => new BeetleTurns();
        Known[0x21] = () => new BeetleBegins();
        Known[0x23] = () => new BeetleRushes();
        Known[0x25] = () => new BeetleThinks();
        Known[0x26] = () => new BeetleHides();
        Known[0x27] = () => new BeetleRests();
        Known[0x28] = () => new BeetleSweeps(false);
        Known[0x29] = () => new BeetleSweeps(true);
        Known[0x2A] = () => new BeetleWaits();
        Known[0x2B] = () => new BeetleWatches();
        Known[0x2C] = () => new BeetleHovers();
        Known[0x2D] = () => new BeetleForgives();
        Known[0x32] = () => new BeetleDodges();
        Known[0x37] = () => new BeetleMarks();
    }

    private abstract class BeetleStep : Step
    {
        protected BeetleMemory Him => Mind.Beetle;
        protected Foe? Prey => Mind.Prey;
        protected Vector3 Here => Body.Position;
        public override void Again() { }

        protected Vector3 Round(Vector3 place, float degrees, float far, float high) =>
            place + ((Here - place) with { Y = 0f }).Normalized().Rotated(Vector3.Up, Mathf.DegToRad(degrees)) * far + high * Vector3.Up;

        protected float Low(Foe foe) => MathF.Min(foe.Position.Y, (Mind.World.Ground(foe.Position) ?? foe.Position.Y) + foe.Stature);

        protected static float Off(Vector3 here, Foe foe, float from, float to) =>
            Geometry3D.GetClosestPointToSegment(here, foe.Position + from * foe.Speed, foe.Position + to * foe.Speed).DistanceTo(here);
    }

    private sealed class BeetleBegins : BeetleStep
    {
        public override Word Advance(float dt)
        {
            Him.Grudge.Minds(State);
            return Word.Success;
        }
    }

    private sealed class BeetleForgives : BeetleStep
    {
        public override void Begin() => Him.Grudge.Forgives((int)State.Number("RETALIATION") - 1);
        public override Word Advance(float dt) => Word.Success;
    }

    private sealed class BeetleRests : BeetleStep
    {
        private const float Least = 0.1f, Slow = 2f;

        public override Word Advance(float dt)
        {
            if (Prey is { } foe) Body.Regard(foe.Position);
            Body.Wait();
            return Time > Least && Body.Speed.Length() < Slow ? Word.Success : Word.Stay;
        }
    }

    private class BeetleWaits : BeetleStep
    {
        private const int Ways = 5;

        private Foe? Target => Him.Mark is { } mark ? new Foe(mark.Pose * mark.Middle, true) { Speed = Him.Peril.Speed } : Prey;

        public override void Begin() => Him.Grudge.Minds(State);

        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Target is not { } foe) return Word.Failure;
            Body.Regard(foe.Position);
            float off = Off(Here, foe, 0f, State.Number("time_ahead"));
            if (Him.Grudge.Due(0)) return Word.Retaliate1;
            if (Him.Grudge.Due(1)) return Word.Retaliate2;
            if (foe.Position.Y <= Deep || Time < State.Number("idle_time_min") || foe.Reeling) return Word.Stay;
            var ways = new List<Word>();
            for (int i = 0; i < Ways; ++i)
                if (off >= State.Number($"dist_range_{i + 1}_min") && off <= State.Number($"dist_range_{i + 1}_max")) ways.Add(Word.Ranged1 + i);
            if (ways.Count == 0) return Word.Stay;
            if (Him.Mark != null) Mind._aim = foe.Position;
            return ways[Mind.World.Random.Next(ways.Count)];
        }
    }

    private sealed class BeetleWatches : BeetleWaits
    {
        public override void Begin()
        {
            base.Begin();
            Him.Mark = null;
        }

        public override Word Advance(float dt)
        {
            var word = base.Advance(dt);
            return Him.Peril.Comes ? Word.Dodge : Him.Peril is { Load: not null, Stage: 1 } ? Word.Dodge2 : word;
        }
    }

    private sealed class BeetleHovers : BeetleWaits
    {
        private const float Fast = 5f, There = 0.2f;

        public override Word Advance(float dt)
        {
            var word = base.Advance(dt);
            var goal = Middle with { Y = Here.Y };
            Body.Fare(goal, MathF.Min(Fast, goal.DistanceTo(Here)), There, dt, true);
            if (Prey is { } foe) Body.Regard(foe.Position);
            return word;
        }
    }

    private sealed class BeetleMarks : BeetleStep
    {
        public override Word Advance(float dt) => (Him.Mark = Him.Peril.Load) != null ? Word.Success : Word.Failure;
    }

    private sealed class BeetleDodges : BeetleStep
    {
        public override void Begin()
        {
            if (Resumed) return;
            Body.Look(Him.Peril.Load != null ? Him.Peril.At : Prey?.Position ?? Here + Body.Forward, 1f);
            if (!Body.Dodge(State.Text("als_cat") is { Length: > 0 } named ? named : "Dodge_Car", Him.Peril.Aside + 0.02f * (Mind.Chance - 0.5f))) Body.Wait();
        }

        public override Word Advance(float dt) => Resumed ? Word.Failure : Word.Success;
    }

    private sealed class BeetleStalks : BeetleStep
    {
        private const float Lags = 0.75f, Rises = 2f, Sinks = 0.25f, Follows = 0.2f, Often = 1f, Back = 5f, Aside = 45f, Far = 8f, High = 3f, Least = 2f, Near = 20f, Afar = 40f;
        private Vector3 _place, _faces;
        private float _next, _side = 1f;

        public override void Begin()
        {
            if (Prey is { } foe) (_place, _faces) = (foe.Position, foe.Forward);
        }

        public override Word Advance(float dt)
        {
            if (Prey is not { } foe) return Word.Failure;
            float high = MathF.Max(Low(foe), Mathf.Lerp(_place.Y, foe.Position.Y, MathF.Min(1f, dt / (foe.Position.Y > _place.Y ? Rises : Sinks))));
            _place = Within((foe.Position - Lags * foe.Speed) with { Y = high }, Cage, 0.9f, 1.1f);
            _faces = Turned(_faces, foe.Forward, MathF.Min(1f, dt / Follows));
            if ((_next -= dt) <= 0f)
            {
                _next = Often;
                _side = ((Here - Back * Body.Forward - foe.Position) with { Y = 0f }).Cross(_faces).Y >= 0f ? -1f : 1f;
            }
            Body.Fare(Within(Round(_place, Aside * _side, Far, High), Hall, 0.9f, 0.45f), Map(Time, 1f, 3f, 30f, 40f), 0f, dt);
            var past = Within(Here + 30f * (Body.Forward with { Y = 0f }) + 8f * Vector3.Up, Hall, 0.65f, 0.45f);
            return Time > Least && past.DistanceTo(_place) is >= Near and <= Afar && !Mind.World.Obstructed(_place, past) ? Word.Success : Word.Stay;
        }

        private static Vector3 Turned(Vector3 from, Vector3 to, float share) => from.IsZeroApprox() || to.IsZeroApprox() || from.Dot(to) < -0.9999f ? to : from.Normalized().Slerp(to.Normalized(), share);
    }

    private sealed class BeetlePasses : BeetleStep
    {
        private const float Aims = 0.5f, Beyond = 30f, High = 7f, Fast = 30f, There = 5f, Least = 0.1f, Longer = 1f, Far = 25f, Ahead = 3f;
        private Vector3 _goal;

        public override void Begin() => _goal = Here;

        public override Word Advance(float dt)
        {
            if (Time < Aims && Prey is { } him) _goal = Within((him.Position with { Y = Low(him) }) + Beyond * (Body.Forward with { Y = 0f }) + High * Vector3.Up, Hall, 0.65f, 0.45f);
            Body.Fare(_goal, Fast, There, dt);
            if (Time <= Least) return Word.Stay;
            if (Prey is not { } foe) return Word.Failure;
            if (_goal.DistanceTo(Here) <= There) return Word.Success;
            if (Time <= Longer || ((foe.Position - Here) with { Y = 0f }).Length() <= Far) return Word.Stay;
            return Mind.World.Obstructed(foe.Position, Here + Ahead * Body.Forward) ? Word.Failure : Word.Success;
        }
    }

    private sealed class BeetleRuns() : Start("beetle_hit_and_run")
    {
        public override void Begin()
        {
            base.Begin();
            (Mind.Beetle.Charges, Mind.Beetle.Inside) = (0, State.Number("inside") != 0f);
            Mind.World.Calls(Body, "activate_charge_attack");
        }

        public override Word Watch() => Mind.Beetle.Charges >= State.Number("charge_count_max", 1e6f) ? Word.Success : Word.Stay;
        public override void End() => Mind.World.Calls(Body, "deactivate_charge_attack");
    }

    private sealed class BeetleCharges : BeetleStep
    {
        private const float Close = 20f, Touches = 2.5f, Harm = 10f, There = 0.5f, Least = 0.5f, Leads = 9f, Over = 1f, Soon = 1.5f;
        private bool _hit;
        private float _pace;

        public override void Begin() => (_hit, _pace) = (false, Body.Asked);

        public override Word Advance(float dt)
        {
            if (Resumed || Prey is not { } foe) return Word.Failure;
            var aim = Meets(foe);
            var way = aim - Here;
            if (way.Length() < Close) Body.Bladed = true;
            if (!_hit && foe.Position.DistanceTo(Here) < Touches)
            {
                _hit = true;
                Mind.World.Harms(Body, new Blow(Harm, Combat.Harm.Directed, Body.Forward, "KnockBack"));
            }
            var goal = Within((Here + Leads * (way with { Y = 0f }).Normalized()) with { Y = aim.Y + Over }, Him.Inside ? Cage : Hall, 1f, 1f);
            _pace = Map(Body.Forward.AngleTo(way.IsZeroApprox() ? Body.Forward : way.Normalized()), 0f, Mathf.Pi / 2f, 40f, 10f);
            Body.Fare(goal, _pace, There, dt);
            if (_hit) return Word.Success;
            if (Time <= Least) return Word.Stay;
            return goal.DistanceTo(Here) <= There || (goal - Here).Dot(Body.Forward) < 0f ? Word.Failure : Word.Stay;
        }

        private Vector3 Meets(Foe foe)
        {
            const float Falls = 9.8f;
            float speed = Body.Speed.Length();
            speed = Mathf.Lerp(speed, _pace, 0.5f);
            var gap = foe.Position - Here;
            float a = foe.Speed.LengthSquared() - speed * speed, b = 2f * gap.Dot(foe.Speed), c = gap.LengthSquared(), root = b * b - 4f * a * c, time = Soon;
            if (MathF.Abs(a) > 1e-4f && root >= 0f)
            {
                root = MathF.Sqrt(root);
                var (first, last) = ((-b - root) / (2f * a), (-b + root) / (2f * a));
                if (first > last) (first, last) = (last, first);
                if (last >= 0f) time = MathF.Min(Soon, first >= 0f ? first : last);
            }
            var aim = foe.Position + foe.Speed * time + 0.5f * Falls * time * time * Vector3.Down;
            float low = (Mind.World.Ground(foe.Position) ?? foe.Position.Y) + foe.Stature;
            return aim with { Y = MathF.Max(aim.Y, low) };
        }

        public override void End()
        {
            Body.Bladed = false;
            Him.Charges++;
        }
    }

    private sealed class BeetleFlees : BeetleStep
    {
        private const float Fast = 30f, There = 8f, Aims = 1f, Least = 0.2f, Far = 30f, Ahead = 10f, Further = 5f, High = 3f;
        private Vector3 _goal;

        public override void Begin() => _goal = Here;

        public override Word Advance(float dt)
        {
            if (Time < Aims && Prey is { } him)
            {
                var way = (Here + Ahead * Body.Forward - him.Position) with { Y = 0f };
                float off = way.Length();
                _goal = Within(him.Position + way * (MathF.Max(Far, off + Further) / MathF.Max(0.01f, off)) + High * Vector3.Up, Him.Inside ? Cage : Hall, 0.9f, 0.8f);
            }
            Body.Fare(_goal, Fast, There, dt);
            if (Time <= Least) return Word.Stay;
            if (_goal.DistanceTo(Here) <= There) return Word.Success;
            if (Prey is not { } foe) return Word.Failure;
            return ((foe.Position - Here) with { Y = 0f }).Length() > Far ? Word.Success : Word.Stay;
        }
    }

    private sealed class BeetleTurns : BeetleStep
    {
        private const float Soon = 0.25f, Aside = 45f, Far = 25f, High = 6f, Fast = 25f, Near = 15f;
        private float _side, _lasts;

        public override void Begin() => (_side, _lasts) = (Mind.World.Random.Next(2) == 0 ? 1f : -1f, 0.5f + Mind.Chance + Mind.Chance);

        public override Word Advance(float dt)
        {
            if (Prey is { } him)
                Body.Fare(Within(Round(Within(him.Position + Soon * him.Speed, Cage, 0.9f, 1.1f), Aside * _side, Far, High), Him.Inside ? Cage : Hall, 0.9f, 1f), Fast, 0f, dt);
            if (Time <= _lasts) return Word.Stay;
            return Prey is not { } foe ? Word.Failure : foe.Position.DistanceTo(Here) > Near ? Word.Success : Word.Stay;
        }
    }

    private sealed class BeetleRushes : Strike
    {
        private const float Close = 0.25f;

        public override void Glide(float dt)
        {
            if (Mind.Prey is not { } foe) return;
            var goal = foe.Position with { Y = MathF.Max(foe.Position.Y, Deep) };
            float left = goal.DistanceTo(Body.Position);
            Body.Drift(goal, left <= Close ? 0f : Eased(15f, 15f, 0.5f, 5f, left), dt);
            Body.Regard(goal);
        }
    }

    private class BeetleBombs() : Start("beetle_bomber_attack")
    {
        protected override bool Blocks => false;

        public override void Begin()
        {
            base.Begin();
            Mind.Beetle.Drops = (State.Number("timer_can"), State.Number("timer_must", 1e5f), State.Number("weight_mine", 1f), State.Number("weight_smoke", 1f));
        }
    }

    private sealed class BeetleDrops : BeetleStep
    {
        private const float Bends = 0.65f, Before = -0.5f, After = 1.5f, Soon = 1f, Lately = -0.25f, Near = 10f;

        public override void Begin() => Him.Kept = 0f;

        public override Word Advance(float dt)
        {
            if (Him.Peril.Comes) return Word.Dodge;
            if (!Now) return Word.Stay;
            return Mind.Chance * Him.Drops.Smoke >= Mind.Chance * Him.Drops.Mines ? Word.Ranged2 : Word.Ranged1;
        }

        private bool Now
        {
            get
            {
                if (Him.Kept < Him.Drops.May) return false;
                if (Him.Kept >= Him.Drops.Must) return true;
                if (Prey is not { } foe) return false;
                var way = Body.Speed.Lerp(Body.Told * Body.Asked, Bends);
                Vector3 from = (Here + Before * way) with { Y = foe.Position.Y }, to = (Here + After * way) with { Y = foe.Position.Y };
                foreach (float when in new[] { 0f, Soon, Lately })
                    if ((foe.Position + when * foe.Speed) is var place && Geometry3D.GetClosestPointToSegment(place, from, to).DistanceTo(place) < Near) return true;
                return false;
            }
        }
    }

    private sealed class BeetleRounds : BeetleStep
    {
        private const float Reach = 25f, Slack = 5f, Near = 10f, There = 0.5f;
        private const int Least = 2, Most = 6;
        private static readonly float Wide = Mathf.Lerp(Cage.X, Hall.X, 0.75f);
        private static readonly Vector3[] Places = [.. new[] { (0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1) }.Select(p => Middle + Wide * new Vector3(p.Item1, 0f, p.Item2))];
        private int _place, _step, _passed;
        private float _high = 5f, _next;
        public override bool Moves => true;

        public override void Begin()
        {
            var soon = Here + Body.Speed;
            int near = 0;
            for (int i = 1; i < Places.Length; ++i) if (Places[i].DistanceSquaredTo(soon) <= Places[near].DistanceSquaredTo(soon)) near = i;
            _place = near;
            if (near % 2 == 1) _place = Before(Next(near, -1)) > Before(Next(near, 1)) ? Next(near, -1) : Next(near, 1);
            _step = Prey is { } foe && foe.Position.DistanceSquaredTo(Places[Next(near, 1)]) > foe.Position.DistanceSquaredTo(Places[Next(near, -1)]) ? -1 : 1;
            _passed = 1;
        }

        private static int Next(int place, int step) => (place + step + Places.Length) % Places.Length;
        private float Before(int place) => (Places[place] - Here).Normalized().Dot(Body.Forward);

        private Vector3 At(Foe foe) => _place < 0 ? Middle + ((foe.Position - Middle) with { Y = 0f }).LimitLength(Reach) : Places[_place] + ((foe.Position - Places[_place]) with { Y = 0f }).LimitLength(Slack);

        public override Word Advance(float dt)
        {
            if (Prey is not { } foe) return Word.Success;
            if (((At(foe) - Here) with { Y = 0f }).Length() < Near)
            {
                if (_place < 0) return Word.Success;
                Goes(foe);
            }
            if ((_next -= dt) < 0f) (_high, _next) = (Mathf.Lerp(6f, 10f, Mind.Chance), Mathf.Lerp(1.5f, 3f, Mind.Chance));
            var goal = Within(At(foe) with { Y = foe.Position.Y + _high }, Hall, 0.9f, 0.7f);
            var flat = foe with { Speed = foe.Speed with { Y = 0f } };
            Body.Fare(goal, Eased(0f, 10f, 30f, 30f, Off(Here with { Y = foe.Position.Y }, flat, 0.25f, 1f)), There, dt, true);
            return Word.Stay;
        }

        private void Goes(Foe foe)
        {
            _passed++;
            var gap = foe.Position - Middle;
            bool out_ = MathF.Abs(gap.X) >= Cage.X || gap.Y >= Hall.Y || MathF.Abs(gap.Z) >= Cage.Z;
            bool on = _place % 2 == 1 || _passed <= Least || _passed <= Most && out_ && (foe.Position - Here).Dot(Body.Forward) >= 0f;
            _place = on ? Next(_place, _step) : -1;
        }
    }

    private sealed class BeetleReturns : BeetleStep
    {
        public override Word Advance(float dt)
        {
            float high = State.Number("height", 8f), near = State.Number("radius", 8f);
            var goal = Middle with { Y = high > 0f ? Deep + high : Here.Y };
            Body.Fare(goal, State.Number("speed", 20f), near, dt);
            return goal.DistanceTo(Here) <= near ? Word.Success : Word.Stay;
        }
    }

    private sealed class BeetleCorners : BeetleBombs
    {
        private const float Often = 1.5f, Aims = 5f, There = 6f;
        private float _next;
        protected override bool Blocks => true;
        private Vector3 Goal => BeetleMemory.Corners[Mind.Beetle.Corner];

        public override void Begin()
        {
            base.Begin();
            _next = Often;
            Mind.Beetle.Take();
        }

        public override void Guide(float dt)
        {
            if (Time < Aims && (_next -= dt) < 0f && Mind.Beetle.Better != Mind.Beetle.Corner)
            {
                _next = Often;
                Mind.Beetle.Take();
            }
            Body.Fare(Goal, Map(Goal.DistanceSquaredTo(Body.Position), 100f, 1600f, 15f, 40f), There, dt);
        }

        public override Word Watch()
        {
            Guide((float)(1.0 / Engine.PhysicsTicksPerSecond));
            return Goal.DistanceTo(Body.Position) <= There ? Word.Success : Word.Stay;
        }
    }

    private sealed class BeetleHides : BeetleStep
    {
        private const float Slow = 2f, There = 1f, Close = 5f, Level = 2f, Near = 20f, Least = 5f;

        public override Word Advance(float dt)
        {
            Body.Fare(BeetleMemory.Corners[Him.Corner], Slow, There, dt);
            Body.Regard(Middle with { Y = Here.Y });
            if (Prey is not { } foe) return Word.Failure;
            var gap = foe.Position - Here;
            float flat = (gap with { Y = 0f }).Length();
            if (flat < Close && MathF.Abs(gap.Y) < Level) return Word.Melee1;
            return flat < Near && Him.Better != Him.Corner && Him.Stayed > Least ? Word.Success : Word.Ranged1;
        }
    }

    private sealed class BeetleSweeps(bool corner) : Start("beetle_smart_sweep_attack")
    {
        private const float Fast = 5f, There = 0.2f;
        private const int Usual = 4;

        public override void Begin()
        {
            base.Begin();
            (Mind.Beetle.Sweeps, Mind.Beetle.Most) = (0, State.Number("sweep_max") is > 0f and var most ? (int)most : Usual);
        }

        public override void Guide(float dt)
        {
            if (Mind._marks.Contains("ATTACK_BEGIN")) Mind.World.Calls(Body, "laser_sweep_attack_begin_callback");
            if (Mind._marks.Contains("ATTACK_END")) Mind.World.Calls(Body, "laser_sweep_attack_end_callback");
            if (Mind.Prey is not { } foe) return;
            var here = Body.Position;
            var goal = (corner ? BeetleMemory.Corners[Mind.Beetle.Corner] : Middle) with { Y = here.Y };
            Body.Fare(goal, MathF.Min(Fast, goal.DistanceTo(here)), There, dt, true);
            Body.Regard(corner ? foe.Position.Lerp(Middle, 0.5f) with { Y = here.Y } : foe.Position);
        }

        public override Word Watch()
        {
            Guide((float)(1.0 / Engine.PhysicsTicksPerSecond));
            return Resumed ? Word.Failure : Mind.Beetle.Sweeps > Mind.Beetle.Most ? Word.Success : Word.Stay;
        }

        public override void End()
        {
            Mind.World.Calls(Body, "laser_sweep_attack_end_callback");
            if (State.Number("RETALIATION") is > 0f and var which) Mind.Beetle.Grudge.Forgives((int)which - 1);
        }
    }

    private sealed class BeetleThinks : BeetleStep
    {
        private const float Spares = 0.3f, Near = 8f;

        public override Word Advance(float dt)
        {
            if (Resumed || Prey is not { } foe) return Word.Failure;
            if (Time < Spares && foe.Reeling) return Word.Stay;
            if (Him.Sweeps >= 2 && ((foe.Position - Here) with { Y = 0f }).Length() < Near) return Word.Failure;
            return Word.Ranged1 + Math.Min(2, Him.Sweeps++);
        }
    }
}
