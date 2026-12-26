using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private ILoad? _load;
    public bool Wants(object thing) => _load?.Is(thing) == true;
    public object? Carried => _load?.Thing;

    static partial void AddLoads()
    {
        Known[0xBD] = () => new FindLoad();
        Known[0xBA] = () => new ReachLoad();
        Known[0xBB] = () => new ClaimLoad();
        Known[0x142] = () => new ThrowLoad();
    }

    private sealed class FindLoad : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            Mind._load = Foe is { } foe ? Mind.World.Load(Body, foe.Position) : null;
            return Mind._load != null ? Word.Success : Word.Failure;
        }
    }

    private (Vector3 Place, Vector3 Out) Grasp(ILoad load) => Handle.Grasp(load, Body.Position, Girth, Number("offset_distance", 1f));
    private const float Girth = 0.5f;

    private sealed class ReachLoad : Step
    {
        public override Word Advance(float dt)
        {
            if (Mind._load is not { Usable: true } load || Time > Mind.Number("time_out", 10f)) return Word.Failure;
            float speed = Body.Position.DistanceTo(load.Pose.Origin) > Mind.Number("approach_dist", 10f) ? Mind.Number("approach_speed_fast", 3f) : Mind.Number("approach_speed_slow", 1f);
            return Body.Go(Mind.Grasp(load).Place, speed, Mind.Number("approach_radius", 1.5f), dt, Mind.Number("turn_rate", 5f), true) ? Word.Success : Word.Stay;
        }

        public override void Again() { }
    }

    private sealed class ClaimLoad : Step
    {
        public override Word Advance(float dt)
        {
            if (Mind._load is not { Usable: true } load) return Word.Failure;
            load.Claim();
            return Word.Success;
        }
    }

    private sealed class ThrowLoad : Step
    {
        private enum Part { Grabbing, Holding, Thrown }

        private const float Near = 10f, Slow = 15f, Far = 20f, Fast = 30f, Steepest = 50f, Weight = 2f, Shake = 0.5f;
        private Part _part;
        private Vector3 _from, _heading, _place, _facing;
        private Transform3D _grip;
        private Vector3 _meant;

        public override void Begin()
        {
            _part = Part.Thrown;
            if (Mind._load is not { Usable: true } load) return;
            _part = Part.Grabbing;
            (_from, _heading) = (Body.Position, Body.Forward);
            (_place, var side) = Mind.Grasp(load);
            _facing = -side;
            Mind.World.Tells(Body, "INTERACTION_PRE_ANIMS_PHASE");
            if (!Body.Show("Prep_Throw_Prop")) _part = Part.Thrown;
            else Mind.World.Tells(Body, "INTERACTION_PRE_INTERACT_PHASE");
        }

        public override void Again() { }

        private Transform3D? Hand => Mind.World.Bone(Body, "BIP01 L PROPHAND") ?? Mind.World.Bone(Body, "BIP01 L HAND");

        public override Word Advance(float dt)
        {
            var load = Mind._load;
            if (_part != Part.Thrown && load is not { Usable: true })
            {
                Mind._load = null;
                return Word.Failure;
            }
            switch (_part)
            {
                case Part.Grabbing:
                    float mark = Body.Move?.When("ANIM_ACTION") ?? Body.Move?.Once ?? 0f, share = mark > 0f ? Math.Clamp(Body.Moment / mark, 0f, 1f) : 1f;
                    var facing = Brawler.Turned(_heading, _facing, share);
                    Body.Put(_from.Lerp(_place, share) with { Y = Body.Position.Y }, facing);
                    if (share < 1f) return Word.Stay;
                    if (Hand is { } hand) _grip = hand.AffineInverse() * load!.Pose;
                    Mind.World.Heaves(load!, false);
                    _part = Part.Holding;
                    _meant = Vector3.Zero;
                    Body.Show(Turn());
                    Mind.World.Tells(Body, "INTERACTION_INTERACT_PHASE");
                    return Word.Stay;
                case Part.Holding:
                    Twist();
                    if (Hand is { } held) load!.Carry(held * _grip);
                    if (!Mind._marks.Contains("ANIM_ACTION") && !Body.Shown) return Word.Stay;
                    Throw(load!);
                    Mind._load = null;
                    _part = Part.Thrown;
                    Mind.World.Tells(Body, "INTERACTION_POST_INTERACT_PHASE");
                    return Word.Stay;
                default:
                    if (!Body.Shown) return Word.Stay;
                    Mind.World.Tells(Body, "INTERACTION_SUCCESS");
                    return Word.Success;
            }
        }

        private Move? Turn()
        {
            var ways = Body.Moves.Kind("Throw_Prop");
            float angle = Foe is { } foe ? Mathf.RadToDeg(Mind.Bearing(foe.Position)) : 0f;
            string wanted = MathF.Abs(angle) <= 45f ? "Front" : MathF.Abs(angle) > 135f ? "Back" : angle < 0f ? "Left" : "Right";
            return ways.FirstOrDefault(m => m.State.EndsWith(wanted, StringComparison.OrdinalIgnoreCase)) ?? ways.FirstOrDefault();
        }

        private void Twist()
        {
            if (Foe is not { } foe || Body.Move is not { Path: { } path } move || move.State.EndsWith("Front", StringComparison.OrdinalIgnoreCase)) return;
            var way = (foe.Position - Body.Position).Slide(Vector3.Up).Normalized();
            if (_meant != Vector3.Zero && _meant.Dot(way) >= 0.9f) return;
            (_meant, Body.Twist) = (way, path.Stretch(Body.Forward, way));
        }

        private void Throw(ILoad load)
        {
            var from = load.Pose.Origin;
            var way = (Foe?.Position ?? from + Body.Forward * Far) - from;
            float distance = way.Length(), time = distance / Mathf.Lerp(Slow, Fast, Math.Clamp((distance - Near) / (Far - Near), 0f, 1f));
            if (time < 0.01f) time = 0.01f;
            float up = MathF.Min(Steepest, (way.Y + 0.5f * 9.8f * Weight * time * time) / time);
            load.Throw(new Vector3(way.X / time, up, way.Z / time) + Stray(), Stray(), Weight, Body);
            Mind.World.Heaves(load, true);

            Vector3 Stray() => new Vector3(Mind.Chance - 0.5f, Mind.Chance - 0.5f, Mind.Chance - 0.5f) * 2f * Shake;
        }

        public override void End()
        {
            if (_part != Part.Holding) return;
            Mind._load?.Drop();
            Mind._load = null;
            Mind.World.Tells(Body, "INTERACTION_FAILURE");
        }
    }

    private float Bearing(Vector3 place)
    {
        var way = place - Body.Position;
        var ahead = Body.Forward;
        return MathF.Atan2(way.X * ahead.Z - way.Z * ahead.X, way.X * ahead.X + way.Z * ahead.Z);
    }
}
