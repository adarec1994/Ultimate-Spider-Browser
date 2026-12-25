using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private const string Victim = "SPIDERMAN", Rival = "HERO";

    private static float Eased(float from, float first, float to, float last, float now) =>
        Mathf.Lerp(first, last, MathF.Sqrt(Math.Clamp((now - from) / (to - from), 0f, 1f)));

    private sealed class Peril(Mind mind)
    {
        private const float Stopped = 0.5f, Fast = 5f, Afar = 40f, Soon = 0.75f, Wide = 5f, Close = 3f, Fresh = 1f / 30f;
        private int _count = mind.World.Heaved.Count;
        private Vector3 _last;
        public ILoad? Load { get; private set; }
        public int Stage { get; private set; }
        public float Since { get; private set; }
        public Vector3 Speed { get; private set; }
        public Vector3 At => _last;
        public void Into(Mind other) => mind = other;

        private void Forget() => (Load, Stage, Since) = (null, 0, 0f);

        public bool Advance(float dt)
        {
            Since += dt;
            var heaved = mind.World.Heaved;
            if (heaved.Count != _count)
            {
                _count = heaved.Count;
                Forget();
                if (heaved.Load is not { Here: true } load) return false;
                (Load, Stage, _last, Speed) = (load, heaved.Flies ? 2 : 1, load.Pose.Origin, Vector3.Zero);
                return false;
            }
            if (Load is not { Here: true } thing)
            {
                if (Stage != 0) Forget();
                return false;
            }
            var (before, at) = (_last, thing.Pose.Origin);
            (_last, Speed) = (at, (at - before) / dt);
            if (Speed.Length() < Stopped)
            {
                if (Stage != 1 && Since > Fresh) Forget();
                return false;
            }
            if (Stage != 2) return false;
            var here = mind.Body.Position;
            if (Geometry3D.GetClosestPointToSegment(here, before, at + (at - before)).DistanceTo(here) >= Close) return false;
            Stage = 3;
            return true;
        }

        public bool Comes
        {
            get
            {
                if (Load == null || Stage != 2 || Since <= Fresh || Speed.LengthSquared() <= Fast * Fast) return false;
                var here = mind.Body.Position;
                var (way, gap) = (Speed with { Y = 0f }, here - _last);
                if (gap.LengthSquared() >= Afar * Afar || way.Dot(gap) <= 0f) return false;
                var from = _last with { Y = 0f };
                here.Y = 0f;
                return Geometry3D.GetClosestPointToSegment(here, from, from + Soon * way).DistanceTo(here) < Wide;
            }
        }

        public float Aside
        {
            get
            {
                if (Load == null) return 0f;
                var (way, gap) = ((Speed with { Y = 0f }).Normalized(), ((mind.Body.Position - _last) with { Y = 0f }).Normalized());
                return gap.Z * way.X - way.Z * gap.X;
            }
        }

        public bool Harmless => Stage switch
        {
            1 => false,
            2 when Load != null => (Speed with { Y = 0f }).Length() <= 2f || (mind.Body.Position - _last).Dot(Speed with { Y = 0f }) < 0f,
            _ => true
        };
    }

    private sealed class ElectroMemory
    {
        private const float Never = -100f, Wakes = 12f, Shocked = 1f, Swing = 5f;
        private Mind _mind;
        public readonly bool Suited;
        public readonly Peril Peril;
        private float _now, _points, _poise = 1f, _shock;
        public bool Powered { get; private set; }
        public float Decided { get; private set; }
        private float _then;
        public float Dodged { get; private set; }
        public int Dodges { get; private set; }
        public float Hurt { get; private set; }
        public float Daze { get; private set; } = Never;
        public int Dazes { get; private set; }
        private float _most, _start = Never;
        private float _swing, _way = 1f;
        public float Side => _swing > 0f ? 1f : -1f;

        public void Into(Mind other)
        {
            _mind = other;
            Peril.Into(other);
        }

        public ElectroMemory(Mind mind)
        {
            _mind = mind;
            Suited = mind.Number("is_suited") != 0f;
            Powered = !Suited;
            Peril = new(mind);
            _most = mind.Number("stun_state_timer_max", 1f);
            _points = _then = mind.Body.Health.Points;
        }

        public float Now => _now;
        public bool Dazed => Daze >= 0f;

        public float Care => (Suited || Dazes > 0) && Peril.Load != null ? 1f : 0.75f - 0.75f * _mind.Body.Health.Fraction;

        public bool Drained => !Suited && Signs.Count > 0 && _mind.Body.Health.Points <= _mind.Number("drain_trigger");
        public bool Enough => Drained || _mind.Body.Health.Points - _start < -MathF.Abs(_mind.Number("stun_state_hit_point_lost_max", 10f));
        public bool Awake(float ago) => Daze < 0f && Daze > -ago;
        public bool Sore => Awake(2f) && _then - _mind.Body.Health.Points >= 30f;

        public void Decide() => (Decided, _then, Dodges) = (_now, _mind.Body.Health.Points, 0);
        public void Evade() => (Dodged, Dodges) = (_now, Dodges + 1);

        public void Advance(float dt)
        {
            var body = _mind.Body;
            _now += dt;
            if (body.Health.Points < _points) Hurt = _now;
            _points = body.Health.Points;
            _poise = MathF.Min(1f, _poise + dt / Wakes);
            _shock -= dt;
            if (!Dazed) Daze -= dt;
            else if (body.Recovers) Daze += dt;
            _swing += _way * dt;
            if (MathF.Abs(_swing) > Swing) _way = -MathF.Sign(_swing);
            if (Peril.Advance(dt) && Powered) Strike();
            if (!Suited) Scan();
        }

        private void Strike()
        {
            (_mind.Body.Aloof, _mind.Body.Health.Invulnerable, Powered) = (false, false, false);
            _mind.World.Calls(_mind.Body, "vehicle_collision", Peril.Load!.Thing, Peril.Speed);
        }

        public void Rise()
        {
            Wake();
            (_mind.Body.Aloof, _mind.Body.Health.Invulnerable, Powered) = (true, true, true);
        }

        public void Stagger()
        {
            Powered = false;
            if (Dazed)
            {
                if (!Suited) _most = Daze + _mind.Number("stun_state_timer_extra", 2f);
                return;
            }
            (Daze, _start) = (0f, _mind.Body.Health.Points);
            Dazes++;
            _most = _mind.Number("stun_state_timer_max", 1f);
            _mind.World.Calls(_mind.Body, "start_stun_state");
        }

        public bool Rouses(float shaken) => shaken > _most || Enough;

        public void Wake()
        {
            if (!Dazed) return;
            (Daze, _start) = (-0.01f, 0f);
            _mind.World.Calls(_mind.Body, "stop_stun_state");
            if (!Suited) (_mind.Body.Aloof, _mind.Body.Health.Invulnerable, Powered) = (true, true, true);
        }

        public Verdict Judge(in Blow blow, Timing when)
        {
            var body = _mind.Body;
            string attack = blow.By?.Name ?? "", reaction = blow.Reaction;
            bool Is(string name) => reaction.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (Powered && !Suited && _shock <= 0f && blow.By != null)
            {
                _shock = Shocked;
                _mind.World.Calls(body, "attacker_shock_himself", new Named(Rival), _mind.Number("attacker_damage"));
            }
            if (attack.Equals("Fd_Feed", StringComparison.OrdinalIgnoreCase))
            {
                Wake();
                return Verdict.Lands;
            }
            bool held = Is("Grab3_Punch_By_Venom") || Is("Grab3_Grab_By_Venom") || Is("Fd_Grab_By_Venom");
            if (Is("Grab1_By_Venom") || !held && Enough && blow.By != null)
            {
                var verdict = _mind.Counters("dodge_car", blow, when);
                Wake();
                return verdict;
            }
            if (body.Steady)
            {
                Wake();
                return Verdict.Lost;
            }
            if (Grabs(attack, reaction) || _poise < 0f || (_poise -= attack.Equals("Claw_3", StringComparison.OrdinalIgnoreCase) ? 1.01f : 0.4f) > 0f) return Verdict.Lands;
            _poise = 0.5f;
            return _mind.Topples("Big_Hit", when);
        }

        public Vector3 Goal;
        public float Reach;
        public (float From, float First, float To, float Last) Pace;
        public int Route;

        public void Aim(Vector3 goal, float reach, (float, float, float, float) pace) => (Goal, Reach, Pace, Route) = (goal, reach, pace, 0);

        internal sealed class Pole
        {
            public Vector3 At;
            public bool Seen;
            public float Mine = float.MaxValue, Theirs = float.MaxValue, Angle;
        }

        private static readonly string[] Lamps = [.. new[] { 35, 34, 33, 32, 30, 29, 28, 27, 25, 24, 22, 20, 19, 17, 16, 14, 13, 12, 10, 8, 6, 4, 3, 2 }.Select(n => $"KG_INT_A_STREETLAMPA_N{n:00}")];
        private Pole[]? _poles;
        private int _scan;
        public int Nearest = -1, Enter = -1, Exit = -1;
        private int _theirs = -1;
        public int Phase = 1;

        public Pole? At(int pole) => pole >= 0 && _poles != null && pole < _poles.Length ? _poles[pole] : null;

        private void Scan()
        {
            const float Sight = 100f;
            _poles ??= [.. from name in Lamps let lamp = _mind.World.Stands(name) where lamp != null select new Pole { At = lamp.Value.Pose * new Vector3(0f, -2f, 4f) }];
            for (int k = 0; k < 3 && _poles.Length > 0; ++k)
            {
                _scan %= _poles.Length;
                var pole = _poles[_scan];
                var here = _mind.Body.Position;
                pole.Mine = pole.At.DistanceSquaredTo(here);
                if (_mind.World.Known(_mind.Body, Rival) is { } foe)
                {
                    var (to, from) = (pole.At - foe.Position, here - foe.Position);
                    pole.Theirs = to.LengthSquared();
                    pole.Angle = Mathf.RadToDeg(to.AngleTo(from)) * (to.Z * from.X - from.Z * to.X > 0f ? 1f : -1f);
                    pole.Seen = pole.Theirs < Sight * Sight && !_mind.World.Obstructed(pole.At, foe.Position);
                }
                else (pole.Theirs, pole.Angle, pole.Seen) = (float.MaxValue, 0f, true);
                if (At(Nearest) is not { } mine || pole.Mine < mine.Mine) Nearest = _scan;
                if (pole.Theirs < float.MaxValue && (At(_theirs) is not { } theirs || pole.Theirs < theirs.Theirs)) _theirs = _scan;
                _scan++;
            }
        }

        public void Forget()
        {
            foreach (var pole in _poles ?? []) pole.Mine = pole.Theirs = float.MaxValue;
            _theirs = -1;
        }

        private int Closest(Vector3 at)
        {
            int best = -1;
            for (int i = 0; i < (_poles?.Length ?? 0); ++i) if (best < 0 || _poles![i].At.DistanceSquaredTo(at) < _poles[best].At.DistanceSquaredTo(at)) best = i;
            return best;
        }

        public int Shortcut()
        {
            const float Trouble = 2f;
            if (Suited || At(Nearest) is not { Seen: true } near) return -1;
            var here = _mind.Body.Position;
            float straight = Goal.DistanceSquaredTo(here);
            if (Trouble + near.Mine >= straight) return -1;
            int other = Closest(Goal);
            return other < 0 || other == Nearest || MathF.Sqrt(straight) <= _poles![other].At.DistanceTo(Goal) + MathF.Sqrt(near.Mine) + Trouble ? -1 : other;
        }

        public bool Teleports(Vector3 to)
        {
            const float Level = 3f;
            float gap = to.DistanceSquaredTo(_mind.Body.Position), least = _mind.Number("dist_teleport_attack_min", 60f), most = _mind.Number("dist_teleport_attack_max", 1000f);
            return gap > least * least && gap < most * most && Nearest != _theirs && At(Nearest) is { } mine && At(_theirs) is { } theirs && mine.Mine < gap && theirs.Theirs < gap &&
                MathF.Abs(theirs.At.Y - to.Y) < Level;
        }

        public void ChooseExit()
        {
            const float Round = 75f, Hidden = 1e6f, Luck = 225f;
            float desire = _mind.Number("desire_dist_tgt_to_post", _mind.Number("teleport_dist_tgt_to_post_desire", 15f)), least = float.MaxValue;
            Exit = -1;
            for (int i = 0; i < (_poles?.Length ?? 0); ++i)
            {
                var pole = _poles![i];
                if (i == Enter || pole.Theirs == float.MaxValue) continue;
                float turn = MathF.Abs(Round - pole.Angle);
                if (turn > 180f) turn = 360f - turn;
                float cost = turn * turn + Luck * _mind.Chance + 0.25f * MathF.Abs(pole.Theirs - desire * desire) + (pole.Seen ? 0f : Hidden);
                if (cost < least) (Exit, least) = (i, cost);
            }
        }

        private static readonly string[] Neon = [.. new[] { 1, 8, 9, 3, 7, 4, 2, 6 }.Select(n => $"KG_INT_A_POWERSOURCE{n:00}")];
        private IReadOnlyList<(string Name, Transform3D Pose)> _signs = [];
        private float _counted = float.MinValue;

        public IReadOnlyList<(string Name, Transform3D Pose)> Signs
        {
            get
            {
                if (_now - _counted < 0.5f) return _signs;
                _counted = _now;
                return _signs = [.. from name in Neon let sign = _mind.World.Thing(_mind.Body, name) where sign is { Points: > 1f } select (name, sign.Value.Pose)];
            }
        }

        public (string Name, Transform3D Pose)? Sign;

        public int Pass;
        public Vector3 PassFrom;
    }

    private ElectroMemory? _electro;
    private ElectroMemory Electro => _electro ??= new ElectroMemory(this);

    internal string Charge => _electro is { } he ? $"dazed {he.Daze:0.0}/{he.Dazes} powered {he.Powered} signs {he.Signs.Count} care {he.Care:0.00} lamp {he.Nearest}>{he.Enter}>{he.Exit}:{he.Phase} route {he.Route} pass {he.Pass} peril {he.Peril.Stage} dodges {he.Dodges}" : "";

    public bool Wakes(float shaken) => _electro?.Rouses(shaken) == true;
    public void Recovered() => _electro?.Wake();

    static partial void AddElectro()
    {
        Known[0x68] = () => new Shocks();
        Known[0x6A] = () => new Swoops();
        Known[0x6B] = () => new Strafes();
        Known[0x6D] = () => new Evades();
        Known[0x6E] = () => new Drains();
        Known[0x6F] = () => new GoesToSign();
        Known[0x70] = () => new GoesToPole();
        Known[0x71] = () => new GoesThere();
        Known[0x74] = () => new Haunts();
        Known[0x76] = () => new Circles();
        Known[0x77] = () => new GetsDown();
        Known[0x79] = () => new GoesOver(1f, 2.5f, (0f, 2f, 30f, 30f));
        Known[0x7A] = () => new GoesOver(10f, 30f, (5f, 5f, 30f, 30f));
        Known[0x7C] = () => new Shields();
        Known[0x7D] = () => new Torments();
        Known[0x7E] = () => new Teleports();
        Known[0x7F] = () => new Torments();
    }

    private abstract class Volts : Step
    {
        protected ElectroMemory Him => Mind.Electro;
        protected Foe? Hero => Mind.World.Known(Body, Rival);
        protected Foe? Spidey => Mind.World.Known(Body, Victim);

        protected bool Free(float near, float far, float unhurt, float unthreatened)
        {
            if (Hero is not { } hero || Spidey is not { } spidey) return false;
            float apart = ((hero.Position - spidey.Position) with { Y = 0f }).Length();
            if (near >= 0f && apart < near) return false;
            if (far >= 0f && apart > far) return true;
            return Him.Now - Him.Hurt >= unhurt && Him.Peril.Since >= unthreatened;
        }
    }

    private sealed class Shields : Volts
    {
        private const float Reach = 25f, High = 5f, Rest = 2f, Longest = 40f, Near = 5f, Far = 100f, Calm = 0.5f, Mercy = 3f;
        private float _above;

        public override void Begin()
        {
            Mind.World.Pursues(Body, Rival);
            _above = 0f;
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Hero is not { } hero || Spidey is not { } spidey)
            {
                _above += dt;
                Body.Wait();
            }
            else
            {
                var way = (hero.Position + 0.5f * hero.Speed - spidey.Position) with { Y = 0f };
                float apart = MathF.Max(0.01f, way.Length()), off = Mathf.Lerp(10f, 40f, Him.Care);
                var goal = spidey.Position + way * ((apart - off) / apart) + Vector3.Up;
                Body.Fare(goal, Eased(20f, 20f, 0f, 3f, goal.DistanceTo(Body.Position)), 0.5f, dt);
                Body.Regard(hero.Position);
                _above = MathF.Abs(Body.Position.Y - hero.Position.Y) < High ? 0f : _above + dt;
            }
            return Decide();
        }

        private Word Decide()
        {
            if (Him.Now - Him.Dodged >= Rest && (Him.Peril.Comes || Threatened)) return Word.Dodge;
            float share = Body.Health.Fraction;
            if (_above > Rest || Free(20f - 10f * share, 75f, 10f - 5f * share, 5f)) return Word.ChangedTarget;
            if (Him.Peril.Stage != 0 || Hero is not { } hero) return Word.Stay;
            float gap = Geometry3D.GetClosestPointToSegment(Body.Position, hero.Position, hero.Position + 0.5f * hero.Speed).DistanceTo(Body.Position);
            if (Him.Sore && gap < Longest)
            {
                Him.Decide();
                return Word.Ranged1;
            }
            if (Him.Now - Him.Dodged < Calm) return Word.Ranged2;
            if (_above >= Calm || hero.Unhurt < Mercy || gap <= Near || gap >= Far || Time <= 0.5f + Him.Care) return Word.Stay;
            return Word.Ranged2 + Mind.World.Random.Next(3);
        }

        private bool Threatened => Hero is { Blow: not null } hero && Body.Position - hero.Position is var way && way.Dot(hero.Forward) > 0f && way.Length() < Reach;
    }

    private sealed class Torments : Start
    {
        private bool Goes
        {
            get
            {
                var he = Mind.Electro;
                if (!he.Suited) return Free(Mind.Number("dist_electro_to_spidey_to_chg_tgt_electro", 35f), -1f, Mind.Number("timer_non_damage_to_chg_tgt_spidey", 20f), -1f);
                bool lately = he.Decided > he.Hurt;
                float share = Body.Health.Fraction;
                return Free(20f - 15f * share, 70f - 20f * share, 0f, lately ? 0f : 5f);
            }
        }

        private bool Free(float near, float far, float unhurt, float unthreatened)
        {
            var he = Mind.Electro;
            if (Mind.World.Known(Body, Rival) is not { } hero || Mind.World.Known(Body, Victim) is not { } spidey) return false;
            float apart = ((hero.Position - spidey.Position) with { Y = 0f }).Length();
            if (apart < near) return false;
            if (far >= 0f && apart > far) return true;
            return he.Now - he.Hurt >= unhurt && he.Peril.Since >= unthreatened;
        }

        public override void Begin()
        {
            base.Begin();
            Mind.World.Pursues(Body, Victim);
            if (Mind.Electro.Suited) return;
            Mind.Electro.Rise();
            Mind.Electro.Forget();
        }

        public override Word Watch() => Mind.Electro.Dazed ? Word.Stay : !Goes ? Word.Success : Mind.Electro.Drained ? Word.Recharge : Word.Stay;

        public override void End()
        {
            Mind.World.Pursues(Body, Rival);
            if (!Mind.Electro.Suited) Mind.Electro.Forget();
        }
    }

    private sealed class GoesOver(float high, float reach, (float, float, float, float) pace) : Start("electro_goto_point")
    {
        public override void Begin()
        {
            base.Begin();
            if (!Mind.Electro.Suited) Mind.Electro.Rise();
            if (Foe is { } foe) Mind.Electro.Aim(foe.Position + high * Vector3.Up, reach, pace);
        }

        public override Word Watch() => Foe == null ? Word.Failure : Word.Stay;
    }

    private sealed class GoesThere : Volts
    {
        private const float Often = 0.2f, Low = 0.5f;
        private Vector3 _goal;
        private float _next;

        public override void Begin()
        {
            if (!Him.Suited) Him.Rise();
            int out_ = Him.Route == 0 ? Him.Shortcut() : -1;
            if (out_ >= 0)
            {
                (Him.Enter, Him.Exit, Him.Route, Him.Phase) = (Him.Nearest, out_, 2, 1);
                _goal = Him.At(Him.Enter)!.At;
            }
            else (_goal, Him.Route) = (Him.Goal, 1);
            _next = 0f;
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            float left = _goal.DistanceTo(Body.Position);
            if ((_next -= dt) < 0f) _next = Often;
            var goal = _goal with { Y = MathF.Max(_goal.Y, (Mind.World.Ground(_goal) ?? float.MinValue) + Low + Body.Stature) };
            Body.Fare(goal, Eased(Him.Pace.From, Him.Pace.First, Him.Pace.To, Him.Pace.Last, left), 0f, dt);
            if (left >= Him.Reach) return Word.Stay;
            return Him.Route == 2 ? Word.Teleport : Word.Success;
        }

        public override void End() => Him.Route = Him.Route == 2 ? 3 : 0;
    }

    private sealed class Shocks : Strike
    {
        public override void Glide(float dt)
        {
            if (Foe is not { } foe) return;
            var goal = foe.Position - 0.75f * (foe.Position - Body.Position).Normalized() + Vector3.Up;
            Body.Drift(goal, 5f * MathF.Min(1f, goal.DistanceTo(Body.Position) / 2.5f), dt);
            Body.Regard(foe.Position);
        }
    }

    private sealed class Evades : Volts
    {
        private bool _steady;

        public override void Begin()
        {
            if (Resumed) return;
            var peril = Him.Peril;
            var eye = peril.Load != null ? peril.At : Foe?.Position ?? Body.Position + Body.Forward;
            _steady = Body.Steady;
            if (Him.Suited) Body.Steady = true;
            Body.Look(eye, 1f);
            if (!Body.Dodge(State.Text("als_cat") is { Length: > 0 } named ? named : "dodge_car", peril.Aside + 0.02f * (Mind.Chance - 0.5f))) Body.Wait();
        }

        public override Word Advance(float dt) => Resumed ? Word.Failure : Word.Success;
        public override void Again() { }

        public override void End()
        {
            Body.Steady = _steady;
            Him.Evade();
        }
    }

    private sealed class GetsDown : Volts
    {
        private const float Highest = 15f, Fast = 30f;

        public override void Begin() => Him.Rise();

        public override Word Advance(float dt)
        {
            var goal = Body.Position + 2f * Body.Forward;
            goal.Y = Body.Under is { } ground ? ground + Highest : goal.Y - 10f;
            if (Body.Position.Y < goal.Y) return Word.Success;
            Body.Fare(goal, Fast, 0f, dt);
            return Word.Stay;
        }
    }

    private sealed class Circles : Volts
    {
        private float _think, _attack;

        public override void Begin()
        {
            _think = Mind.Number("timer_think", 0.05f);
            Wind();
            Him.Rise();
            Mind.World.Pursues(Body, Rival);
        }

        private void Wind() => _attack = Mathf.Lerp(Mind.Number("timer_attack_0", 1f), Mind.Number("timer_attack_1", 2f), Mind.Chance);

        public override Word Advance(float dt)
        {
            _think -= dt;
            _attack -= dt;
            if (Hero is not { } hero)
            {
                Body.Wait();
                return Word.Stay;
            }
            var foe = hero.Position + 0.25f * (hero.Speed with { Y = 0f });
            float off = Mathf.Lerp(Mind.Number("dist_target_desire_min", 10f), Mind.Number("dist_target_desire_max", 15f), Him.Care),
                high = Mathf.Lerp(Mind.Number("min_fly_above", 4f), Mind.Number("max_fly_above", 6f), Him.Care);
            var way = (Body.Position - foe) with { Y = 0f };
            way = way.Length() >= 1f ? way.Normalized() : -Body.Forward;
            var goal = foe + way * off + 3f * Him.Side * way.Rotated(Vector3.Up, Mathf.Pi / 2f);
            goal.Y = MathF.Max(Body.Under ?? Body.Position.Y - Brawler.Sees, foe.Y) + high;
            Body.Fare(goal, Eased(3f, 3f, 30f, 30f, goal.DistanceTo(Body.Position)), 0f, dt);
            Body.Regard(foe);
            if (_think > 0f) return Word.Stay;
            _think = Mind.Number("timer_think", 0.05f);
            if (Him.Peril.Comes) return Word.Dodge;
            if (Him.Drained) return Word.Recharge;
            if (Free(Mind.Number("dist_electro_to_spidey_to_chg_tgt_spidey", 35f), -1f, Mind.Number("timer_non_damage_to_chg_tgt_spidey", 20f),
                Mind.Number("timer_non_aggression_to_chg_tgt_spidey", 20f))) return Word.ChangedTarget;
            if (Him.Teleports(foe)) return Word.Teleport;
            return Him.Peril.Harmless ? Decide(foe - Body.Position) : Word.Stay;
        }

        private Word Decide(Vector3 gap)
        {
            float distance = gap.Length(), flat = (gap with { Y = 0f }).Length(), over = MathF.Abs(gap.Y);
            bool Within(string what, float value, float near, float far) => value >= Mind.Number($"dist_{what}_min", near) && value <= Mind.Number($"dist_{what}_max", far);
            if (Him.Awake(5f))
            {
                if (Time <= 0.5f) return Word.Stay;
                var word = Within("bubble_charge", distance, 0f, 15f) ? Word.Retaliate1 : Within("continuous_bolt", distance, 3f, 60f) ? Word.Retaliate2 : Word.Stay;
                if (word != Word.Stay) Him.Decide();
                return word;
            }
            if (over >= 1.2f * Mind.Number("max_fly_above", 6f)) return Word.Stay;
            if (Him.Peril.Stage != 1 && Him.Daze < -5f && Him.Dodged > Him.Decided && Him.Now - Him.Dodged < 0.5f)
            {
                var some = new List<Word>();
                if (Within("continuous_bolt", distance, 3f, 60f) && Him.Dodges >= 5)
                {
                    some.Add(Word.Retaliate2);
                    Him.Decide();
                }
                if (over < 10f && Within("regular_bolt", flat, 4f, 25f)) some.Add(Word.Ranged1);
                if (some.Count > 0) return some[Mind.World.Random.Next(some.Count)];
            }
            if (_attack > 0f) return Word.Stay;
            Wind();
            return Within("regular_bolt", flat, 4f, 25f) ? Mind.World.Random.Next(2) == 0 ? Word.Ranged1 : Word.Ranged2 : Word.Stay;
        }
    }

    private sealed class Strafes : Start
    {
        private const float Often = 0.2f, Longest = 30f;
        private float _next, _slack;
        private bool _set;
        private Vector3 _goal, _from, _aim;

        public Strafes() : base("electro_continuous_bolt") { }

        public override void Begin()
        {
            base.Begin();
            var he = Mind.Electro;
            he.Rise();
            (_slack, _set) = (5f, false);
            if (he.Pass <= 1) (_next, he.Pass) = (0f, 2);
        }

        public override Word Watch()
        {
            var he = Mind.Electro;
            if (he.Pass == 0) return Word.Failure;
            if (he.Drained)
            {
                he.Pass = 5;
                return Word.Recharge;
            }
            Guide((float)(1.0 / Engine.PhysicsTicksPerSecond));
            return Word.Stay;
        }

        public override void Guide(float dt)
        {
            var he = Mind.Electro;
            if (he.Pass == 0 || Foe is not { } foe) return;
            Lead(he, foe, dt);
            if (he.Pass == 4 && (he.PassFrom - _aim).Dot(Body.Position - _aim) < 0f) he.Pass = 5;
        }

        private void Lead(ElectroMemory he, Foe foe, float dt)
        {
            if (!_set)
            {
                _set = he.Pass == 4;
                _from = _aim = foe.Position;
            }
            else _aim = _from + (foe.Position - _from).LimitLength(Longest);
            var here = Body.Position;
            if ((_next -= dt) < 0f)
            {
                _next = Often;
                if (he.Pass == 4)
                {
                    var goal = here + 0.5f * (_aim - here);
                    goal.Y = Mathf.Lerp(here.Y, _aim.Y + 1f, 0.75f);
                    float flat = ((goal - here) with { Y = 0f }).Length();
                    _goal = flat >= 2f ? here + (goal - here) * (10f / flat) : he.PassFrom + 2f * (here - he.PassFrom);
                }
                else
                {
                    float off = Mathf.Lerp(Mind.Number("dist_continuous_bolt_min", 3f), Mind.Number("dist_continuous_bolt_max", 60f), 0.5f);
                    var way = (here - _aim) with { Y = 0f };
                    float apart = way.Length();
                    way = apart >= 0.25f ? way / apart : -Body.Forward;
                    _goal = _aim + way * (off - apart < -_slack ? apart - _slack : off - apart > _slack ? apart + _slack : off);
                    _goal.Y = _aim.Y + 0.75f * off;
                    _slack = Math.Clamp(_slack + (Mind.World.Obstructed(here, _goal) ? -1f : 1f), 0f, 10f);
                }
            }
            Body.Fare(_goal, he.Pass == 3 ? Eased(5f, 5f, 30f, 30f, _goal.DistanceTo(here)) : 30f, 0f, dt, true);
            Body.Regard(foe.Position);
        }

        public override void End() => Mind.Electro.Pass = Mind.Electro.Pass == 5 ? 1 : 0;
    }

    private sealed class Swoops : Volts
    {
        public override Word Advance(float dt) => Him.Pass switch { 2 => Word.Ranged1, 3 or 4 => Word.Ranged2, 5 => Word.Success, _ => Word.Stay };

        public override void End()
        {
            if (Him.Pass == 2) Him.Pass = 3;
            else if (Him.Pass == 3) (Him.PassFrom, Him.Pass) = (Body.Position, 4);
        }

        public override void Again() { }
    }

    private sealed class GoesToSign : Start
    {
        public GoesToSign() : base("electro_goto_point") { }

        public override void Begin()
        {
            base.Begin();
            var he = Mind.Electro;
            if (Resumed) return;
            he.Rise();
            var foe = Foe?.Position ?? Body.Position;
            he.Sign = he.Signs.Count == 0 ? null : he.Signs.MaxBy(s => ((s.Pose.Origin - foe) with { Y = 0f }).LengthSquared());
            if (he.Sign is { } sign) he.Aim(sign.Pose * new Vector3(0f, 0f, 3f), 3f, (5f, 5f, 15f, 30f));
        }

        public override Word Watch() => Resumed || Mind.Electro.Sign is not { } sign || Mind.World.Thing(Body, sign.Name) is not { Points: > 0f } ? Word.Failure : Word.Stay;
        public override Word Advance(float dt) => Mind.Electro.Sign == null ? Word.Failure : base.Advance(dt);
    }

    private sealed class Drains : Volts
    {
        private const float Longest = 5f;
        private Vector3 _at;
        private bool _done;

        public override void Begin()
        {
            if (Resumed || Him.Sign is not { } sign) return;
            Him.Rise();
            _at = sign.Pose * new Vector3(0f, 0f, 3f);
            Body.Pose("Power_Drain");
            Mind.World.Calls(Body, "start_drain_sign_power", new Named(sign.Name));
        }

        public override Word Advance(float dt)
        {
            if (Resumed || Him.Sign is not { } sign || Time > Longest) return Word.Failure;
            Body.Put(_at, -sign.Pose.Basis.Z);
            if (Mind._marks.Contains("TGT_DRAINED"))
            {
                Body.Unpose();
                _done = true;
            }
            return _done && !Body.Posing("Power_Drain") ? Word.Success : Word.Stay;
        }

        public override void Again() { }
    }

    private sealed class Haunts : Start
    {
        private const int Often = 5;
        private int _times;

        public Haunts() : base("electro_light_pole_attack") { }

        public override void Begin()
        {
            base.Begin();
            var he = Mind.Electro;
            he.Rise();
            (he.Enter, he.Exit, he.Phase, _times) = (he.Nearest, -1, 1, 0);
        }

        public override Word Watch()
        {
            if (Mind._marks.Contains("OUT_LIGHT_POLE")) _times++;
            if (Mind.Electro.Drained) return Word.Recharge;
            return _times > Often && !Body.Posing("Light_Pole_Teleport_Exit") ? Word.Success : Word.Stay;
        }
    }

    private sealed class GoesToPole : Volts
    {
        private const float There = 2f, Enough = 0.05f;
        private float _there;

        public override void Begin()
        {
            _there = 0f;
            Him.Rise();
        }

        public override Word Advance(float dt)
        {
            if (Him.At(Him.Enter) is not { } pole) return Word.Failure;
            float left = pole.At.DistanceTo(Body.Position);
            Body.Fare(pole.At, Mathf.Lerp(5f, 50f, Math.Clamp((left - 2.5f) / 22.5f, 0f, 1f)), 0f, dt);
            _there = left < There ? _there + dt : MathF.Max(0f, _there - 0.75f * dt);
            return _there > Enough ? Word.Success : Word.Stay;
        }
    }

    private sealed class Teleports : Volts
    {
        private bool _enters;
        private Vector3 _at;

        public override void Begin()
        {
            _enters = false;
            if (Him.Phase != 1 || Him.At(Him.Enter) is not { } pole)
            {
                Him.Phase = 0;
                return;
            }
            if (Him.At(Him.Exit) == null) Him.ChooseExit();
            if (Him.At(Him.Exit) == null)
            {
                Him.Phase = 0;
                return;
            }
            (Him.Phase, _enters, _at) = (2, true, pole.At);
            Body.Pose("Light_Pole_Teleport_Enter");
            Mind.World.Calls(Body, "enter_post", pole.At);
        }

        public override Word Advance(float dt)
        {
            if (Him.Phase == 2 && (Mind._marks.Contains("IN_LIGHT_POLE") || Time > 2f))
            {
                (Him.Phase, _enters, _at) = (3, false, Him.At(Him.Exit)!.At);
                Body.Pose("Light_Pole_Teleport_Exit");
                Mind.World.Calls(Body, "exit_post", _at);
                Body.Put(_at, Body.Forward);
            }
            else if (Him.Phase == 3 && (Mind._marks.Contains("OUT_LIGHT_POLE") || Time > 2.25f)) (Him.Phase, Him.Enter, Him.Exit) = (4, Him.Exit, -1);
            else if (Him.Phase == 4 && (!Body.Posing("Light_Pole_Teleport_Exit") || Time > 2.5f)) Him.Phase = 5;
            if (Foe is { } foe) Body.Look(foe.Position, dt);
            if (Him.Phase is >= 2 and <= 3) Body.Put(_at, Body.Forward);
            return Him.Phase == 5 ? Word.Success : Him.Phase < 2 ? Word.Failure : Word.Stay;
        }

        public override void End()
        {
            Him.Rise();
            Him.Phase = Him.Phase is 0 or 1 or 5 ? 1 : 0;
            if (_enters) Mind.World.Calls(Body, "enter_post_cancel");
            Body.Unpose();
        }

        public override void Again() { }
    }
}
