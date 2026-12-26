using Godot;
using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private static readonly Vector3 Platform = new(-134f, 182.3f, 1342.8f);

    private sealed partial class VenomMemory
    {
        public float Longs;
        public int Rounds;
        public bool Gripped;
        public float Theirs, Before, Mine;
        public float Above => Target.Y - mind.Body.Position.Y;
        public bool Level => Above is > -1f and < 1f;
        private float Points => mind._foe?.Points ?? 0f;
        public (Transform3D Pose, float Points)? Prize => mind.Body.Moves.Text("traskcopter_entity") is { Length: > 0 } name ? mind.World.Thing(mind.Body, name) : null;

        private bool In(string where, Vector3 at) => mind.Body.Moves.Text(where) is { Length: > 0 } name && mind.World.Boxes(mind.Body, name, at);
        public bool OnRoof => In("arena_trigger", Target);
        public bool Up => In("platform_trigger", Target);
        public bool Stands => In("platform_trigger", mind.Body.Position);
        public bool Reaches(Vector3 at) => In("arena_trigger", at) || In("platform_trigger", at);

        public void Faces()
        {
            Theirs = Points;
            Engage = mind.Number("engage_timer");
            Settles();
        }

        public void Settles() => (Rounds, Gripped) = (0, false);

        public void Grips() => Before = Points;
        public void Judges()
        {
            if (Before > 0f && Before != Points) Gripped = true;
            Before = 0f;
        }

        public bool Turns()
        {
            const float Near = 400f, Far = 900f;
            if (Up) return true;
            return Stage switch
            {
                1 => !(Engage > 0f || OnRoof && Away <= Near) || Theirs - mind.Number("damage_dealt_counter", 10f) >= Points,
                2 => Gripped || Longs <= 0f && (!OnRoof || Away > Far),
                _ => true
            };
        }

        public bool Minds() => Stage == 1 ? mind.Body.Health.Points <= Mine - mind.Number("damage_received_counter", 10f) : mind.Body.Health.Points != Mine;

        public bool Springs()
        {
            const float Level = 2f, Near = 100f, Far = 225f;
            if (!OnRoof || Stage == 1 && mind.Look() == Plain) return false;
            if (Stage > 1 && !(Rounds >= 2 ? Away > Near : Engage <= 0f && Away > Far)) return false;
            float now = Target.Y - mind.Body.Position.Y, soon = Soon.Y - mind.Body.Position.Y;
            return now is >= -Level and <= Level && soon is >= -Level and <= Level;
        }

        public bool Grabs => Stage > 1 && SoonAway <= 36f && Level;

        public Vector3? Post => Prize is var (pose, _) ? (pose.Origin + 2.5f * pose.Basis.X - 6.5f * pose.Basis.Z) with { Y = mind.Body.Position.Y } : null;
        public bool Here(Vector3 at) => Prize is not var (pose, _) || (at - pose.Origin - 0.2f * pose.Basis.X).Dot(pose.Basis.X) >= 0f;
    }

    private sealed class HoldsTheRoof : Step
    {
        public override void Begin()
        {
            var venom = Mind.Venom;
            if (!Resumed)
            {
                venom.Again();
                Mind._answer.Forget(Body.Health.Points);
                if (Past.Name.Equals("target_hero", StringComparison.OrdinalIgnoreCase)) venom.Faces();
            }
            Body.Wait();
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            var venom = Mind.Venom;
            if (Foe != null && venom is { Stage: 2, Rounds: >= 2, Away: <= 100f, Level: true })
                Body.Go(venom.Target with { Y = Body.Position.Y }, Map(MathF.Sqrt(venom.Away), 3.5f, 20f, 1f, 16f), Mind.Number("approach_distance", 3.5f), dt);
            else Body.Wait();
            if (Foe is null) return Word.Stay;
            Body.Look(venom.Target, dt);
            if (venom.Turns())
            {
                venom.Mine = Body.Health.Points;
                venom.Settles();
                return Word.ChangedTarget;
            }
            if (Mind.Throws()) return Word.Ranged;
            if (venom.Springs())
            {
                venom.Again();
                venom.Settles();
                return Word.Jump;
            }
            if (venom.Attack > 0f) return Word.Stay;
            if (venom.Grabs)
            {
                venom.Grips();
                return Word.Melee;
            }
            Mind._next = Mind.Pick("T3_Combo");
            venom.Rounds++;
            Body.Wait();
            return Mind._next != null ? Word.Success : Word.Stay;
        }
    }

    private sealed class LeapsUp : Step
    {
        public override void Begin()
        {
            if (Resumed) return;
            float far = Body.Position.DistanceTo(Platform);
            Body.Leap(Platform, Map(far, 1f, 30f, 0.25f, 0.75f), Map(far, 5f, 60f, 4f, 8f), State.Text("jump_als_category") is { Length: > 0 } category ? category : "jump");
        }

        public override void Again() { }
        public override Word Advance(float dt) => Resumed ? Word.Failure : Body.Airborne ? Word.Stay : Word.Success;
    }

    private sealed class LeapsAtHim : Step
    {
        private const float Short = 1.75f, Deep = 95f;
        private bool _off;

        public override void Begin()
        {
            _off = true;
            if (Resumed || Foe is null) return;
            var venom = Mind.Venom;
            var goal = venom.Target + Short * (Body.Position - venom.Target).Normalized();
            if (Mind.World.Ground(goal, Deep) is not { } ground) return;
            goal.Y = ground + Body.Stature;
            if (!venom.Reaches(goal)) return;
            _off = false;
            float far = Body.Position.DistanceTo(goal);
            Body.Leap(goal, Map(far, 10f, 60f, 0.5f, 1.5f), Map(far, 5f, 60f, 4f, 8f), State.Text("jump_als_category") is { Length: > 0 } category ? category : "jump");
        }

        public override void Again() { }
        public override Word Advance(float dt) => _off ? Word.Failure : Body.Airborne ? Word.Stay : Word.Success;
    }

    private sealed class CatchesHim : Step
    {
        public override Word Advance(float dt)
        {
            if (!Mind.Venom.Grabs) return Word.Success;
            Mind.Venom.Grips();
            return Word.Melee;
        }
    }

    private sealed class GoesForTrask : Step
    {
        private const float There = 1.5f;

        public override void Begin()
        {
            if (Body.Moves.Text("traskcopter_entity") is { Length: > 0 } name) Mind.World.Pursues(Body, name);
            Mind._strays = true;
            Mind._answer.Forget(Body.Health.Points);
        }

        public override void Again() { }
        public override void End() => Mind.Venom.Longs = Mind.Number("attack_trask_timeout", 15f);

        public override Word Advance(float dt)
        {
            var venom = Mind.Venom;
            if (venom.Post is not { } post) return Word.Failure;
            Body.Go(post, Map(MathF.Sqrt(venom.Away), 3.5f, 20f, 1f, 16f), There, dt, loose: true);
            if (venom.Minds()) return Word.Failure;
            Body.Look(post, dt);
            if (Body.Position.DistanceTo(post) > There) return Word.Stay;
            Body.Wait();
            return Word.Success;
        }
    }

    private sealed class GoesBack : Step
    {
        private const float There = 1f;

        public override void Again() { }

        public override void End()
        {
            Mind.Venom.Longs = Mind.Number("attack_trask_timeout", 15f);
            Mind.Venom.Faces();
        }

        public override Word Advance(float dt)
        {
            var venom = Mind.Venom;
            if (Foe is null) return Word.Failure;
            Body.Go(Platform, Body.Moves.Number(Legs, "default_goto_speed", 4f), There, dt, loose: true);
            if (venom.Up) return Word.Melee;
            if (!venom.OnRoof) return Word.Failure;
            return Body.Position.DistanceTo(Platform) <= There ? Word.Jump : Word.Stay;
        }
    }

    private sealed class FightsUpThere : Step
    {
        private const float Patience = 2f, Touching = 4f, Fast = 16f, Beside = 1.5f, Claws = 25f, Leaps = 900f;
        private static int _turn, _last;
        private float _left = Patience;

        public override void Begin()
        {
            _left = Patience;
            if (!Resumed)
            {
                Mind.Venom.Again();
                Mind._answer.Forget(Body.Health.Points);
            }
            Body.Wait();
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            var venom = Mind.Venom;
            if (Foe is null) return Word.Failure;
            if (venom.Up && venom.SoonAway > Touching && venom.Here(venom.Target)) Body.Go(venom.Target with { Y = Body.Position.Y }, Fast, Beside, dt, loose: true);
            else
            {
                _left -= dt;
                Body.Wait();
            }
            Body.Look(venom.Target, dt);
            bool ends = venom.Stage == 3;
            if (!venom.Up)
            {
                venom.Mine = Body.Health.Points;
                return ends ? Word.ChangedTarget : Word.Chase;
            }
            if (_left < 0f)
            {
                venom.Mine = Body.Health.Points;
                return Word.ChangedTarget;
            }
            if (!venom.Stands) return Word.Failure;
            if (venom.Attack > 0f || !venom.Here(venom.Target)) return Word.Stay;
            string combo;
            if (ends)
            {
                if (venom.SoonAway >= (_last != 0 ? Touching : Leaps)) return Word.Stay;
                combo = _last == 0 ? "R_Combo" : "P2_Combo";
                _last = 1 - _last;
            }
            else
            {
                if (venom.SoonAway >= Claws) return Word.Stay;
                combo = _turn == 0 ? "PP_Combo" : "P2T_Combo";
                _turn = 1 - _turn;
            }
            Mind._next = Mind.Pick(combo);
            return Mind._next != null ? Word.Success : Word.Stay;
        }
    }

    static partial void AddFinale()
    {
        Known[0x1B5] = () => new GoesForTrask();
        Known[0x1BA] = () => new LeapsUp();
        Known[0x1C1] = () => new HoldsTheRoof();
        Known[0x1C2] = () => new LeapsAtHim();
        Known[0x1C3] = () => new GoesBack();
        Known[0x1C4] = () => new FightsUpThere();
        Known[0x1C5] = () => new CatchesHim();
    }
}
