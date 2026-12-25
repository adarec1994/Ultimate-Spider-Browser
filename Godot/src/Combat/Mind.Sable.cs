using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private static class Crossing
    {
        private readonly record struct Patch(float Left, float Back, float Right, float Front, Vector3[] Spots)
        {
            public bool Holds(Vector3 at) => at.X >= Left && at.X <= Right && at.Z >= Back && at.Z <= Front;
        }

        private const float Straight = 4f, Across = 5000f, Never = 1e6f, High = 7f;
        private const int Good = 13;
        private static readonly Patch[] Patches =
        [
            Cut(-501f, 1029f, -489f, 1041f, true), Cut(-505f, 950f, -484f, 1029f), Cut(-505f, 1041f, -482f, 1110f), Cut(-615f, 1023f, -501f, 1050f),
            Cut(-489f, 1021f, -415f, 1050f), Cut(-615f, 1048f, -566f, 1075f), Cut(-549f, 1048f, -520f, 1066f, true), Cut(-530f, 1065f, -500f, 1100f, true),
            Cut(-465f, 1040f, -415f, 1080f, true), Cut(-470f, 1000f, -442f, 1030f, true), Cut(-490f, 950f, -445f, 995f), Cut(-518f, 985f, -500f, 1005f, true),
            Cut(-577f, 1000f, -523f, 1030f), Cut(-486f, 1098f, -464f, 1112f, true), Cut(-425f, 1000f, -415f, 1022f, true), Cut(-535f, 950f, -504f, 956f, true),
            Cut(-620f, 1000f, -593f, 1024f, true)
        ];
        private static readonly int[] By = [-1, 0, 0, 0, 0, 3, 3, 2, 4, 4, 1, 1, 3, 2, 4, 1, 3];
        private static readonly Vector3[] Ways = [new(-486f, 0f, 1107f), new(-418f, 0f, 1024f), new(-502f, 0f, 952f), new(-610f, 0f, 1035f)];

        private static Patch Cut(float left, float back, float right, float front, bool single = false)
        {
            const float Edge = 5f, Apart = 10f;
            var middle = new Vector3(0.5f * (left + right), 0f, 0.5f * (back + front));
            float wide = right - left, deep = front - back;
            if (single) return new(left, back, right, front, [middle]);
            int count = 1 + (int)((MathF.Max(wide, deep) - Edge) / Apart);
            return new(left, back, right, front, [.. Enumerable.Range(0, count).Select(i => wide <= deep ? middle with { Z = back + Edge + i * Apart } : middle with { X = left + Edge + i * Apart })]);
        }

        public static Vector3 Within(Vector3 at) => new(Math.Clamp(at.X, -610f, -420f), at.Y, Math.Clamp(at.Z, 950f, 1110f));

        public static int On(Vector3 at, int before = -1) => before >= 0 && Patches[before].Holds(at) ? before : Array.FindIndex(Patches, p => p.Holds(at));
        public static bool Stands(Vector3 at) => On(at) is >= 0 and < Good;

        public static bool Above(Foe foe) => foe.Clings || foe.Position.Y > High;

        private static int Next(int from, int to) => from == to || from < 0 || to < 0 ? from : By[to] == from ? to : from == 0 ? By[to] : By[from];

        private static float Aside(Vector3 from, Vector3 to) => MathF.Min(MathF.Abs(from.X - to.X), MathF.Abs(from.Z - to.Z)) > Straight ? Across : 0f;

        private static Vector3 Spot(Vector3 from, Vector3 to, int patch, float reach)
        {
            if (patch < 0) return from;
            if (patch >= Good) return Ways[patch - Good] with { Y = from.Y };
            var best = from;
            float least = Never;
            bool found = false;
            foreach (var spot in Patches[patch].Spots)
            {
                float cost = spot.DistanceSquaredTo(to) + Aside(from, spot), far = spot.DistanceSquaredTo(from);
                if (cost >= least || found && far >= reach * reach) continue;
                (least, best, found) = (cost + MathF.Max(0f, far - reach * reach), spot, true);
            }
            return best;
        }

        public static Vector3 Back(Vector3 from, int patch)
        {
            if (patch < Good) return Spot(from, from, patch, 20f);
            var way = Spot(from, from, patch, 20f);
            return ((way - from) with { Y = 0f }).LengthSquared() > 2.25f ? way : Spot(from, from, By[patch], 20f);
        }

        public static Vector3 After(Vector3 from, int here, Vector3 him, int there) => Spot(from, him, Next(here, there), 20f);

        public static Vector3 Off(Vector3 from, Vector3 him, int here, float far, float least)
        {
            var best = from;
            float cheapest = Never;
            int patch = On(from, here);
            var way = (him - from).Normalized();
            for (int i = 0; i < Patches.Length; ++i)
            {
                if (patch < 0 || i != patch && By[i] != patch && By[patch] != i) continue;
                foreach (var spot in Patches[i].Spots)
                {
                    float gap = spot.DistanceSquaredTo(him);
                    if (gap < least * least) continue;
                    float cost = MathF.Abs(far * far - gap), along = (spot - from).Normalized().Dot(way);
                    cost = (along < 0f ? (1f + 0.5f * along) * cost : 0.2f * along * far * far + cost) + Aside(from, spot);
                    if (cost < cheapest) (cheapest, best) = (cost, spot);
                }
            }
            return best;
        }
    }

    private static class Bridge
    {
        private const float High = 45f, Never = 1e7f;
        private static readonly (float Low, float High, float Middle)[] Lanes =
            [(-160f, -157f, -158.5f), (-173f, -161f, -167f), (-187f, -174f, -180.5f), (-192f, -188f, -190f)];
        private static readonly float[] Places = [-274f, -302f, -329f, -356f, -384f, -410f, -439f, -467f, -493f, -512f];

        public static Vector3 Within(Vector3 at) => at with { Z = Math.Clamp(at.Z, Lanes[3].Middle, Lanes[0].Middle) };

        public static int On(Vector3 at, int before)
        {
            bool Holds(int lane) => at.Z >= Lanes[lane].Low && at.Z <= Lanes[lane].High;
            if (before is >= 0 and < 4 && Holds(before)) return before;
            for (int i = 0; i < Lanes.Length; ++i) if (Holds(i)) return i;
            return before;
        }

        public static bool Above(Foe foe) => foe.Clings || foe.Position.Y > High;

        private static float Place(float x) => Places.MinBy(p => MathF.Abs(p - x));

        public static Vector3 Off(Vector3 from, int lane) => lane is 0 or 3 ? new(Place(from.X), from.Y, Lanes[lane == 3 ? 2 : 1].Middle) : from;

        public static Vector3 Next(Vector3 start, int here, int there)
        {
            const float Near = 3f;
            if (here is not (1 or 2) && here is not (0 or 3)) return start;
            if (here is 0 or 3)
            {
                var off = Off(start, here);
                var edge = off with { Z = Lanes[here].Middle };
                return edge.DistanceTo(start) > Near ? edge : off;
            }
            int side = there < here ? 1 : 2;
            return here == side ? new(Place(start.X), start.Y, Lanes[side == 2 ? 3 : 0].Middle) : start with { Z = Lanes[side].Middle };
        }

        public static Vector3 Away(Vector3 start, Vector3 him, float far, float most, Vector3 home, float reach)
        {
            var best = start;
            float least = Never;
            var way = (him - start).Normalized();
            foreach (var lane in Lanes)
            {
                foreach (float x in Places)
                {
                    var spot = new Vector3(x, start.Y, lane.Middle);
                    if (spot.DistanceSquaredTo(home) > reach * reach) continue;
                    float cost = MathF.Abs(far * far - spot.DistanceSquaredTo(him)), along = (spot - start).Normalized().Dot(way);
                    cost = along < 0f ? (1f + 0.5f * along) * cost : along * far * far + cost;
                    if (cost < least) (least, best) = (cost, spot);
                }
            }
            return (best - start).LengthSquared() > most * most ? start + most * (best - start).Normalized() : best;
        }
    }

    private sealed class SableMemory(Mind first)
    {
        private const float Same = 0.5f, Lets = 0.25f, Watches = 2f, Repays = 5f, Tells = 1.5f;
        public Mind Mind { get; private set; } = first;
        public void Into(Mind other)
        {
            Mind = other;
            _peril.Into(other);
        }

        private static readonly string[] Tentacles = ["Tentacle_1", "Tentacle_2", "Tentacle_3", "Tentacle_4", "Tentacle_5", "Tentacle_Step_1", "Jump_Tentacle"];
        private readonly Peril _peril = new(first);
        public float Nerve, Spares;
        public Vector3 Goal = first.Body.Position;
        public bool Wary;
        public float Weight = 1f;
        public int Here = -1, There = -1;
        public Vector3 Seen;
        public bool Spans { get; private set; }
        public float Pause = 0.5f, Shoots = -1f, Springs = -1f, Counts = -1f;
        public int Shots;
        public float Hurt { get; private set; }
        public float Owes = -1f;
        public bool Repaying;
        public Temper Temper;
        public float Until;
        private float _wary, _since = 1000f, _calm = -1f, _poise = 1f, _recovers = 10f;
        private string _last = "";
        private int _free = 2;
        public int Hits { get; private set; }

        public void Advance(float dt)
        {
            _since += dt;
            Nerve -= dt;
            Spares -= dt;
            Hurt += dt;
            if (Owes >= 0f) Owes -= dt;
            if (Shoots >= 0f) Shoots -= dt;
            if (Temper != Temper.Away && Springs >= 0f) Springs -= dt;
            if (Counts > 0f && (Counts -= dt) <= 0f) Shots = 0;
            if (Temper != Temper.Near && Until >= 0f) Until -= dt;
            if (Mind._foe is { } foe)
            {
                if (foe.Reeling || !foe.Standing) Spares = Lets;
                There = Spans ? Bridge.On(foe.Position, There) : Crossing.On(foe.Position, There);
                if (There >= 0) Seen = foe.Position;
            }
            if (Spans)
            {
                Mind.Body.Position = Bridge.Within(Mind.Body.Position);
                Here = Bridge.On(Mind.Body.Position, Here);
            }
            else if (Crossing.On(Mind.Body.Position, Here) is >= 0 and var here) Here = here;
            _peril.Advance(dt);
            if (_wary > 0f) _wary -= dt;
            else if (Wary = _peril.Stage is 1 or 2) _wary = Watches;
            if ((_calm -= dt) <= 0f) (Hits, _calm) = (0, Mind.Number("attacked_count_recover_time", 2f));
            if (_poise < 1f && (_poise = MathF.Min(1f, _poise + dt / _recovers)) >= 1f) _recovers += 1f;
            _tells -= dt;
            if (Looms = Spans && _tells <= 0f && Hits >= Mind.Number("attacked_count_block", 6f)) _tells = Tells;
        }

        public void Arrive(bool bridge)
        {
            Spans = bridge;
            if (bridge) _free = 0;
        }

        public void Settle()
        {
            Repaying = false;
            Goal = Within(Home.At);
            Mind.Note("in_ranged_attack", 0f);
        }

        public Vector3 Within(Vector3 at) => Spans ? Bridge.Within(at) : Crossing.Within(at);
        public bool Above(Foe foe) => Spans ? Bridge.Above(foe) : Crossing.Above(foe);
        public (Vector3 At, float Radius) Home => Mind.Body.Leash ?? (Mind.Body.Position, 0f);
        public void Forgives() => Hits = 0;

        public bool Looms { get; private set; }
        private float _tells;

        private string Way(string attack, float left, float right)
        {
            float draw = Mind.Chance;
            if (Tentacles.Contains(attack, StringComparer.OrdinalIgnoreCase)) (left, right) = (0.5f, 1f);
            return draw < left ? "DodgeRollLeft_Category" : draw < right ? "DodgeRollRight_Category" : "DodgeFlipBack_Category";
        }

        private static float Shakes(string attack) => attack.ToLowerInvariant() switch
        {
            "tentacle_1" or "tentacle_step_1" => 0.4f,
            "tentacle_2" or "tentacle_3" or "tentacle_4" or "tentacle_5" => 0.5f,
            "jump_tentacle" => 0.6f,
            "claw_3" => 0.8f,
            _ => 0.3f
        };

        public Verdict Judge(in Blow blow, Timing when)
        {
            if (blow.By == null && blow.Reaction == "") return Verdict.Lands;
            var verdict = Weigh(blow, when);
            if (_free > 0) _free--;
            return verdict;
        }

        private Verdict Weigh(in Blow blow, Timing when)
        {
            var body = Mind.Body;
            string attack = blow.By?.Name ?? "", reaction = blow.Reaction;
            if (reaction.Equals("Wounded_Car", StringComparison.OrdinalIgnoreCase))
            {
                if (Mind.Chance <= 0.25f && _free == 0) return Verdict.Lands;
                return Mind.Counters(Mind.Chance >= 0.5f ? "DodgeRollRight_Category" : "DodgeRollLeft_Category", blow, when);
            }
            if (reaction.Equals("Fd_Feed_Close_By_Ven", StringComparison.OrdinalIgnoreCase)) return Verdict.Lands;
            var verdict = Repaying ? Verdict.Lost : Verdict.Lands;
            bool another = _since > Same || attack != _last;
            int blocks = (int)Mind.Number("attacked_count_block", 6f);
            if (another)
            {
                if (Hits + 1 == blocks) Mind.World.Tells(body, "raise:SABLE_BLOCKS");
                if (_free == 0 && Hits < Mind.Number("attacked_count_max", 8f)) Hits++;
                (_last, _since) = (attack, 0f);
            }
            _calm = Mind.Number("attacked_count_recover_time_initial", 2f);
            if (verdict == Verdict.Lands)
            {
                bool grabs = Grabs(attack, reaction);
                if (!grabs && Hits >= Mind.Number("attacked_count_counter", 8f))
                {
                    Mind.World.Tells(body, "raise:SABLE_RETALIATES");
                    Owes = Repays;
                    return Mind.Counters(Spans ? "Block" : Way(attack, 0.4f, 0.8f), blow, when);
                }
                if (grabs || _free > 0 || Hits >= blocks) return Mind.Counters(grabs ? "DodgeRight_Category" : Way(attack, 0.25f, 0.5f), blow, when);
            }
            if (!another) return verdict;
            if (!Spans && (_poise -= Shakes(attack)) < 0f)
            {
                (_poise, _recovers) = (1f, 10f);
                return verdict | Mind.Topples("wounded_physics", when);
            }
            if (verdict == Verdict.Lands) Hurt = 0f;
            return body.Airborne ? verdict | Mind.Topples($"AirHit{1 + Mind.World.Random.Next(3)}_Category", when) : verdict;
        }
    }

    private readonly SableMemory? _sable;
    private SableMemory Sable => _sable!;

    private abstract class SableStep : Step
    {
        protected SableMemory Her => Mind.Sable;
        public override void Again() { }
    }

    private abstract class SableJump : StdJump
    {
        private bool _touched;
        protected SableMemory Her => Mind.Sable;
        protected override Vector3? Goal() => Her.Within(Her.Goal);

        public override void Begin()
        {
            (_touched, Body.Touching) = (false, null);
            base.Begin();
        }

        protected void Touch(Foe foe, float points, float reach)
        {
            if (_touched || Body.Touching is not { } limb) return;
            if (Mind.World.Bone(Body, limb) is not { } bone || bone.Origin.DistanceTo(foe.Position) >= State.Number("damage_to_dist", reach)) return;
            _touched = true;
            Mind.World.Harms(Body, new Blow(State.Number("damage_pts", points), Harm.Directed, foe.Position - Body.Position, State.Text("react_cat")));
        }
    }

    private enum Temper { Nothing, Away, Near, Striking }

    private sealed class SableFlips : SableJump
    {
        protected override Vector3 After() => Body.Forward;
    }

    private sealed class SableLeaps : SableJump
    {
        protected override Vector3 After() => From - Her.Goal;
    }

    private sealed class SableStands : SableStep
    {
        private const float Ahead = 0.25f, Fastest = 10f, Blind = 2f, Kicks = 4f, Springs = 10f, Often = 5f;
        private float _blind;

        public override void Begin() => (Her.Nerve, _blind) = (2f + 1.5f * Mind.Chance, 0f);

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            if (Foe is not { } foe) return Word.Failure;
            var soon = Crossing.Within(foe.Position + foe.Speed.LimitLength(Fastest) * Ahead);
            Body.Look(soon, dt);
            if (!Crossing.Stands(Body.Position))
            {
                Her.Goal = Crossing.Back(Body.Position, Her.Here);
                return Word.Jump;
            }
            if (Her.Spares > 0f) return Word.Stay;
            if (Her.Wary) return Parts();
            if (Mind.World.Obstructed(Body.Position, foe.Position)) return (_blind = MathF.Min(_blind, Blind) + dt) > Blind ? Word.Chase : Word.Stay;
            if (!Crossing.Above(foe))
            {
                _blind = 0f;
                float distance = soon.DistanceTo(Body.Position);
                if (distance <= Mind.Number("range_close_extent", 5f) && Her.Nerve >= 0f) return Strikes(distance);
                if (distance <= Mind.Number("range_flee_extent", 10f)) return Parts();
                if (distance <= Mind.Number("range_medium_extent", 20f) || distance <= Mind.Number("range_ideal_extent", 35f)) return Word.Ranged1;
            }
            return Mind.Chance >= 0.25f ? Word.Ranged3 : Word.Ranged1;
        }

        private Word Parts() => Her.Nerve > 0f && !Her.Wary ? Word.Ranged1 : Word.FleeNear;

        private Word Strikes(float distance)
        {
            if (distance >= Kicks) return distance >= Springs ? Parts() : Word.Melee6;
            if (Her.Hits > Often) return Word.Melee7;
            return Mind.Chance switch { < 0.2f => Word.Melee1, < 0.4f => Word.Melee2, < 0.6f => Word.Melee3, < 0.8f => Word.Melee4, < 0.95f => Word.Melee7, _ => Word.Melee5 };
        }
    }

    private sealed class SableParts : SableStep
    {
        private const float Near = 3.5f, Strays = 3f;

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            if (Foe is not { } foe) return Word.Success;
            var here = Body.Position;
            var him = Her.Wary ? here + 0.5f * Vector3.Right : foe.Position with { Y = here.Y };
            Her.Wary = false;
            float distance = him.DistanceTo(here), close = State.Number("too_close_dist", 20f), far = State.Number("too_far_dist", 40f);
            if (distance < Near) return Word.Melee;
            if (distance >= close && distance <= far && !Mind.World.Obstructed(here, foe.Position)) return Word.Success;
            float middle = 0.5f * MathF.Abs(far - close) + close;
            float Stray() => Strays * (2f * Mind.Chance - 1f);
            Her.Goal = Crossing.Off(here, him, Her.Here, middle, middle - Strays) + new Vector3(Stray(), 0f, Stray());
            var way = Her.Goal - here;
            if (Crossing.On(Her.Goal, Her.Here) == Her.Here && way.Length() <= Near) return Word.Success;
            return way.Dot(Body.Forward) >= 0f ? Word.FleeNear1 : Word.FleeNear2;
        }
    }

    private sealed class SableRuns : Step
    {
        private float _left;
        private Vector3 _eye;

        public override void Begin()
        {
            _left = State.Number("duration", 1f);
            _eye = State.Number("face_target", 1f) != 0f && Foe is { } foe ? foe.Position : Mind.Sable.Goal;
            if (State.Number("reverse_facing") != 0f) _eye = 2f * Body.Position - _eye;
            var chain = Mind._next;
            Mind._next = null;
            if (chain != null) Body.Show(chain.Hits[0].Name);
        }

        public override void Again() { }
        public override bool Moves => true;

        public override Word Advance(float dt)
        {
            Body.Look(_eye, dt);
            return (_left -= dt) < 0f ? Word.Success : Word.Stay;
        }
    }

    private sealed class SableHunts : SableStep
    {
        private const float Close = 3f, Reach = 20f;

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            if (Foe is not { } foe || !Mind.World.Obstructed(Body.Position, foe.Position)) return Word.Success;
            var here = Body.Position;
            if (!Crossing.Stands(here))
            {
                Her.Goal = Crossing.Back(here, Her.Here);
                return Word.Chase;
            }
            if (Crossing.Above(foe)) return Word.Success;
            var to = Crossing.After(here, Her.Here, Her.Seen, Her.There);
            var way = (to - here) with { Y = 0f };
            if (way.Length() <= Close) return Word.Stay;
            Her.Goal = way.Length() <= Reach ? to : here + Reach * way.Normalized();
            return Word.Chase;
        }
    }

    private sealed class SableCircles : SableStep
    {
        public override void Begin()
        {
            if (Foe is not { } foe) return;
            var here = Body.Position;
            var side = ((here - foe.Position) with { Y = 0f }).Normalized().Cross(Vector3.Up);
            float least = State.Number("strafe_min_dist", 6f), most = State.Number("strafe_max_dist", 8f);
            here += (Mind.Chance < 0.5f ? -1f : 1f) * Mathf.Lerp(least, most, Mind.Chance) * side;
            float medium = Mind.Number("range_medium_extent", 20f), ideal = Mind.Number("range_ideal_extent", 35f), distance = here.DistanceTo(foe.Position);
            if (distance <= medium) here = foe.Position + (medium + 2f) * (here - foe.Position).Normalized();
            else if (distance > ideal) here = foe.Position + (ideal - 2f) * (here - foe.Position).Normalized();
            Her.Goal = here;
        }

        public override Word Advance(float dt) => Word.Success;
    }

    private sealed class SableStuck : SableStep
    {
        public override Word Advance(float dt)
        {
            var eye = Body.Position + Vector3.Up;
            return Mind.World.Obstructed(eye, eye + 5f * Body.Forward) ? Word.FleeNear2 : Word.FleeNear1;
        }
    }

    private sealed class SableKicks : SableJump
    {
        private const float Fastest = 10f, Farthest = 1f, Hips = 0.5f;
        private float Speed => State.Number("speed", 25f);

        public override void Begin()
        {
            Her.Weight = State.Number("gravity", 9f);
            base.Begin();
        }

        protected override Vector3? Goal()
        {
            if (Foe is not { } foe) return null;
            float time = MathF.Min(Farthest, foe.Position.DistanceTo(Body.Position) / Speed);
            var goal = foe.Position + foe.Speed.LimitLength(Fastest) * time;
            return goal with { Y = MathF.Min(foe.Position.Y + Hips, From.Y) };
        }

        protected override Vector3 After() => Foe is { } foe ? foe.Position - Body.Position : Ahead;
        protected override void Spring(Vector3 goal) => Body.Fling(goal, Speed, State.Number("gravity", 9f), Category);

        protected override Word Aloft(Vector3 goal, float dt)
        {
            if (Foe is not { } foe) return Word.Stay;
            Touch(foe, 5f, 0.7f);
            Vector3 at = Body.Position with { Y = foe.Position.Y }, step = (Body.Speed * State.Number("attack_test_time_ahead", 0.1f)) with { Y = 0f };
            return Geometry3D.GetClosestPointToSegment(foe.Position, at, at + step).DistanceTo(foe.Position) < State.Number("attack_test_dist", 0.5f) ? Word.Melee : Word.Stay;
        }
    }

    private sealed class SablePounces : SableJump
    {
        private const float Fastest = 10f, Soon = 0.1f;

        protected override Vector3? Goal() => Foe is not { } foe ? null :
            Her.Within(foe.Position + Soon * foe.Speed.LimitLength(Fastest)) is var goal ? goal with { Y = MathF.Min(goal.Y, From.Y) } : null;

        protected override Vector3 After() => Foe is { } foe ? foe.Position - Body.Position : Ahead;

        protected override Word Aloft(Vector3 goal, float dt)
        {
            if (State.Number("in_combat") == 1f && Foe is { } foe) Touch(foe, 1f, 1f);
            return Word.Stay;
        }
    }

    private sealed class SableRecoils : SableJump
    {
        private Vector3 _away;

        public override void Begin()
        {
            _away = Foe is { } foe ? ((Body.Position - foe.Position) with { Y = 0f }).Normalized() : -Body.Forward;
            base.Begin();
        }

        protected override Vector3? Goal() => From + Mind.Number("back_flip_dist", 10f) * _away;
        protected override Vector3 After() => -_away;

        protected override Word Aloft(Vector3 goal, float dt)
        {
            if (State.Number("in_combat") == 1f && Foe is { } foe) Touch(foe, 1f, 1f);
            return Word.Stay;
        }
    }

    private sealed class SableDraws : Prepare
    {
        public override void Begin()
        {
            base.Begin();
            Mind.Note("in_ranged_attack", 1f);
        }
    }

    private sealed class SableAims : Strike
    {
        private bool _broken;

        public override void Glide(float dt)
        {
            if (_broken || Foe is not { } foe || foe.Position.DistanceTo(Body.Position) >= Mind.Number("shoot_stop_range_min", 3.5f)) return;
            (_broken, Mind.Sable.Shots) = (true, 0);
            Body.Reset();
        }

        public override Word Advance(float dt) => _broken ? Word.Failure : base.Advance(dt);
    }

    private static Word Blows(float distance, float draw) => distance switch
    {
        >= 4f => Word.Melee5,
        > 2f => draw < 0.5f ? Word.Melee1 : Word.Melee3,
        > 1.5f => Word.Melee2,
        _ => draw < 0.25f ? Word.Melee4 : draw < 0.75f ? Word.Melee6 : Word.Melee8
    };

    private sealed class SableFights : SableStep
    {
        private const float Ahead = 0.25f, Fastest = 10f, Blind = 1f, Rests = 0.1f, Front = 0.707f, Recovers = 1f, Near = 10f, Turned = 3f;
        private float _blind;

        public override void Begin()
        {
            _blind = 0f;
            Her.Settle();
            Mind.Note("attacked_count_block", Turned);
            Mind.Note("attacked_count_counter", Turned);
            Mind.Note("attacked_count_max", Turned + 1f);
        }

        public override void Again() => Begin();

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            var word = Decide(dt);
            if (word != Word.Stay) Her.Owes = 0f;
            return word;
        }

        private Word Decide(float dt)
        {
            if (Foe is not { } foe) return Word.Failure;
            var soon = Her.Within(foe.Position + foe.Speed.LimitLength(Fastest) * Ahead);
            Body.Look(soon, dt);
            if (Mind.Called)
            {
                Mind.Note(Change, 0f);
                return Word.Stay;
            }
            if (Her.Pause > 0f)
            {
                Her.Pause -= dt;
                return Word.Stay;
            }
            if (Her.Spares > 0f) return Word.Stay;
            if (foe.Position.DistanceTo(Her.Home.At) > State.Number("too_far_dist", 50f)) return Word.FleeNear;
            if (Mind.World.Obstructed(Body.Position, foe.Position))
                return (_blind += dt) <= Blind ? Word.Stay : Her.Here != Her.There ? Word.Chase : Her.Above(foe) ? Word.Ranged1 : Word.Chase1;
            _blind = 0f;
            var here = Body.Position;
            float distance = soon.DistanceTo(here), close = Mind.Number("shoot_start_range_min", 6f);
            if (Her.Owes > 0f && distance < close)
            {
                (Her.Repaying, Her.Pause) = (true, Rests);
                Her.Forgives();
                return Word.Melee7;
            }
            if (foe.Limp) return Word.Stay;
            if (distance > close && (Mind.Number("in_ranged_attack") != 0f || Her.Shoots <= 0f) || Her.Above(foe))
            {
                (Her.Counts, Her.Shoots) = (Mind.Number("shot_count_duration", 5f), Mind.Number("shot_interval", 5f));
                return ++Her.Shots <= Mind.Number("shot_count_max", 3f) ? Word.Ranged1 : Word.Stay;
            }
            var way = (foe.Position - here).Normalized();
            if (way.Dot(Body.Forward) <= Front || Her.Hurt <= Recovers) return Word.Stay;
            if (distance <= Near)
            {
                Her.Pause = Rests;
                return Her.Here == Her.There ? Blows(distance, Mind.Chance) : Her.Here is 1 or 2 && Her.There is 1 or 2 ? Word.Jump1 : Word.Chase1;
            }
            if (Her.Springs > 0f) return Word.Stay;
            float most = State.Number("max_jump_dist", 15f);
            if (distance >= most) return Word.Chase;
            Her.Springs = Mind.Number("jump_interval", 5f);
            Her.Goal = Her.Within(here + distance * way);
            return Word.Jump1;
        }
    }

    private sealed class SableCloses : SableStep
    {
        private const float There = 2.5f;

        public override Word Advance(float dt)
        {
            var here = Body.Position;
            if (Her.Here != Her.There)
            {
                Her.Goal = Bridge.Next(here, Her.Here, Her.There);
                return Word.Failure;
            }
            if (Foe is not { } foe) return Word.Failure;
            if (Her.Above(foe)) return Word.Success;
            var goal = Her.Within(here + (foe.Position - here).LimitLength(State.Number("max_jump_dist", 15f)));
            if (goal.DistanceTo(here) < There) return Word.Success;
            Her.Goal = goal;
            return Word.Failure;
        }
    }

    private sealed class SableReturns : SableStep
    {
        private const float Inside = 5f;

        public override void Begin() => Mind.World.Tells(Body, "raise:HERO_LEAVES_PLAY_AREA");
        public override void End() => Mind.World.Tells(Body, "raise:HERO_ENTERS_PLAY_AREA");

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            var here = Body.Position;
            var (home, radius) = Her.Home;
            if (Foe is { } foe && home.DistanceTo(foe.Position) < State.Number("too_far_dist", 40f)) return Word.Success;
            if (home.DistanceTo(here) < radius - Inside) return Foe is { } seen && !Mind.World.Obstructed(here, seen.Position) ? Word.Ranged1 : Word.Stay;
            if (Her.Here is 0 or 3) home = Bridge.Off(here, Her.Here);
            var way = home - here;
            float most = State.Number("max_jump_dist", 15f);
            Her.Goal = way.Length() > most ? (here + most * way.Normalized()) with { Y = here.Y } : home;
            return Word.FleeNear;
        }
    }

    private sealed class SableWaits : SableStep
    {
        public override void Begin() => Her.Settle();

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            if (Foe is not { } foe) return Word.Failure;
            Body.Look(Her.Within(foe.Position + 0.25f * foe.Speed.LimitLength(10f)), dt);
            return Word.Success;
        }
    }

    private sealed class SableAvoids : SableStep
    {
        private const float Anywhere = 2000f;

        public override Word Advance(float dt)
        {
            if (Body.Airborne) return Word.Stay;
            Body.Wait();
            if (Her.Temper != Temper.Near && Her.Until < 0f)
            {
                bool flees = Her.Temper != Temper.Away;
                Her.Temper = flees ? Temper.Away : Temper.Near;
                Her.Until = Mathf.Lerp(State.Number(flees ? "flee_time_min" : "fight_time_min", 1f), State.Number(flees ? "flee_time_max" : "fight_time_max", 4f), Mind.Chance);
            }
            if (Mind.Called)
            {
                Mind.Note(Change, 0f);
                return Word.Stay;
            }
            if (Foe is not { } foe) return Word.Failure;
            var here = Body.Position;
            var him = foe.Position with { Y = here.Y };
            Body.Look(him, dt);
            float distance = him.DistanceTo(here), close = State.Number("too_close_dist", 20f), far = State.Number("too_far_dist", 40f), most = State.Number("max_jump_dist", 15f);
            if (distance >= close && distance <= far) return Shoots(foe);
            if (distance > far && Her.Temper is Temper.Near or Temper.Striking) Her.Until = -1f;
            if (Her.Temper == Temper.Away)
            {
                var (home, radius) = Her.Home;
                if (radius < 1f) (home, radius) = (here, Anywhere);
                Her.Goal = Bridge.Away(here, him, 0.5f * MathF.Abs(far - close) + close, most, home, radius);
                var way = Her.Goal - here;
                if (Bridge.On(Her.Goal, Her.Here) == Her.Here && way.Length() <= State.Number("jump_threshhold_dist", 3f)) return Word.FleeNear1;
                return way.Dot(Body.Forward) >= 0f ? Word.FleeNear3 : Word.FleeNear2;
            }
            if (Her.Temper is not (Temper.Near or Temper.Striking)) return Word.Stay;
            if (distance < State.Number("fighting_dist", 8f) && !Mind.World.Obstructed(here, foe.Position))
            {
                Her.Temper = Temper.Striking;
                return Her.Here == Her.There ? Blows(distance, Mind.Chance) : Word.Chase;
            }
            Her.Temper = Temper.Near;
            return Shoots(foe);
        }

        private Word Shoots(Foe foe)
        {
            if (Her.Temper == Temper.Striking) Her.Temper = Temper.Near;
            if (Her.Shoots > 0f) return Word.Stay;
            if (!Mind.World.Obstructed(Body.Position, foe.Position) && (Mind.Chance < Mind.Number("passive_attack_chance") || Her.Temper == Temper.Near))
            {
                Her.Shoots = 0.5f + 1.5f * Mind.Chance;
                return Word.Ranged1;
            }
            Her.Shoots = 1f;
            return Word.Stay;
        }
    }

    private const string Change = "request_state_change";
    private bool Called => Number(Change) != 0f;

    static partial void AddSable()
    {
        Known[0xD8] = () => new SableAims();
        Known[0xD9] = () => new SableAvoids();
        Known[0xDA] = () => new SableParts();
        Known[0xDB] = () => new SableRecoils();
        Known[0xDD] = () => new SableHunts();
        Known[0xDE] = () => new SableFights();
        Known[0xDF] = () => new SableWaits();
        Known[0xE1] = () => new SableFlips();
        Known[0xE2] = () => new SableLeaps();
        Known[0xE5] = () => new SableKicks();
        Known[0xE6] = () => new Strike();
        Known[0xE8] = () => new SableCloses();
        Known[0xEA] = () => new SableDraws();
        Known[0xEC] = () => new SablePounces();
        Known[0xED] = () => new SableRuns();
        Known[0xEF] = () => new SableStands();
        Known[0xF1] = () => new SableCircles();
        Known[0xF2] = () => new SableStuck();
        Known[0xF4] = () => new SableReturns();
    }
}
