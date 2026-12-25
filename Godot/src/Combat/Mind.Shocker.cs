using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class ShockerMemory(Mind mind)
    {
        public float Blast = mind.Number("ranged_delay"), Knock = mind.Number("knockback_delay"), Webbed = 1000f, Free = 1000f;
        public bool Charged;
        public void Into(Mind other) => mind = other;

        public void Advance(float dt)
        {
            Blast += dt;
            Knock += dt;
            Webbed += dt;
            Free = mind._foe is { Reeling: true } or { Standing: false } ? 0f : Free + dt;
        }
    }

    private ShockerMemory? _shocker;
    private ShockerMemory Shocker => _shocker ??= new ShockerMemory(this);

    private Verdict Gloved(in Blow blow, Timing when)
    {
        bool busy = Body.Stance == Stance.Reeling;
        if (blow.By is { } by && (int)by.Style is >= 4 and <= 6)
        {
            Shocker.Webbed = 0f;
            if (Shocker.Charged || Body.Health.Fraction >= 1f)
            {
                Shocker.Charged = false;
                Body.Health.Lose(Number("self_shocked_damage"));
                if (!busy || when == Timing.Struck) return Counters("Shock_Himself", blow, when);
                return Verdict.Lost;
            }
        }
        else if (Number("reject_all_attack") == 0f) return Verdict.Lands;
        return busy && when != Timing.Struck ? Verdict.Lost : Counters(World.Random.Next(2) == 0 ? "Dodge_Lt" : "Dodge_Rt", blow, when);
    }

    private sealed class FaceOff : Step
    {
        private const float Shaken = 0.2f, Grace = 0.5f;

        public override void Begin() => Mind.Shocker.Charged = false;
        public override void Again() => Begin();

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe) return Word.Failure;
            var shocker = Mind.Shocker;
            float gap = ((foe.Position - Body.Position) with { Y = 0f }).Length(), near = Mind.Number("knockback_distance", 3f);
            bool seen = !Mind.World.Obstructed(Body.Position, foe.Position);
            if (seen && gap <= near) Body.Wait();
            else Body.Go(foe.Position, Mind.Number("default_goto_speed", 4f), Mind.Number("default_goto_radius", 1.5f), dt);
            Body.Look(foe.Position, dt);
            if (shocker.Webbed <= Shaken || shocker.Free <= Grace || !seen) return Word.Stay;
            if (shocker.Knock >= Mind.Number("knockback_delay") && gap <= near)
            {
                (shocker.Charged, shocker.Knock) = (true, 0f);
                return Word.Melee;
            }
            if (shocker.Blast < Mind.Number("ranged_delay") || gap > Mind.Number("ranged_distance", 25f)) return Word.Stay;
            (shocker.Charged, shocker.Blast) = (true, 0f);
            return Word.Ranged;
        }
    }

    static partial void AddShocker() => Known[0xF6] = () => new FaceOff();
}
