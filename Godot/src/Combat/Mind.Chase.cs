using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private const string Burden = "carry_sable", Walls = "crawl_layer", Legs = "biped_layer";

    private sealed class Portable : Step
    {
        public override void Begin() => Mind.World.Tells(Body, $"offer:{Burden}:pkupssflr:carry");

        public override Word Advance(float dt)
        {
            Body.Wait();
            return Word.Stay;
        }

        public override void Again() { }
    }

    private sealed class Lifts(bool up) : Step
    {
        private const float Patience = 1f;
        private bool _tried;

        public override void Begin() => Mind._strays = true;

        public override Word Advance(float dt)
        {
            Body.Wait();
            if (Body.Laden == up) return _tried ? Word.Success : Word.Failure;
            if (Time > Patience) return Word.Failure;
            if (Mind.Venom.Her is { } her)
            {
                _tried = true;
                Mind.World.Tells(Body, up ? $"take:{her}:{Burden}" : "release");
            }
            return Word.Stay;
        }

        public override void Again() { }
    }

    private bool Arrived(string part, float near = -1f)
    {
        if (Goal is not { } node) return false;
        if (near < 0f) near = node.Number("goto_radius") ?? Number("goto_radius", -1f);
        if (near < 0f) near = MathF.Max(0.25f, Body.Moves.Number(part, "default_goto_radius", 1.5f));
        return Body.Position.DistanceSquaredTo(node.Place) < near * near;
    }

    private float Pace(string part) => Goal?.Number("goto_speed") is > 0f and var told ? told : Number("goto_speed", -1f) is > 0f and var set ? set : Body.Moves.Number(part, "default_goto_speed", 4f);

    private string Onward(Word word)
    {
        if (word != Word.Success || Goal is not { } node) return "";
        if (node.Call != "") World.Tells(Body, "call:" + node.Call);
        return node.State;
    }

    private abstract class Leg : Step
    {
        private bool _lost;
        public override void Begin() => _lost = !Resumed && !Mind.NextNode();
        public override void Again() { }
        public override string Detour(Word word) => Mind.Onward(word);
        public sealed override Word Advance(float dt) => _lost || Mind.Goal is not { } node ? Word.Failure : Go(node, dt);
        protected abstract Word Go(PathGraph.Node to, float dt);
    }

    private sealed class RunsOn : Leg
    {
        protected override Word Go(PathGraph.Node to, float dt)
        {
            if (Mind.Arrived(Legs)) return Word.Success;
            Body.Travel(to.Place, Mind.Pace(Legs), 0.25f, dt);
            return Word.Stay;
        }
    }

    private sealed class GoesStraight : Leg
    {
        protected override Word Go(PathGraph.Node to, float dt)
        {
            if (Mind.Arrived(Flying)) return Word.Success;
            Body.Float(Body.Position.MoveToward(to.Place, Mind.Pace(Flying) * dt));
            Body.Look(to.Place, dt);
            return Word.Stay;
        }
    }

    private sealed class JumpsOn : StdJump
    {
        private const float Least = 8f, Share = 0.15f;
        private bool _lost, _high;
        private float _near;

        public override void Begin()
        {
            if (!Resumed)
            {
                _high = Mind.Goal?.Number("jump_prefer_height") is > 0f;
                _near = Mind.Goal?.Number("jump_goto_radius") ?? 0f;
                _lost = !Mind.NextNode();
            }
            base.Begin();
        }

        public override Word Advance(float dt)
        {
            if (!Body.Airborne) Body.Stay();
            return base.Advance(dt);
        }

        protected override Vector3? Goal() => _lost ? null : Mind.Goal?.Place;
        protected override Vector3 After() => Goal() is { } goal ? goal - From : Ahead;

        protected override void Spring(Vector3 goal)
        {
            var here = Body.Position;
            float over = _high ? MathF.Max(Least, Share * MathF.Abs(goal.Y - here.Y)) : Map(here.DistanceTo(goal), 10f, 300f, 4f, 30f);
            Body.Spring(goal, MathF.Max(goal.Y, here.Y) + over, State.Number("gravity_mod", 1f), Category, 0f);
        }

        protected override Word Aloft(Vector3 goal, float dt) => _near > 0f && Mind.Arrived(Legs, _near) ? Word.Success : Word.Stay;
        public override string Detour(Word word) => Mind.Onward(word);
    }

    private sealed class CrawlsOn : Leg
    {
        private const float Reach = 4f, Settles = 0.23f, Steep = 0.7324219f, Flat = 0.92f, Bevel = 0.3826834f, Slant = 0.5f, Toward = 0.35f;
        private const int Ways = 16;
        private Vector3 _wall, _here, _there, _way, _next, _slip;
        private Move? _round;
        private float _began;
        private bool _right, _clings;

        public override void Begin()
        {
            base.Begin();
            if (_clings = Body.Wall != null)
            {
                _wall = Body.Wall!.Value;
                return;
            }
            _wall = Find();
            Body.Show(Body.Airborne ? "Air_To_Crawl" : Body.Move?.State.StartsWith("webzip", StringComparison.OrdinalIgnoreCase) == true ? "Zip_to_Crawl" : "Run_to_Crawl");
        }

        private Vector3 Find()
        {
            foreach (var from in new[] { Body.Position, Mind.Goal?.Place ?? Body.Position })
            {
                (float Off, Vector3 Normal)? best = null;
                for (int i = 0; i < Ways; ++i)
                {
                    var way = Reach * Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / Ways);
                    if (Mind.World.Meets(from, from + way) is not { } hit || MathF.Abs(hit.Normal.Y) > Steep) continue;
                    float off = -(hit.Point - from).Dot(hit.Normal);
                    if (best == null || off < best.Value.Off) best = (off, hit.Normal);
                }
                if (best is { } found) return found.Normal;
            }
            return -Body.Forward;
        }

        protected override Word Go(PathGraph.Node to, float dt)
        {
            if (_round != null) return Round();
            if (Mind.Arrived(Walls)) return Word.Success;
            var here = Body.Position;
            var way = (to.Place - here).Slide(_wall);
            if ((_clings || Time > Settles) && !way.IsZeroApprox() && Turns(here, way.Normalized())) return Round();
            if (Body.Shown || Body.Loops)
            {
                Body.Show(_right ? "Crawl_R" : "Crawl_L");
                _right = !_right;
            }
            here += way.LimitLength(Mind.Pace(Walls) * dt);
            var foot = Mind.World.Meets(here + _wall, here - Reach * _wall) is { } hit && MathF.Abs(hit.Normal.Dot(_wall)) > Steep ? hit.Point : here - Body.Height * _wall;
            var on = here + _wall * (Body.Height - (here - foot).Dot(_wall));
            Body.Cling(_clings || Time >= Settles ? on : here.Lerp(on, Time / Settles), _wall, way.IsZeroApprox() ? Vector3.Up : way);
            return Word.Stay;
        }

        private bool Turns(Vector3 here, Vector3 way)
        {
            bool inside = Mind.World.Meets(here, here + Reach * way) is { } across && MathF.Abs(across.Normal.Y) <= Steep && across.Normal.Dot(way) < -Toward;
            var (place, normal) = inside ? Mind.World.Meets(here, here + Reach * way)!.Value : default;
            if (!inside)
            {
                var beyond = here + Reach * way;
                if (Mind.World.Meets(here, beyond) != null || Mind.World.Meets(beyond, beyond - (Body.Height + 1f) * _wall) != null) return false;
                beyond -= (Body.Height + 0.5f) * _wall;
                if (Mind.World.Meets(beyond, beyond - Reach * way) is not { } behind || MathF.Abs(behind.Normal.Y) > Steep || behind.Normal.Dot(way) < Toward) return false;
                (place, normal) = behind;
            }
            if (normal.Dot(_wall) > Flat) return false;
            float side = normal.Dot(_wall.Cross(way)) * (inside ? -1f : 1f);
            string name = (inside ? "Crawl_Int_Trans" : "Crawl_Ext_Trans") + (normal.Dot(_wall) >= Bevel ? "_135" : "") + (side >= Slant ? "_R" : side <= -Slant ? "_L" : "");
            if (Body.Moves.State(name) is not { } round) return false;
            var end = here + new Basis(_wall.Cross(way), _wall, way) * Body.Moves.Carries(round);
            float over = Body.Height - (end - place).Dot(normal);
            if (inside ? over < 0f : over > 0f) return false;
            (_round, _here, _there, _way, _next, _slip, _began) = (round, here, end + over * normal, way, normal, over * normal, Time);
            Body.Show(round);
            return true;
        }

        private Word Round()
        {
            float share = (Time - _began) / _round!.Once;
            if (share < 1f)
            {
                Body.Cling(_here + Mathf.SmoothStep(0f, 1f, share) * _slip, _wall, _way);
                return Word.Stay;
            }
            Body.Cling(_there, _next, new Quaternion(_wall, _next) * _way);
            if (Body.Moves.State("Crawl_L") is { } on) Body.Show(on with { Blend = 0f });
            (_wall, _round, _clings, _right) = (_next, null, true, true);
            return Word.Stay;
        }
    }

    private sealed class ZipMemory
    {
        public const float Speed = 30f;
        private const float Drift = 5f;
        private Vector3 _first;
        public Vector3 To { get; private set; }
        public Vector3 From { get; private set; }
        public float Near { get; private set; }
        public float Far { get; private set; }
        public string Clips { get; private set; } = "";

        public void Throw(Vector3 from, Vector3 to, string clips = "WEB_ZIP", float near = 2.5f, float far = 30f) => (From, To, _first, Clips, Near, Far) = (from, to, to, clips, near, far);

        public void Aim(Vector3 to) => To = _first + (to - _first).LimitLength(Drift);
    }

    private readonly ZipMemory _zip = new();

    private sealed class ZipsOn : Leg
    {
        private bool _off;

        public override void Begin()
        {
            base.Begin();
            if (Mind.Goal is { } node) Mind._zip.Throw(Body.Position, node.Place, "Web_Zip_AI", 1.5f, float.MaxValue);
        }

        protected override Word Go(PathGraph.Node to, float dt)
        {
            if (Mind.Arrived(Legs)) return Word.Success;
            if (_off || Mind._graphs(State.Text("layer_to_launch")) is not { } graph) return Word.Failure;
            _off = true;
            Mind.Layers().Last(l => l.State == State).Launch(graph, true);
            return Word.Stay;
        }

        public override Word Watch() => Mind.Arrived(Legs) ? Word.Success : Word.Stay;
    }

    private abstract class Zip : Step
    {
        protected ZipMemory Line => Mind._zip;
        public override void Again() { }
    }

    private sealed class ZipThrows(int which) : Zip
    {
        private const float Longest = 0.5f;
        private Vector3 _at;

        public override void Begin()
        {
            _at = Body.Position;
            if (which == 0) Body.Show(Body.Draws(Line.Clips));
        }

        public override Word Advance(float dt)
        {
            Body.Float(_at);
            Body.Turn(Line.To - _at, 10f * dt);
            return Time > Longest || Body.Passed("ANIM_ACTION") > which ? Word.Success : Word.Stay;
        }
    }

    private class ZipFlies : Zip
    {
        private const float Soon = 0.1f, Stuck = 0.15f;
        private float _held;

        public override Word Advance(float dt)
        {
            Vector3 here = Body.Position, way = Line.To - here;
            if (Time > Soon && (way.Length() < Line.Near || here.DistanceTo(Line.From) > Line.Far || way.Dot(here - Line.From) < 0f)) return Word.Success;
            if (Body.Shown && Body.Move?.State != "webzip_fly_state") Body.Show(Body.Move?.State == "webzip_takeoff_state" ? "webzip_takeoff_to_fly_state" : "webzip_fly_state");
            var step = way.LimitLength(ZipMemory.Speed * dt);
            if (Mind.World.Obstructed(here, here + step))
            {
                if ((_held += dt) > Stuck) return Word.Failure;
                step = Vector3.Zero;
            }
            else _held = 0f;
            Body.Float(here + step);
            Body.Turn(way, 10f * dt);
            return Word.Stay;
        }
    }

    private sealed class ZipStrikes : Strike
    {
        private const float Slows = 3f, Sinks = 0.5f;
        private float _speed = ZipMemory.Speed;
        private Vector3 _way;

        public override void Glide(float dt)
        {
            if (!Body.Rides) return;
            Vector3 here = Body.Position, way = Mind._zip.To - here;
            bool on = (here - Mind._zip.From).Dot(way) > 0f;
            if (on) _way = way.Normalized();
            _speed = Mathf.Lerp(_speed, on ? ZipMemory.Speed : 0f, MathF.Min(1f, Slows * dt));
            var next = here + (_way * _speed + Vector3.Down * Sinks) * dt;
            if (Mind.World.Obstructed(here, next + 0.5f * _way)) next = here;
            if (Mind.World.Ground(here) is { } ground) next.Y = MathF.Max(next.Y, MathF.Min(here.Y, ground + Body.Stature));
            Body.Float(next);
        }
    }

    private sealed class ZipLands : Zip
    {
        public override void Begin() => Body.Show("webzip_land_state");
        public override Word Advance(float dt) => Body.Shown ? Word.Success : Word.Stay;
    }

    private sealed class GuardsHer : Step
    {
        private const float Claws = 25f, Tentacles = 144f;

        public override void Begin()
        {
            var venom = Mind.Venom;
            if (!Resumed)
            {
                venom.Again();
                Mind._answer.Forget(Body.Health.Points);
            }
            venom.Engage = Mind.Number("engage_timer");
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Foe is null)
            {
                Body.Wait();
                return Word.Stay;
            }
            var venom = Mind.Venom;
            Mind.Closes(dt);
            if (venom.Engage <= 0f && !venom.Beside) return Word.ChangedTarget;
            if (Mind.Throws()) return Word.Ranged;
            if (venom.Attack > 0f || venom.SoonAway > Tentacles) return Word.Stay;
            Mind._next = Mind.Pick(venom.SoonAway <= Claws ? "PPT_Combo" : "TTT_Combo");
            return Mind._next != null ? Word.Success : Word.Stay;
        }
    }

    private sealed class TurnsOnHer : Step
    {
        private const float Claws = 25f, Comes = 100f, Smells = 75f;

        public override void Begin()
        {
            if (Mind.Venom.Her is { } her) Mind.World.Pursues(Body, her);
            Mind._strays = true;
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Foe is null)
            {
                Body.Wait();
                return Word.Failure;
            }
            var venom = Mind.Venom;
            Mind.Closes(dt);
            if (Mind.World.Known(Body, Rival) is { } hero && hero.Position.DistanceSquaredTo(Body.Position) < Comes) return Word.Failure;
            if (Body.Health.Points != Body.Health.Most && Mind.World.Hungers(Body, Smells)) return Word.Feed;
            if (venom.Attack > 0f || venom.SoonAway > Claws) return Word.Stay;
            Mind._next = Mind.Pick("Attack_Sable");
            return Mind._next != null ? Word.Success : Word.Stay;
        }
    }

    private sealed class FeedsOn : Step
    {
        private const float Near = 3f, Beside = 1f;

        public override void Begin() => Mind._strays = true;
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind.World.Stalks(Body) is not { } prey) return Word.Failure;
            if (Body.Position.DistanceTo(prey) <= Near) return Word.Success;
            Body.Travel(prey, Body.Moves.Number(Legs, "default_goto_speed", 4f), Beside, dt);
            return Word.Stay;
        }
    }

    private bool _strays;

    private void Closes(float dt)
    {
        if (Body.Leash is var (middle, radius) && radius >= 0f && Venom.Target.DistanceTo(middle) > radius)
        {
            Body.Wait();
            return;
        }
        Body.Go(Venom.Target with { Y = Body.Position.Y }, Map(MathF.Sqrt(Venom.Away), 3.5f, 20f, 1f, 16f), Number("approach_distance", 3.5f), dt);
        Body.Look(Venom.Target, dt);
    }

    static partial void AddChase()
    {
        Known[0xD7] = () => new Portable();
        Known[0x1B0] = () => new Lifts(true);
        Known[0x1BF] = () => new Lifts(false);
        foreach (int kind in new[] { 0x12D, 0x12E }) Known[kind] = () => new Skip();
        Known[0x1B1] = () => new RunsOn();
        Known[0x189] = () => new GoesStraight();
        Known[0x1BB] = () => new JumpsOn();
        Known[0x1B4] = () => new CrawlsOn();
        Known[0x1C7] = () => new ZipsOn();
        Known[0x1A2] = () => new ZipThrows(0);
        Known[0x1A3] = () => new ZipThrows(1);
        Known[0x19B] = () => new ZipStrikes();
        Known[0x19C] = () => new ZipFlies();
        Known[0x19D] = () => new ZipLands();
        Known[0x19F] = () => new ZipLands();
        Known[0x1BD] = () => new GuardsHer();
        Known[0x1BE] = () => new FeedsOn();
        Known[0x1C0] = () => new TurnsOnHer();
    }
}
