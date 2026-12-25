using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed partial class VenomMemory(Mind mind)
    {
        public readonly int Fight = mind.Number("venom_s13") != 0f ? 13 : mind.Number("venom_s11") != 0f ? 11 : 1;
        public readonly bool Second = mind.Number("venom_s08") == 1f;
        public float Attack = mind.Number("time_to_attack", 0.5f), Engage = mind.Number("engage_timer"), Prop = mind.Number("prop_throw_timeout", 15f);
        public Vector3 Target, Soon;
        public float Away, SoonAway;
        public bool Jumped;
        public readonly string? Her = mind.Body.Moves.Text("sable_entity") is { Length: > 0 } name ? name : null;
        public bool Beside = true;
        public int Stage;
        public bool Down;
        public void Into(Mind other) => mind = other;

        public void Advance(float dt)
        {
            Prop -= dt;
            Attack -= dt;
            if (mind._foe is not { } foe) return;
            var here = mind.Body.Position;
            Target = foe.Position;
            Soon = Target + foe.Speed * mind.Number("prediction_time", 0.5f);
            (Away, SoonAway) = (here.DistanceSquaredTo(Target), here.DistanceSquaredTo(Soon));
            float high = MathF.Abs(Target.Y - here.Y);
            if (Fight == 1 && high > (Second ? 8f : 6f)) Engage -= dt;
            if (Fight == 11 && Her != null)
            {
                float far = mind.Number("engage_distance", 20f);
                Beside = mind.World.Known(mind.Body, Her) is not { } her || here.DistanceSquaredTo(her.Position) <= far * far;
                if (!Beside) Engage -= dt;
            }
            if (Fight != 13) return;
            float share = 100f * mind.Body.Health.Fraction;
            Stage = share > 66f ? 1 : share > 33f ? 2 : 3;
            if (Away > 625f) Engage -= dt;
        }

        public void Again() => Attack = mind.Number("time_to_attack", 0.5f);

        public Verdict Judge(in Blow blow, Timing when)
        {
            if (Down) return Verdict.Lost;
            if (Fight == 1 && !Second && blow.By?.Name is "Punch3" or "Kick3")
            {
                if (when != Timing.Close) return Verdict.Lands;
                Down = true;
                if (mind.Body.Stance != Stance.Reeling) return Verdict.Lands;
                mind.Falls = "KnockDownSmall";
                return Verdict.Floors;
            }
            return mind._answer.Due(mind) ? Verdict.Lost : Verdict.Lands;
        }

        public bool Flinches => !Down && (mind.Body.Stance == Stance.Reeling || mind.Body.Stance == Stance.Idle && mind.Stands);
    }

    private bool Stands => _base.Stands;

    private VenomMemory? _venom;
    private VenomMemory Venom => _venom ??= new VenomMemory(this);

    private bool Keeps => _venom != null || _shocker != null || _rhino != null || _wolverine != null || _electro != null || _sable != null || _copter != null || _goblin != null || _beetle != null || _carnage != null;

    partial void Remember(float dt)
    {
        _venom?.Advance(dt);
        _shocker?.Advance(dt);
        _rhino?.Advance(dt);
        _wolverine?.Advance(dt);
        _electro?.Advance(dt);
        _sable?.Advance(dt);
        _copter?.Advance(dt);
        _goblin?.Advance(dt);
        _beetle?.Advance(dt);
        _carnage?.Advance(dt);
        _answer.Advance(this, dt);
    }

    private struct Answer
    {
        public float First, Second;
        private float _then, _then2;
        private bool _set;

        public void Set(float first, float second, float points)
        {
            (First, Second) = (first, second);
            Forget(points);
        }

        public void Forget(float points) => (_then, _then2, _set) = (points, points, true);
        public readonly bool Due(Mind mind) => _set && First > 0f && _then - mind.Body.Health.Points >= First * mind.Body.Health.Most;
        public readonly bool Due2(Mind mind) => _set && Second > 0f && _then2 - mind.Body.Health.Points >= Second * mind.Body.Health.Most;
        public readonly void Advance(Mind mind, float dt) { }
    }

    private Answer _answer;

    static Mind()
    {
        AddPaths();
        AddSoldiers();
        AddWalks();
        AddShocker();
        AddLoads();
        AddRhino();
        AddWolverine();
        AddElectro();
        AddSable();
        AddCopters();
        AddGoblin();
        AddBeetle();
        AddChase();
        AddCarnage();
        AddFear();
        AddFinale();
        Known[0x30] = () => new Prime();
        Known[0x1BC] = () => new FirstFight();
        Known[0x1B2] = () => new VenomStalks();
        Known[0x1B6] = () => new Hungry();
        Known[0x1B9] = () => new Pounce();
        Known[0x1C6] = () => new HighJump();
    }

    private sealed class Prime : Step
    {
        public override void Begin() => Mind._answer.Set(State.Number("retaliate_1_trigger"), State.Number("retaliate_2_trigger"), Body.Health.Points);
        public override Word Advance(float dt) => Word.Success;
    }

    private sealed class FirstFight : Step
    {
        public override Word Advance(float dt) => Mind.Venom.Fight == 1 && Mind.Number("phase") == 2f ? Word.Success : Word.Failure;
    }

    private sealed class VenomStalks : Step
    {
        public override void Begin()
        {
            var venom = Mind.Venom;
            if (!Resumed)
            {
                venom.Again();
                Mind._answer.Forget(Body.Health.Points);
            }
            venom.Engage = Mind.Number("engage_timer");
            venom.Jumped = false;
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
            float up = venom.Target.Y - Body.Position.Y;
            float speed = 1f + 15f * Math.Clamp((MathF.Sqrt(venom.Away) - 3.5f) * 0.0606061f, 0f, 1f);
            if (venom.Fight == 1 && venom.Second || up < 6f) Body.Go(venom.Target with { Y = Body.Position.Y }, speed, Mind.Number("approach_distance", 3.5f), dt);
            else Body.Wait();
            Body.Look(venom.Target, dt);
            if (venom.Down)
            {
                venom.Down = false;
                if (Mind.Pick("Right_Claw") is { } claw && Near(claw, up))
                {
                    Mind._next = claw;
                    return Word.Success;
                }
            }
            if (Mind.Throws()) return Word.Ranged;
            if (!(venom.Fight == 1 && venom.Second) && venom.Engage <= 0f && venom.Fight == 1)
            {
                venom.Jumped = true;
                return Word.Jump3;
            }
            if (venom.Second && MathF.Abs(Body.Position.Y - venom.Soon.Y) < 8f) venom.Engage = MathF.Min(venom.Engage + 0.1f, 2f);
            if (venom.Engage <= 0f && venom.Fight == 1) return Word.Jump2;
            if (Leaps(venom))
            {
                venom.Again();
                return Word.Jump;
            }
            if (venom.Attack > 0f || Mind.Choose(true) is not { } chain || !Near(chain, up)) return Word.Stay;
            Mind._next = chain;
            return Word.Success;
        }

        private bool Near(Chain chain, float up) =>
            Mind.Venom.SoonAway >= chain.Near * chain.Near && Mind.Venom.SoonAway <= chain.Far * chain.Far && up is >= -3f and <= 3f;

        private bool Leaps(VenomMemory venom) => venom.Away > 225f && venom.Target.Y - Body.Position.Y is >= -2f and <= 2f && venom.Soon.Y - Body.Position.Y is >= -2f and <= 2f;
    }

    private bool Throws()
    {
        var venom = Venom;
        if (venom.Fight == 13 && venom.Stage == 1)
        {
            if (venom.Prop < 0f) return false;
            venom.Prop = -1f;
            return true;
        }
        bool due = venom.Prop <= 0f && venom.Fight switch
        {
            11 => venom.Away is >= 100f and < 9025f,
            13 => venom.Away > (venom.Stage == 2 ? 100f : 225f),
            _ => false
        };
        if (due) venom.Prop = Number("prop_throw_timeout", 15f);
        return due;
    }

    private sealed class Hungry : Step
    {
        public override Word Advance(float dt)
        {
            var venom = Mind.Venom;
            venom.Judges();
            bool feeds = venom.Fight != 13 && !(venom.Fight == 1 && Mind.Number("phase") == 1f) && 100f * Body.Health.Fraction <= Mind.Number("feed_below_percent");
            return feeds ? Word.Success : Word.Failure;
        }
    }

    private sealed class Pounce : Step
    {
        public override void Begin()
        {
            var target = Mind.Venom.Soon;
            if (Mind.World.Ground(target) is { } ground) target.Y = ground + Body.Stature;
            float distance = Body.Position.DistanceTo(target);
            Body.Leap(target, Mathf.Lerp(0.5f, 1.5f, Math.Clamp((distance - 10f) / 50f, 0f, 1f)), Mathf.Lerp(4f, 8f, Math.Clamp((distance - 5f) / 55f, 0f, 1f)),
                State.Text("jump_als_category") is var category and not "" ? category : "jump");
        }

        public override void Again() { }
        public override Word Advance(float dt) => Body.Airborne ? Word.Stay : Word.Success;
    }

    private sealed class HighJump : Step
    {
        public override void Begin()
        {
            var target = Mind.Venom.Target;
            float apex = MathF.Max(target.Y, Body.Position.Y) + MathF.Max(8f, 0.3f * MathF.Abs(target.Y - Body.Position.Y));
            Body.Vault(target, apex, 3f, State.Text("jump_als_category") is var category and not "" ? category : "jump");
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind.Venom.Jumped && Mind.Venom.Away < 9f) return Word.Success;
            return Body.Airborne ? Word.Stay : Word.Failure;
        }
    }
}
