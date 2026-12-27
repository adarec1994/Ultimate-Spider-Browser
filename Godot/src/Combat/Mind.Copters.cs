using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class CopterMemory(Mind mind)
    {
        private const float Steep = 30f, Blind = 2f, Behind = 120f;
        private const int Places = 3;
        private static (Mind? Who, ulong When) _turn;
        private Vector3 _side = Vector3.Right, _eye;
        private float _left, _since = 1000f, _pace;
        public Vector3 Goal { get; private set; } = mind.Body.Position;
        public float Near => mind.Number("chopper_goto_radius", 3f);
        private float Roll => mind.Chance;
        public void Into(Mind other)
        {
            if (_turn.Who == mind) _turn.Who = other;
            mind = other;
        }

        public void Advance(float dt)
        {
            _since += dt;
            if (_turn.Who == mind) _turn.When = Engine.GetPhysicsFrames();
            if ((_left -= dt) < 0f)
            {
                _left = (0.75f + 0.5f * Roll) * mind.Number("chopper_upd_arnd_target_min", 10f);
                _side = Vector3.Right.Rotated(Vector3.Up, MathF.Tau * Roll);
            }
            var body = mind.Body;
            if (body.Stance != Stance.Striking) return;
            if (!_eye.IsZeroApprox()) body.Regard(body.Position + _eye);
            if (body.Position.DistanceTo(Goal) > Near) body.Drift(Goal, _pace, dt);
        }

        private float Height(Foe foe)
        {
            float low = mind.Number("chopper_min_y_dist_to_target"), high = mind.Number("chopper_max_y_dist_to_target");
            return Mathf.Lerp(0f, high - low, Roll) + MathF.Max(foe.Position.Y + low, mind.Number("chopper_min_height", float.MinValue));
        }

        private Vector3[] Round(Foe foe, float far, float degrees)
        {
            float height = Height(foe), turned = Roll / 4f, span = Mathf.DegToRad(degrees) / Places;
            var soon = foe.Position + mind.Number("chopper_predict_time") * foe.Speed;
            return [.. Enumerable.Range(0, Places).Select(i => (soon + far * _side.Rotated(Vector3.Up, span * (i + turned))) with { Y = height })];
        }

        public bool Chooses(Foe foe)
        {
            float far = Mathf.Lerp(mind.Number("chopper_min_xz_dist_to_target"), mind.Number("chopper_max_xz_dist_to_target"), Roll), best = float.MinValue;
            foreach (var place in Round(foe, far, 360f))
            {
                float worth = ((place - foe.Position) with { Y = 0f }).Normalized().Dot(_side);
                if (place.DistanceTo(mind.Body.Position) < Steep && mind.World.Obstructed(mind.Body.Position, place)) worth -= Blind;
                if (worth > best && !mind.World.Obstructed(foe.Position, place)) (best, Goal) = (worth, place);
            }
            return best > float.MinValue;
        }

        public void Stays() => Goal = mind.Body.Position;

        public bool Vanishes(Foe foe)
        {
            var (eye, look) = mind.World.Camera;
            var body = mind.Body;
            if ((body.Position - eye).Dot(look) > 0f) return false;
            _side = -look;
            float best = 0f;
            Vector3? found = null;
            foreach (var place in Round(foe, 0.5f * mind.Number("chopper_teleport_xz_dist"), Behind))
            {
                float seen = (place - eye).Normalized().Dot(look);
                if (seen >= best || mind.World.Obstructed(foe.Position, place) || Tight(place)) continue;
                (best, found) = (seen, place);
            }
            if (found is not { } there) return false;
            body.Put(there);
            return true;
        }

        private bool Tight(Vector3 place) =>
            new[] { Vector3.Right, Vector3.Back, Vector3.Up }.Any(way => mind.World.Obstructed(place - mind.Body.Stature * way, place + mind.Body.Stature * way));

        public float Pace()
        {
            float near = Near, brakes = mind.Number("chopper_brake_radius", near), share = (Goal.DistanceTo(mind.Body.Position) - near) / MathF.Max(0.001f, brakes - near);
            return Mathf.Lerp(mind.Number("chopper_speed_min"), mind.Number("chopper_speed"), Math.Clamp(share, 0f, 1f));
        }

        public void Flies(Foe? foe, float dt)
        {
            if (foe is { } he) _eye = he.Position - mind.Body.Position;
            if (foe != null) mind.Body.Regard(mind.Body.Position + _eye);
            mind.Body.Drift(Goal, _pace = Pace(), dt);
        }

        public void Slows(float dt) => mind.Body.Drift(Goal, _pace = mind.Number("chopper_speed_min"), dt);

        public bool May(Foe foe)
        {
            var way = mind.Body.Position - foe.Position;
            float flat = (way with { Y = 0f }).Length();
            return _since >= mind.Number("chopper_min_time_between_attack") && flat >= mind.Number("chopper_min_dist_xz_attack") && flat <= mind.Number("chopper_max_dist_xz_attack", 10000f) &&
                way.Y >= mind.Number("chopper_min_dist_y_attack", -10000f) && way.Y <= mind.Number("chopper_max_dist_y_attack", 10000f);
        }

        public bool Begins()
        {
            _since = 0f;
            ulong now = Engine.GetPhysicsFrames();
            if (_turn.Who != null && _turn.Who != mind && now - _turn.When < 5) return false;
            _turn = (mind, now);
            return true;
        }

        public void Yields()
        {
            if (_turn.Who == mind) _turn = default;
        }

        public void Shot() => _since = 0f;
    }

    private readonly CopterMemory? _copter;

    private abstract class CopterStep : Step
    {
        protected CopterMemory It => Mind._copter!;
        public override void Again() { }
    }

    private sealed class CopterHovers : CopterStep
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            return Word.Stay;
        }
    }

    private sealed class CopterLooks : CopterStep
    {
        public override void Begin()
        {
            It.Yields();
            Mind.World.Pursues(Body, "HERO");
        }

        public override Word Advance(float dt) => Foe != null ? Word.Success : Word.Stay;
    }

    private sealed class CopterPlans : CopterStep
    {
        public override Word Advance(float dt)
        {
            if (Foe is not { } foe)
            {
                It.Stays();
                return Word.Failure;
            }
            return It.Chooses(foe) ? Word.Success : Word.Stay;
        }
    }

    private sealed class CopterGoes : CopterStep
    {
        private const float Seldom = 0.1f, Slow = 0.25f;
        private Vector3 _from;
        private float _way;

        public override void Begin() => (_from, _way) = (Body.Position, 0f);

        public override Word Advance(float dt)
        {
            if (Foe is { } him && Lost(him) && It.Vanishes(him)) return Word.Failure;
            if (Foe is { } foe && It.May(foe))
            {
                It.Slows(dt);
                return Word.Ranged;
            }
            if (Body.Position.DistanceTo(It.Goal) <= It.Near) return Word.Success;
            It.Flies(Foe, dt);
            return Word.Stay;
        }

        private bool Lost(Foe foe)
        {
            float far = Mind.Number("chopper_teleport_xz_dist", -1f);
            if (Mind.Chance >= Seldom || far <= 0f || Time <= Mind.Number("chopper_teleport_time_min")) return false;
            return Slow * It.Pace() * Time > Body.Position.DistanceTo(_from) || ((foe.Position - Body.Position) with { Y = 0f }).Length() > far;
        }
    }

    private sealed class CopterArms : CopterStep
    {
        public override Word Advance(float dt)
        {
            var known = Enumerable.Range(1, 4).Select(i => (Name: Body.Moves.Text($"chopper_combo_name{i}"), Weight: Mind.Number($"chopper_combo_weight{i}"))).Where(c => c.Name != "").ToArray();
            float roll = Mind.Chance * known.Sum(c => c.Weight);
            foreach (var (name, weight) in known)
            {
                if ((roll -= weight) > 0f) continue;
                Mind._next = Mind.Pick(name);
                break;
            }
            return Mind._next != null ? Word.Success : Word.Failure;
        }
    }

    private sealed class CopterWaits : CopterStep
    {
        public override Word Advance(float dt) => It.Begins() ? Word.Success : Word.Stay;
    }

    private sealed class CopterYields : CopterStep
    {
        public override Word Advance(float dt)
        {
            if (Time < 0.25f) return Word.Stay;
            It.Shot();
            It.Yields();
            return Word.Success;
        }
    }

    static partial void AddCopters()
    {
        Known[0x53] = () => new CopterWaits();
        Known[0x54] = () => new CopterLooks();
        Known[0x55] = () => new CopterPlans();
        Known[0x56] = () => new CopterHovers();
        Known[0x58] = () => new CopterArms();
        Known[0x59] = () => new CopterYields();
        Known[0x5A] = () => new CopterGoes();
    }
}
