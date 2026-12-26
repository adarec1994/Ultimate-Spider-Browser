using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class RhinoMemory(Mind mind)
    {
        private const float Edge = -1050f, Walking = 4f, Charging = 6f, Clearing = 25f, Bump = 2f;
        public const float Whole = 20f, Sudden = 1.5f, Calm = 10f;
        public bool Open;
        public float Opens, Closes;
        public float Patience = 5f;
        public float Since, Wall, Choice;
        public float Throws, Behind;
        public int Dashes, Punches, Walls;
        public bool Runs;
        public readonly Dictionary<Word, float> Last = [];
        public static float? Jolt;
        private readonly float _girth = mind.Body.Girth = 1.3f;
        public void Into(Mind other) => mind = other;

        public void Advance(float dt)
        {
            var body = mind.Body;
            if (mind.Number("is_phase_2") != 0f && body.Position.X < Edge) body.Put(body.Position with { X = Edge });
            Since += dt;
            if (!Open) Patience -= dt;
            if (Opens > 0f && (Opens -= dt) < 0f) Show();
            if (Closes > 0f && mind._foe is not { Clings: true })
            {
                Closes -= dt;
                Patience = Calm;
                if (Closes < 0f) Shut();
            }
            Wall += dt;
            mind.World.Scatter(body, Runs ? Charging : Walking, Clearing, Bump);
        }

        public void Show()
        {
            Open = true;
            mind.World.Tells(mind.Body, "RHINO_WINDOW_OPEN");
        }

        public void Shut()
        {
            Open = false;
            mind.World.Tells(mind.Body, "RHINO_WINDOW_CLOSE");
        }

        public void Toggle()
        {
            Patience = Calm;
            if (Open) Closes = Whole;
            else Opens = Sudden;
        }
    }

    private RhinoMemory? _rhino;
    private RhinoMemory Rhino => _rhino ??= new RhinoMemory(this);

    static partial void AddRhino()
    {
        Known[0xC1] = () => new RhinoFaces();
        Known[0xC2] = () => new RhinoHitsWall();
        Known[0xC3] = () => new RhinoStands(1f, 1f);
        Known[0xC4] = () => new RhinoCharges();
        Known[0xC5] = () => new RhinoStops();
        Known[0xC8] = () => new RhinoFights();
        Known[0xC9] = () => new RhinoStands(3f, 0f);
        Known[0xCA] = () => new RhinoWants();
        Known[0x12C] = () => new RhinoPulls();
        Known[0xCD] = () => new RhinoLaunches(false);
        Known[0xCE] = () => new RhinoLaunches(true);
        Known[0xD0] = () => new RhinoRuns();
        Known[0xB9] = () => new ThrowProps();
        Known[0xD1] = () => new RhinoCarries();
        Known[0xD2] = () => new RhinoPunches();
        Known[0xD3] = () => new RhinoRetaliates();
        Known[0xD4] = () => new RhinoSelects();
        Known[0xD5] = () => new RhinoWaits();
    }

    private static float Off(Vector3 place, Vector3 from, Vector3 to) => Geometry3D.GetClosestPointToSegment(place, from, to).DistanceTo(place);

    private static float Map(float value, float from, float to, float low, float high) =>
        from == to ? low : Mathf.Lerp(low, high, Math.Clamp((value - from) / (to - from), 0f, 1f));

    private static float? Meets(Vector3 from, float speed, Vector3 place, Vector3 going)
    {
        var gap = place - from;
        float a = going.LengthSquared() - speed * speed, b = 2f * gap.Dot(going), c = gap.LengthSquared();
        if (MathF.Abs(a) < 1e-4f) return b < 0f ? -c / b : null;
        float root = b * b - 4f * a * c;
        if (root < 0f) return null;
        root = MathF.Sqrt(root);
        float one = (-b - root) / (2f * a), two = (-b + root) / (2f * a);
        if (one > two) (one, two) = (two, one);
        return one > 0f ? one : two > 0f ? two : null;
    }

    private float Turning => Number("turn_rate", 5f);

    private sealed class RhinoSelects : Step
    {
        public override Word Advance(float dt)
        {
            Mind.Rhino.Since = 0f;
            return Word.Success;
        }
    }

    private sealed class RhinoWaits : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            return Time > State.Number("wait_time", 1f) ? Word.Failure : Word.Stay;
        }

        public override void Again() { }
    }

    private sealed class RhinoFights : Step
    {
        private const float Close = 3f, Settled = 0.4f, Fresh = 5f, Later = 25f, Reach = 40f, Handy = 7f, Afar = 10f, Due = 1.2f, Remote = 14f;

        private static readonly (Word What, bool Open, float Pause, float Ahead, float Near, float Far, float Then, float Until, float Left, float Right)[] Choices =
        [
            (Word.Melee1, false, 1f, 0f, 0f, 4f, 0f, 4.5f, -70f, 25f), (Word.Melee2, false, 1f, 0f, 0f, 4f, 0f, 4.5f, -25f, 70f),
            (Word.Melee1, false, 1f, 0.7f, 0f, 5f, 0f, 3.5f, -70f, 25f), (Word.Melee2, false, 1f, 0.7f, 0f, 5f, 0f, 3.5f, -25f, 70f),
            (Word.Melee9, false, 0.2f, 0.5f, 0f, 6f, 0f, 4.5f, -85f, 85f), (Word.Melee10, false, 0.2f, 0.5f, 0f, 6f, 0f, 4.5f, -85f, 85f),
            (Word.Melee11, false, 0.2f, 0.5f, 0f, 6f, 0f, 4.5f, -85f, 85f), (Word.Ranged2, false, 0.5f, 1f, 5f, 20f, 10f, 15f, -70f, 70f),
            (Word.Melee3, true, 0.5f, 0.5f, 0f, 5f, 0f, 3f, -180f, 180f), (Word.Ranged2, true, 0.5f, 1f, 5f, 20f, 10f, 15f, -180f, 180f)
        ];

        public override void Again() => Time = 0f;

        public override Word Advance(float dt)
        {
            var rhino = Mind.Rhino;
            if (Time > Settled) rhino.Choice += dt;
            if (Foe is not { } foe || Body.Ridden) Body.Wait();
            else
            {
                if (rhino.Open && rhino.Closes <= 0f) rhino.Closes = RhinoMemory.Whole;
                if (Body.Go(foe.Position, 2.7f, Close, dt, Mind.Turning, true)) Body.Look(foe.Position, dt);
            }
            return Decide(dt);
        }

        private Word Decide(float dt)
        {
            var rhino = Mind.Rhino;
            if (Foe is not { } foe) return Word.Stay;
            if (rhino.Since < Fresh)
            {
                rhino.Opens = Later;
                return !rhino.Open && !foe.Reeling ? Word.Ranged1 : Word.Stay;
            }
            if (foe.Clings && (rhino.Open || rhino.Patience > 0.4f))
                return Mind.World.Load(Body, null) is { } car && car.Pose.Origin.DistanceTo(Body.Position) < Reach ? Word.Ranged1 : Word.Chase;
            if (Body.Ridden) return Word.Attach;
            float distance = Mind.Distance, angle = Mathf.RadToDeg(Mind.Bearing(foe.Position));
            rhino.Throws = MathF.Max(0f, rhino.Throws - dt);
            if (rhino.Open || distance <= Afar || rhino.Throws <= Due) rhino.Throws += 1.5f * dt;
            else if (Mind.World.Load(Body, null) is { } near && near.Pose.Origin.DistanceTo(Body.Position) < Handy) return Word.Ranged1;
            if (!rhino.Open && foe.Aloft && Time > Settled)
            {
                var soon = foe.Position + 0.3f * foe.Speed;
                if (soon.Y > Body.Position.Y + 0.1f && soon.DistanceTo(Body.Position) < 4.5f && MathF.Abs(angle) < 75f) return Word.Melee4;
            }
            if (distance < Remote && rhino.Patience < 0f)
            {
                rhino.Toggle();
                return Word.Ranged6;
            }
            if (foe.Reeling || Time <= Settled) return Word.Stay;
            var fitting = new List<Word>();
            foreach (var choice in Choices)
            {
                float then = (foe.Position + choice.Ahead * foe.Speed).DistanceTo(Body.Position);
                if (choice.Open == rhino.Open && distance > choice.Near && distance < choice.Far && then > choice.Then && then < choice.Until && angle > choice.Left && angle < choice.Right &&
                    rhino.Choice - rhino.Last.GetValueOrDefault(choice.What, -100f) > choice.Pause) fitting.Add(choice.What);
            }
            if (fitting.Count == 0) return Word.Stay;
            var word = fitting[Mind.World.Random.Next(fitting.Count)];
            rhino.Last[word] = rhino.Choice;
            return word;
        }
    }

    private sealed class RhinoStands(float speed, float near) : Step
    {
        private const float Close = 3f, Ahead = 0.7f, Soon = 0.6f, Far = 6f;

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe || Body.Ridden)
            {
                Body.Wait();
                return Foe != null ? Word.Attach : Word.Stay;
            }
            Body.Go(foe.Position, speed, MathF.Max(Close, near), dt, Mind.Turning, true);
            Body.Look(foe.Position, dt);
            var way = (foe.Position - Body.Position).Normalized();
            Vector3 there = foe.Position with { Y = Body.Position.Y }, soon = (foe.Position + Soon * foe.Speed) with { Y = Body.Position.Y };
            if (way.Dot(Body.Forward) > Ahead && Off(Body.Position, there, soon) < Close)
                return Mind.Bearing(foe.Position) >= 0f ? Word.Melee2 : Word.Melee1;
            return Mind.Distance > Far ? Word.Chase : Word.Stay;
        }
    }

    private sealed class RhinoLaunches(bool strikesBack) : Start
    {
        public override void Begin()
        {
            var rhino = Mind.Rhino;
            (rhino.Runs, rhino.Wall) = (true, 0f);
            if (strikesBack) rhino.Dashes = 0;
        }

        public override Word Watch() => Body.Ridden || strikesBack && Foe is { Clings: true } ? Word.Success : Word.Stay;

        public override void End()
        {
            Mind.Rhino.Runs = false;
            if (strikesBack) Mind.Rhino.Patience = RhinoMemory.Calm;
        }
    }

    private sealed class RhinoFaces : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Foe is not { } foe) return Word.Failure;
            Body.Turn(foe.Position - Body.Position, Mind.Turning * dt);
            if (foe.Reeling) return Word.Stay;
            return MathF.Abs(Mathf.RadToDeg(Mind.Bearing(foe.Position))) < 45f || Time > 2.5f ? Word.Success : Word.Stay;
        }

        public override void Again() { }
    }

    private Vector3? Cut(Foe foe)
    {
        const float Fast = 30f, Longest = 20f;
        if (Meets(Body.Position, Fast, foe.Position, foe.Speed) is not (> 0f and < Longest and var time)) return null;
        var way = (foe.Position + time * foe.Speed - Body.Position).Normalized();
        return way.Dot(Body.Forward) > Narrow ? way : null;
    }

    private static readonly float Narrow = MathF.Cos(Mathf.DegToRad(65f));

    private sealed class RhinoCharges : Step
    {
        private const float Edge = -1050f, Lead = 2.5f, Wall = 5f, Tired = 20f, Longest = 15f;
        private Vector3 _way;

        public override void Begin()
        {
            _way = Body.Forward;
            Mind.Rhino.Behind = 0f;
            Mind.Rhino.Shut();
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe) return Word.Success;
            var rhino = Mind.Rhino;
            var ahead = Body.Position + Body.Forward * Lead;
            float distance = foe.Position.DistanceTo(ahead);
            if ((foe.Position - ahead).Normalized().Dot(Body.Forward) < Narrow) _way = Body.Forward;
            rhino.Behind += dt;
            if (Mind.Cut(foe) is { } cut)
            {
                _way = cut;
                rhino.Behind = MathF.Max(0f, rhino.Behind - 1.5f * dt);
            }
            float turn = MathF.Min(Map(distance, 5f, 15f, 1f, 3f), Map(rhino.Wall, 6f, 3f, 0f, 3f));
            bool stopped = Mind.World.Obstructed(Body.Position, Body.Position + Body.Forward * Wall) || !Body.Run(_way, 5f, turn, dt);
            if (rhino.Behind > Tired) return Word.Freeze;
            if (stopped) return Word.Land;
            if (Off(foe.Position, Body.Position, Body.Position + Body.Forward * 6f) < 4f) return Word.Ranged;
            if (Body.Position.X + 10f * Body.Forward.X < Edge && Body.Forward.X < -0.1f) return Word.Land;
            return Time > Longest ? Word.Success : Word.Stay;
        }
    }

    private sealed class RhinoStops : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Mind.World.Obstructed(Body.Position + Body.Forward * 0.6f, Body.Position + Body.Forward * 3.6f)) return Word.Land;
            return Time > 0.3f ? Word.Success : Word.Stay;
        }
    }

    private sealed class RhinoHitsWall : Step
    {
        public override void Begin()
        {
            var rhino = Mind.Rhino;
            rhino.Wall = 0f;
            if (Foe is { Clings: true } foe)
            {
                var gap = foe.Position - Body.Position;
                RhinoMemory.Jolt ??= Map(new Vector2(gap.X, gap.Z).Length(), 15f, 10f, 0f, 10f);
                if (RhinoMemory.Jolt > 0f) Mind.World.Harms(Body, new Blow(RhinoMemory.Jolt.Value, Harm.Crushed, gap, "HitReact"));
            }
            if (++rhino.Walls <= 2) Body.Show("HitWall1");
            else
            {
                rhino.Walls = 0;
                Body.Show("HitWall2");
                rhino.Show();
            }
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (!Body.Shown) return Word.Stay;
            if (Foe is not { } foe || Mind.Distance <= 10f) return Word.Success;
            return (foe.Position - Body.Position).Normalized().Dot(Body.Forward) > 0.7f ? Word.Ranged : Word.Ranged1;
        }
    }

    private sealed class RhinoRetaliates : Step
    {
        public override Word Advance(float dt)
        {
            var rhino = Mind.Rhino;
            rhino.Choice += dt;
            if (Foe is not { } foe || Body.Ridden)
            {
                Body.Wait();
                return Word.Stay;
            }
            Body.Run(Mind.Cut(foe) ?? foe.Position - (Body.Position + Body.Forward * 2.5f), 3f, Mind.Turning, dt);
            if (rhino.Dashes >= 2) return Word.Success;
            var ahead = Body.Position + Body.Forward * 2f;
            var going = foe.Speed with { Y = 0f };
            if ((foe.Position - Body.Position).Dot(Body.Forward) <= 0f || Off(ahead, foe.Position + 0.25f * going, foe.Position + going) >= 10f) return Word.Stay;
            rhino.Dashes++;
            return Word.Ranged4;
        }

        public override void Again() { }
    }

    private sealed class RhinoWants : Step
    {
        private IChore? _chore;
        public override void Begin() => _chore = Mind.World.Chore(Body, "GN_GASTANK");
        public override string Detour(Word word) => word == Word.Success && _chore is { Ready: true } ? "interaction" : "";

        public override Word Advance(float dt)
        {
            if ((_chore ??= Mind.World.Chore(Body, "GN_GASTANK")) is not { } chore) return Word.Failure;
            if (chore.Ready) return Word.Success;
            Body.Go(chore.Place, 3f, 0.5f, dt, Mind.Turning, true);
            return Word.Stay;
        }
    }

    private sealed class RhinoPulls : Step
    {
        private IChore? _chore;

        public override void Begin()
        {
            Body.Wait();
            _chore = Mind.World.Chore(Body, "GN_GASTANK");
            _chore?.Begin();
        }

        public override void Again() { }
        public override Word Advance(float dt) => _chore == null ? Word.Failure : _chore.Result switch { null => Word.Stay, true => Word.Success, _ => Word.Failure };
    }

    private sealed class RhinoPunches : Step
    {
        private static readonly Vector3 One = new(-1260f, 0f, -649f), Other = new(-1230f, 0f, -631f);
        private static readonly float[] Waits = [2f, 1f, 1f];

        public override Word Advance(float dt)
        {
            var rhino = Mind.Rhino;
            if (rhino.Punches >= 3)
            {
                rhino.Punches = 0;
                return Word.Success;
            }
            if (Foe is not { } foe || Body.Ridden)
            {
                Body.Wait();
                return Foe != null ? Word.Attach : Word.Stay;
            }
            if (Off(foe.Position, One, Other) < 10f) Body.Go(foe.Position, 3f, 3f, dt, Mind.Turning, true);
            else Body.Wait();
            Body.Turn(foe.Position - Body.Position, Mind.Turning * dt);
            var gap = foe.Position - Body.Position;
            if (new Vector2(gap.X, gap.Z).Length() > 70f || Time > 3f)
            {
                rhino.Punches = 0;
                return Word.Success;
            }
            if (Mind.Number("do_not_punch") != 0f || Time <= Waits[rhino.Punches] || Mind.Distance >= 6f) return Word.Stay;
            rhino.Punches++;
            return Mind.Number("in_the_cement") != 0f ? Word.Melee6 : Word.Melee3;
        }

        public override void Again() { }
    }

    private sealed class RhinoCarries : Step
    {
        private const string Slam = "Back_Body_Slam", Hit = "BigHit", After = "BigHitOut";
        private bool _hit, _reels;
        private int _more;
        private float _calm;

        public override void Begin()
        {
            (_hit, _reels, _more, _calm) = (false, false, 0, 0f);
            Body.Wait();
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            var rhino = Mind.Rhino;
            if (rhino.Open) rhino.Closes = 0.1f;
            bool busy = Body.Shows(Slam) || Body.Shows(Hit) || Body.Shows(After);
            if (busy && Body.Shown)
            {
                Body.Wait();
                busy = false;
            }
            bool rests = !busy;
            if (Time > 1.4f && !_reels && !_hit && !busy && Body.Ridden) Body.Show(Slam);
            if (Mind._felt > 0)
            {
                _calm = 0f;
                if (_hit) _more++;
                else
                {
                    (_hit, _reels, _more) = (true, true, 0);
                    if (!Body.Shows(Slam)) Body.Show(Hit);
                }
            }
            else if (_reels && ((_calm += dt) > 0.8f || _more > 10))
            {
                _reels = false;
                Body.Show(After);
            }
            if (!rhino.Open && Mind.Number("gas_tank_exist") == 0f) Mind.World.Tells(Body, "ANIM_ACTION");
            if (Body.Ridden)
            {
                if (Mind._marks.Contains("ATTACK") && Body.Shows(Slam)) Mind.World.Harms(Body, new Blow(10f, Harm.Crushed, Vector3.Zero));
                return Word.Stay;
            }
            if (rhino.Open)
            {
                rhino.Closes = rhino.Opens = 0f;
                rhino.Shut();
            }
            if (!rests) return Word.Stay;
            return Mind.Number("gas_tank_exist") != 0f || Body.Health.Fraction >= 0.35f ? Word.Failure : Word.Retaliate2;
        }
    }

    private sealed class RhinoRuns : GoToNode
    {
        public override Word Advance(float dt)
        {
            if (Foe is { Aloft: false } foe && Body.Speed.Length() > 1f)
            {
                var gap = foe.Position - Body.Position;
                if (gap.Dot(Body.Speed) > 0f && new Vector2(gap.X, gap.Z).Length() < Mind.Number("rhino_collide_radius", 2f))
                {
                    var way = (gap with { Y = 0f }).Normalized();
                    float force = Mind.Number("collide_knockback_force", 30f);
                    Mind.World.Harms(Body, new Blow(Mind.Number("collide_knockback_damage", 10f), Harm.Directed, way, "Bulldozed_By_Rhino") { Push = way * force + Vector3.Up * force / 3f });
                }
            }
            return base.Advance(dt);
        }
    }

    private sealed class ThrowProps : Step
    {
        private int _thrown;

        private T Setting<T>(string name, T fallback) => Mind.Goal is { } node && node.Settings.GetValueOrDefault(name) is { } found ?
            found is T same ? same : typeof(T) == typeof(float) && found is int whole ? (T)(object)(float)whole : fallback : fallback;

        public override void Begin()
        {
            _thrown = 0;
            string category = Setting("als_category", "throw_prop");
            if (!Body.Show(category)) Body.Show("Throw_Prop");
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind._marks.Contains("ATTACK") || Mind._marks.Contains("ANIM_ACTION")) Throw();
            return Body.Shown ? Word.Success : Word.Stay;
        }

        private void Throw()
        {
            string name = Setting(_thrown >= 1 ? "prop_name2" : "prop_name", "");
            _thrown++;
            if (name == "") return;
            float aside = Mathf.DegToRad(Setting("xz_angle", 0f)), up = Mathf.DegToRad(Setting("y_angle", 0f)), speed = Setting("velocity", 10f);
            var ahead = Body.Forward;
            var right = new Vector3(ahead.Z, 0f, -ahead.X);
            var way = (right * MathF.Sin(aside) + ahead * MathF.Cos(aside)) * (1f - MathF.Sin(up)) + Vector3.Up * MathF.Sin(up);
            Mind.World.Hurls(Body, name, way * speed, 2.5f, 0.5f);
        }
    }
}
