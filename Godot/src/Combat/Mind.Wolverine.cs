using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private enum Mood { Calm, Alert, Open, Striking, Dodging, Healing }

    private const int Tentacle = 1, Grab = 12;

    private sealed class WolverineMemory
    {
        private const float Fresh = 0.1f, Near = 5f, Afar = 25f, Seen = 0.5f, Alone = 6f, Same = 0.5f, Guarded = 1.5f, Recovers = 8f, Least = 0.1f;
        private Mind _mind;
        private readonly float _step;
        public Mood Mood, Before;
        public bool Rages;
        public float Speed = 4f;
        public float Above;
        public Vector3 Spot;
        public float Heals;
        public bool Slipped;
        public bool Cornered, Locked;
        public bool Clawed;
        public int Clears, Slashes;
        private float _seen = 1000f;
        public string Answer = "Block";
        public int Avoided;
        private float _stamina = 1f, _shaken;
        private int _hits;
        private float _up = 1000f, _again = 1000f;
        private string _last = "";
        private bool _blocks;
        private (Transform3D Pose, Aabb Box)[]? _tables;
        private int _on = -1, _over = -1, _look;
        private float _here;

        public WolverineMemory(Mind mind)
        {
            _mind = mind;
            mind.Body.Reckless = true;
            _step = mind.Number("heal_point_delta", 20f);
            Heals = mind.Body.Health.Most - _step;
            mind.Body.Health.Least = Least * mind.Body.Health.Most;
            mind.World.Tells(mind.Body, "offer:wolverine_grapple:WolverineGVenom");
        }

        public void Into(Mind other) => _mind = other;

        public void Turn(Mood mood)
        {
            if (Mood != mood) (Before, Mood) = (Mood, mood);
        }

        public void Return() => (Before, Mood) = (Mood, Before);

        public bool Warned => _seen < Fresh;
        public void Ignore() => _seen = 1000f;
        public bool Hurt => _mind.Body.Health.Points < Heals;
        public void Healed() => Heals = MathF.Max(0f, Heals - _step);

        private static bool Behind(Vector3 at) => at is { X: > -45f and < -42f, Z: > -1171f and < -1160f };
        public bool Boxed => _mind.Body.Position is { X: > -45f and < -40.5f, Z: > -1172f and < -1159f };
        public bool Hides => _mind._foe is { } foe && Behind(foe.Position);

        private bool Evades => Mood == Mood.Healing ||
            (Rages ? _mind._foe != null && _mind.Distance > Alone : Mood <= Mood.Alert && _shaken <= 0f || Hides && !Boxed);

        public void Advance(float dt)
        {
            var body = _mind.Body;
            bool reels = body.Stance is Stance.Reeling or Stance.Thrown;
            _seen += dt;
            _again += dt;
            if (!reels) _up += dt;
            _stamina = MathF.Min(1f, _stamina + dt / Recovers);
            if (_shaken > 0f && (_shaken -= dt) <= 0f) _hits = 0;
            if (_blocks != body.Shows("Block")) _mind.World.Calls(body, (_blocks = !_blocks) ? "do_block_effect" : "end_block_effect");
            if (Evades) Watch(reels);
            Tables(dt);
            Above = _mind._foe is { } foe && foe.Position.Y > body.Position.Y + 1f ? Above + dt : 0f;
        }

        private void Watch(bool reels)
        {
            if (_mind._foe is not { Blow: { } blow } foe) return;
            var way = _mind.Body.Position - foe.Position;
            if (way.Length() >= ((int)blow.Style == Tentacle ? Afar : Near) || foe.Forward.Dot(way.Normalized()) <= Seen)
            {
                Ignore();
                return;
            }
            if (Mood == Mood.Dodging || reels) return;
            _seen = 0f;
            Answer = Mood == Mood.Healing && (int)blow.Style == Tentacle ? "Tentacle_Slash" : Rages || Avoided % 3 != 0 ? "Block" : Side(foe, way);
        }

        private string Side(Foe foe, Vector3 way) => way.Dot(Vector3.Up.Cross(foe.Forward)) > 0f ? "Dodge_Roll_Left" : "Dodge_Roll_Right";

        public Verdict Judge(in Blow blow, Timing when)
        {
            if (blow.Reaction.Equals("Fd_Feed_Close_By_Ven", StringComparison.OrdinalIgnoreCase)) return Verdict.Lands;
            string attack = blow.By?.Name ?? "";
            int style = (int)(blow.By?.Style ?? 0);
            bool another = attack != _last || _again > Same;
            if (another) (_last, _again) = (attack, 0f);
            var body = _mind.Body;
            if (attack != "")
            {
                if (Mood == Mood.Dodging) return Verdict.Lost;
                if ((Evades || body.Stance != Stance.Reeling && _up < Guarded) && !Warned)
                {
                    bool slashes = Mood == Mood.Healing && style == Tentacle;
                    if (!slashes && Avoided % 3 != 0) Avoided++;
                    return _mind.Counters(slashes ? "Tentacle_Slash" : "Block", blow, when);
                }
            }
            var verdict = Verdict.Lands;
            if (style == Grab)
            {
                if (attack is "Grab1" or "Grab2" || attack.Equals("Grab_Out_of_Range", StringComparison.OrdinalIgnoreCase)) return _mind.Counters("Block", blow, when);
            }
            else
            {
                bool claw = attack.Equals("Claw_3", StringComparison.OrdinalIgnoreCase);
                Clawed = claw;
                if ((_stamina -= claw ? 0.5f : 0.35f) < 0f)
                {
                    (_stamina, _up) = (1f, 0f);
                    verdict = _mind.Topples("Wounded_Physics", when);
                }
            }
            if (another && style != Tentacle)
            {
                if (_shaken > 0f) _hits++;
                if (_hits <= 2) _shaken = 1f;
            }
            return verdict;
        }

        public Vector3? Gap(float ahead) =>
            _mind._foe is { } foe ? foe.Position + ahead * foe.Speed.LimitLength(10f) - _mind.Body.Position : null;

        private void Tables(float dt)
        {
            const float Wait = 5f, Around = 10f, Close = 0.7f, Ahead = 0.2f;
            if (_tables == null)
            {
                if (_mind.Number("find_pool_tables") == 0f || (_here += dt) <= Wait) return;
                _tables = [.. from name in new[] { "DG_INT_A_POOL04", "DG_INT_A_POOL08" } let thing = _mind.World.Stands(name) where thing != null select thing.Value];
            }
            if (_tables.Length == 0) return;
            if (_on == _look) _on = -1;
            if (_over == _look) _over = -1;
            var table = _tables[_look];
            var at = _mind.Body.Position;
            var gap = at - table.Pose.Origin;
            if (gap.Length() < Around)
            {
                if (gap.Length() - Extent(table, gap) < Close && table.Pose.Origin.Y + 1f < at.Y) _on = _look;
                else if (Gap(0f) is { } now && Crosses(table, now) is { } spot && Gap(Ahead) is { } soon && Crosses(table, soon) != null &&
                    (_over < 0 || gap.Length() < _tables[_over].Pose.Origin.DistanceTo(at))) (_over, Landing) = (_look, spot);
            }
            _look = (_look + 1) % _tables.Length;
        }

        public Vector3 Landing { get; private set; }
        public bool OnTable => _on >= 0;

        public bool Hops
        {
            get
            {
                const float There = 1.5f;
                if (_over < 0 || _over == _on || _mind._foe is { } foe && foe.Position.DistanceTo(Landing) < There) return false;
                float way = Landing.DistanceTo(_mind.Body.Position);
                return way > _mind.Number("jump_on_table_dist_min", 5f) && way < _mind.Number("jump_on_table_dist_max", 9f);
            }
        }

        private Vector3? Crosses(in (Transform3D Pose, Aabb Box) table, Vector3 way)
        {
            const float Inside = 0.8f;
            if (way.IsZeroApprox()) return null;
            var (here, centre) = (_mind.Body.Position, table.Pose.Origin);
            float along = (centre - here).Dot(way.Normalized());
            if (along <= 0f || along >= way.Length()) return null;
            var spot = here + along * way.Normalized();
            float left = spot.DistanceTo(centre) - Extent(table, spot - centre);
            return left >= 0f ? null : left <= -Inside ? spot : spot - Inside * (spot - centre).Normalized();
        }

        private static float Extent(in (Transform3D Pose, Aabb Box) thing, Vector3 way)
        {
            if (way.IsZeroApprox()) return 0f;
            way = way.Normalized();
            float Side(Vector3 axis, float low, float high) => way.Dot(axis.Normalized()) is var share && MathF.Abs(share) < 1e-4f ? float.MaxValue
                : (share > 0f ? high : -low) * axis.Length() / MathF.Abs(share);
            return MathF.Max(0f, MathF.Min(Side(thing.Pose.Basis.X, thing.Box.Position.X, thing.Box.End.X), Side(thing.Pose.Basis.Z, thing.Box.Position.Z, thing.Box.End.Z)));
        }

        public bool Parted => _over >= 0 && _over != _on && !Hops;

        public bool Backed(float room)
        {
            if (Gap(_mind.Number("attack_future_time", 0.1f)) is not { } gap || gap.IsZeroApprox()) return false;
            var there = _mind.Body.Position + gap;
            return _mind.World.Obstructed(there, there + room * gap.Normalized());
        }

        public bool Beaten => !Locked && _mind.Body.Health.Fraction < _mind.Number("room_switch_hp_pct_max", 0.5f);
        public bool Quiet => _mind._foe is { Aloft: false, Clings: false, Reeling: false, Blow: null } foe && foe.Speed.LengthSquared() < 0.01f;

        public bool Undisturbed => _mind.Number("heal_start_dist_min", 7f) is var room && (room <= 0f || _mind.Distance >= room);
        public bool OutOfReach => Above > _mind.Number("out_of_reach_time_min", 3f);
        public bool Higher(float by) => _mind._foe is { } foe && foe.Position.Y > _mind.Body.Position.Y + by;
    }

    private WolverineMemory? _wolverine;
    private WolverineMemory Wolverine => _wolverine ??= new WolverineMemory(this);

    static partial void AddWolverine()
    {
        Known[0x1CB] = () => new WolverineStalks();
        Known[0x1CC] = () => new WolverineGetsDown();
        Known[0x1CD] = () => new WolverineRages();
        Known[0x1CA] = () => new WolverineClears();
        Known[0x1CF] = () => new WolverineFollowsUp();
        Known[0x1D0] = () => new WolverineFlips(true);
        Known[0x1D1] = () => new WolverineLeaps();
        Known[0x1D2] = () => new WolverineDodges();
        Known[0x1D3] = () => new WolverineFlips(false);
        Known[0x1D4] = () => new WolverineHops();
        Known[0x1D5] = () => new WolverineHeals();
        Known[0x1D9] = () => new WolverineMounts();
        Known[0x1DA] = () => new WolverineCloses();
        Known[0x1DB] = () => new WolverineCloses();
        Known[0x1DC] = () => new WolverineSlashes();
        Known[0x1DD] = () => new WolverinePicks();
        Known[0x1DE] = () => new WolverineAnswers();
        Known[0x1DF] = () => new WolverineStrikes();
        Known[0x1E0] = () => new WolverineGrapples();
        Known[0x1E2] = () => new WolverineRoars();
    }

    private abstract class Claws : Step
    {
        protected WolverineMemory Him => Mind.Wolverine;
        public override void Again() { }
    }

    private sealed class WolverineStalks : Claws
    {
        private const float Settled = 0.5f, Patience = 2f, Crowded = 0.3f, Rushes = 8f, Leaping = 6f, Lonely = 15f, Ambush = 7f, Room = 0.5f;
        private float _close;
        private Vector3 _goal;

        public override void Begin()
        {
            _close = 0f;
            _goal = Body.Position;
            (Him.Rages, Him.Speed) = (false, 4f);
            if (!Resumed) Him.Turn(Mood.Calm);
        }

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe)
            {
                Body.Wait();
                return Word.Stay;
            }
            if (Him.Beaten && !Him.Cornered && foe is { Clings: false, Aloft: false })
            {
                Him.Cornered = true;
                Mind.World.Holds(Body, true);
            }
            Move(foe, dt);
            return Decide(foe);
        }

        private void Move(Foe foe, float dt)
        {
            float near = Mind.Number("standoff_radius_min", 2.5f), far = Mind.Number("standoff_radius_max", 5f), distance = Mind.Distance;
            _close = distance < near ? _close + dt : 0f;
            if (Him.OutOfReach)
            {
                Body.Wait();
                Body.Look(foe.Position, dt);
                return;
            }
            _goal = foe.Position;
            if (Him.Hides) _goal += 5f * Vector3.Right;
            else if (distance <= far && !Him.Parted)
            {
                var way = ((foe.Position - Body.Position) with { Y = 0f }).Normalized();
                var spot = foe.Position + 0.5f * (near + far) * ((Body.Leash?.At ?? Vector3.Zero) - foe.Position).Normalized();
                var side = new Vector3(way.Z, 0f, -way.X);
                _goal = Body.Clear(Body.Position + (side.Dot(spot - Body.Position) > 0f ? 12f : -12f) * side, Room);
                Body.Sidle(_goal, foe.Position, 4f, 1f, dt);
                return;
            }
            _goal = Body.Clear(_goal, Room);
            if (Body.Go(_goal, 4f, 1f, dt)) Body.Look(foe.Position, dt);
        }

        private Word Decide(Foe foe)
        {
            if (Him.Cornered) return Him is { Beaten: true, Quiet: true } ? Word.Melee2 : Word.Stay;
            float distance = Mind.Distance;
            if (Him.Warned)
            {
                if (distance > Leaping) return Word.Jump1;
                return Him.Avoided % 3 == 0 && Mind.World.Random.Next(100) < 50 && !Him.Backed(3f) ? Word.Jump2 : Word.Dodge;
            }
            if (Him.OnTable || Body.Raised || Him.Boxed) return Word.Land;
            if (Him.OutOfReach && Him.Undisturbed && Body.Health.Fraction < 1f) return Word.Wait;
            if (Him.Hurt && Him.Undisturbed && (Him.OutOfReach || distance > Lonely || Him.Clawed)) return Word.Recharge;
            if (Him.Hops) return Word.Jump;
            if (!Him.Hides && Mind.World.InWay(Body, _goal) is { } thing)
            {
                Mind._aim = thing;
                return Word.Melee8;
            }
            if (Time <= Settled || foe.Limp) return Word.Stay;
            if (Him.OutOfReach) return Word.Melee5;
            if (Him.Higher(1.5f)) return Word.Stay;
            if (Him.Hides && distance < Ambush) return Word.Melee9;
            if (distance > Mind.Number("standoff_radius_min", 2.5f) && distance < Mind.Number("standoff_radius_max", 5f) && Time > Patience)
            {
                Him.Speed = Rushes;
                return Word.Melee1;
            }
            if (_close <= Crowded) return Word.Stay;
            Him.Speed = Rushes;
            return Word.Melee4;
        }
    }

    private sealed class WolverineGetsDown : Claws
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Foe is not { } foe) return Word.Stay;
            Body.Look(foe.Position, dt);
            if (Him.Hops) return Word.Jump1;
            if (Mind.Distance < 6f && !Him.Backed(3f)) return Word.Jump2;
            var here = Body.Position;
            if (Him.Hides && Him.Boxed) Him.Spot = here + 6f * Vector3.Right;
            else
            {
                var way = (foe.Position - here).Normalized();
                Him.Spot = here + 5f * way;
                float gap = Him.Spot.DistanceTo(foe.Position);
                if (gap < 1.2f) Him.Spot -= (1.2f - gap) * way;
            }
            return Word.Jump3;
        }
    }

    private sealed class WolverineRages : Claws
    {
        private const float Leaping = 6f;
        private float _far;

        public override void Begin()
        {
            _far = 0f;
            (Him.Rages, Him.Locked, Him.Cornered, Him.Speed) = (true, true, false, 4f);
            Body.Health.Least = 0f;
            Mind.Note("interaction_started", 1f);
        }

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe || Him.Gap(0.5f) is not { } gap)
            {
                Body.Wait();
                return Word.Stay;
            }
            float near = Mind.Number("leap_dist_min", 5.5f), far = Mind.Number("leap_dist_max", 7.5f), jump = Mind.Number("big_jump_dist_min", 10f), distance = gap.Length();
            if (Him.OutOfReach || distance <= far)
            {
                Body.Wait();
                Body.Look(Him.OutOfReach ? foe.Position : Body.Position + gap, dt);
            }
            else Body.Go(Body.Position + gap - near * gap.Normalized(), 8f, 2f, dt);
            if (Him.OutOfReach) return Body.Health.Fraction < 1f && Him.Undisturbed ? Word.Recharge : Word.Melee3;
            if (Him.Warned && distance > Leaping) return Word.Jump1;
            if (distance > jump)
            {
                if (Him.Higher(2f) || (_far += dt) <= Mind.Number("big_jump_interval", 1.5f) || Him.Gap(0.3f) is not { } soon) return Word.Stay;
                Him.Spot = Body.Position + jump * soon.Normalized();
                return Word.Jump;
            }
            if (foe.Limp || foe.Reeling || Him.Higher(1.5f)) return Word.Stay;
            return distance < near ? Word.Melee1 : distance < far ? Word.Melee2 : Word.Stay;
        }
    }

    private sealed class WolverineStrikes : Claws
    {
        public override void Begin()
        {
            Him.Turn(Mood.Striking);
            Him.Avoided = 0;
        }

        public override Word Advance(float dt)
        {
            Mind._next = Mind.Pick(State.Text("combo_to_use"));
            return Mind._next != null ? Word.Success : Word.Failure;
        }
    }

    private sealed class WolverineCloses : Claws
    {
        public override Word Advance(float dt)
        {
            if (Foe is not { } foe || Mind._next is not { } chain) return Word.Failure;
            float distance = Mind.Distance;
            if (distance >= chain.Near && distance <= chain.Far) return Word.Success;
            if (distance > chain.Far) Body.Go(foe.Position, Him.Speed, MathF.Max(chain.Near, 0.5f * chain.Far), dt);
            else Body.Sidle(Body.Position - (chain.Near + 1f) * (foe.Position - Body.Position).Normalized(), foe.Position, 4f, 1f, dt);
            return Word.Stay;
        }
    }

    private sealed class WolverineFollowsUp : Claws
    {
        private readonly Strike _strike = new();

        public override void Begin()
        {
            (_strike.Mind, _strike.State) = (Mind, State);
            _strike.Begin();
        }

        public override Word Advance(float dt) => Foe is { Reeling: true } ? _strike.Advance(dt) : Word.Failure;
        public override void End() => _strike.End();
    }

    private sealed class WolverinePicks : Claws
    {
        public override Word Advance(float dt) =>
            Resumed || Him.Gap(0.1f)?.Length() is not { } distance || distance > 4f ? Word.Failure : distance <= 1.5f ? Word.Melee1 : Word.Melee2;
    }

    private sealed class WolverineSlashes : Claws
    {
        public override Word Advance(float dt) =>
            Resumed || Him.Gap(0.1f)?.Length() is not { } distance || distance >= 3f ? Word.Failure : Him.Slashes++ % 2 == 0 ? Word.Melee2 : Word.Melee1;
    }

    private sealed class WolverineClears : Claws
    {
        public override Word Advance(float dt)
        {
            if (Resumed || Him.Gap(0.2f) is not { } gap || gap.Length() >= 3f) return Word.Failure;
            var there = Body.Position + gap;
            if (Him.Hurt && !Mind.World.Obstructed(there, there - 8f * Body.Forward)) return Word.Melee3;
            bool stabs = Him.Clears % 3 == 0;
            if (stabs && Him.Backed(5f)) return Word.Melee2;
            Him.Clears++;
            return stabs ? Word.Melee1 : Word.Melee2;
        }
    }

    private sealed class WolverineDodges : Claws
    {
        private string _clip = "";

        public override void Begin()
        {
            Him.Ignore();
            if (Resumed) return;
            Him.Turn(Mood.Dodging);
            Him.Avoided++;
            _clip = Him.Answer;
            Him.Slipped = _clip != "Block";
            if (Foe is { } foe) Body.Turn(foe.Position - Body.Position, MathF.PI);
            Body.Perform(_clip);
        }

        public override Word Advance(float dt) => Resumed ? Word.Failure : Word.Success;
        public override void End() => Him.Return();
    }

    private sealed class WolverineAnswers : Claws
    {
        public override Word Advance(float dt)
        {
            if (Him.Cornered) return Him is { Beaten: true, Quiet: true } ? Word.Melee3 : Word.Failure;
            if (Resumed || Him.Higher(1.5f)) return Word.Failure;
            Him.Speed = 8f;
            return Him.Slipped ? Word.Melee1 : Word.Melee2;
        }
    }

    private sealed class WolverineRoars : Claws
    {
        private float _alert;

        public override void Begin()
        {
            _alert = State.Number("reject_time", -1f);
            Him.Turn(_alert > 0f ? Mood.Alert : Mood.Open);
            Him.Slipped = false;
            if (Resumed || !Body.Show(State.Text("idle_als_category"))) Body.Wait();
        }

        public override Word Advance(float dt)
        {
            if (Resumed) return Word.Failure;
            if (Him.Mood == Mood.Alert && Time >= _alert)
            {
                Him.Return();
                Him.Turn(Mood.Open);
            }
            if (Foe is { } foe) Body.Look(foe.Position, dt);
            return Him.Warned ? Word.Dodge : Body.Shown ? Word.Success : Word.Stay;
        }

        public override void End() => Him.Return();
    }

    private sealed class WolverineHeals : Claws
    {
        private const string Clips = "healing";
        private bool _off, _done;

        public override void Begin()
        {
            _done = false;
            _off = State.Number("initial_bailout_targ_close") != 0f && !Him.Undisturbed;
            if (_off) return;
            Him.Turn(Mood.Healing);
            Mind.World.Tells(Body, "HEAL_START");
            Mind.World.Calls(Body, "do_regen_effect");
            Body.Health.Mend(State.Number("amount", 100f), State.Number("rate_start"), State.Number("rate_end"));
            Body.Show(Clips);
        }

        public override Word Advance(float dt)
        {
            if (_off || Mind.Number("heal_dist_min", -1f) is > 0f and var room && Mind.Distance < room) return Word.Failure;
            if (Him.Warned) return Word.Dodge;
            if (Body.Shown) Body.Dwell(Clips, 1);
            if (Foe is { } foe) Body.Look(foe.Position, dt);
            if (Body.Health.Mends) return Word.Stay;
            _done = true;
            return Word.Success;
        }

        public override void End()
        {
            if (_off) return;
            _off = true;
            Body.Health.Mend(0f, 0f, 0f);
            Mind.World.Tells(Body, "HEAL_DONE");
            Mind.World.Calls(Body, "end_regen_effect");
            Him.Healed();
            Him.Return();
            if (_done) Body.Dwell(Clips, 2);
        }
    }

    private sealed class WolverineGrapples : Claws
    {
        public override void Begin()
        {
            if (Resumed || Him.Locked || !Him.Quiet) return;
            (Him.Locked, Him.Cornered) = (true, false);
            Mind.Note("interaction_started", 1f);
        }

        public override Word Advance(float dt)
        {
            Body.Wait();
            Body.Look(Body.Position + Vector3.Back, dt);
            return Word.Stay;
        }
    }

    private abstract class ClawJump : StdJump
    {
        protected WolverineMemory Him => Mind.Wolverine;
    }

    private sealed class WolverineHops : ClawJump
    {
        protected override Vector3? Goal() => Him.Spot;
        protected override Vector3 After() => Him.Spot - From;
    }

    private sealed class WolverineMounts : ClawJump
    {
        private Vector3 _spot;

        public override void Begin()
        {
            _spot = Him.Landing;
            if (Mind.World.Ground(_spot + 3f * Vector3.Up) is { } top) _spot.Y = top + Body.Stature;
            base.Begin();
        }

        protected override Vector3? Goal() => _spot;
        protected override Vector3 After() => _spot - From;
    }

    private sealed class WolverineFlips(bool dodges) : ClawJump
    {
        public override void Begin()
        {
            if (dodges) Him.Ignore();
            if (dodges && !Resumed)
            {
                Him.Turn(Mood.Dodging);
                Him.Slipped = true;
            }
            base.Begin();
        }

        protected override Vector3? Goal() => Foe is { } foe ? (foe.Position + State.Number("dest_target_offset", 5f) * Ahead) with { Y = From.Y } : null;
        protected override Vector3 After() => -Ahead;

        public override void End()
        {
            if (dodges) Him.Return();
        }
    }

    private sealed class WolverineLeaps : ClawJump
    {
        private float _apart, _least;

        public override void Begin()
        {
            Him.Ignore();
            if (!Resumed) Him.Turn(Mood.Dodging);
            (_apart, _least) = (State.Number("target_offset", 3f), State.Number("dist_start_min", 3.5f));
            if (Him.Gap(0f)?.Length() is { } distance) _apart = MathF.Min(_apart, distance - MathF.Max(_least, distance - _apart));
            base.Begin();
        }

        protected override Vector3? Goal()
        {
            if (Foe is not { } foe) return null;
            var goal = foe.Position + _apart * (From - foe.Position).Normalized();
            goal.Y = MathF.Min(goal.Y, From.Y);
            var way = goal - From;
            return way.Length() < _least ? From + _least * way.Normalized() : goal;
        }

        protected override Vector3 After() => Foe is { } foe ? foe.Position - Body.Position : Ahead;
        public override void End() => Him.Return();
    }
}
