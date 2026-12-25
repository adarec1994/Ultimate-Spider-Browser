using System;

namespace SpiderBrowser.Combat;

internal enum Fright { Hurt, FriendHurt, FriendFlees, FriendDown }

internal sealed partial class Mind
{
    private sealed class Nerve
    {
        public float Left, Rests, Next;
        public bool Breaks;
        public bool Knows;
        public Brawler? Hunter;
        public float Scolds;
    }

    private Nerve? _nerve;
    public bool Runs { get; private set; }
    public bool Scolding => _base.State.Kind == 0x1AA;

    private static (float Cost, float Spread) Toll(Fright what) => what switch
    {
        Fright.Hurt => (0.15f, 0.05f),
        Fright.FriendHurt => (0.05f, 0.05f),
        Fright.FriendFlees => (0.15f, 0.1f),
        _ => (0.2f, 0.1f)
    };

    public void Daunt(Fright what, float share)
    {
        if (what == Fright.Hurt) World.Daunts(Body, Fright.FriendHurt, share);
        if (_nerve is not { } nerve) return;
        var (cost, spread) = Toll(what);
        nerve.Left = MathF.Max(-1f, nerve.Left - (cost + spread * (2f * Chance - 1f)) * share * Number("internal_fear_mul", 1f) / Body.Fierce);
        (nerve.Next, nerve.Rests) = (0f, 0.5f);
    }

    private void Steel(Nerve nerve, float dt)
    {
        const float Again = 0.25f;
        if (Body.Health.Gone)
        {
            (nerve.Left, nerve.Next, nerve.Rests) = (0f, 0f, 0f);
            return;
        }
        if ((nerve.Next -= dt) <= 0f)
        {
            nerve.Next = Again;
            float least = Number("morale_break_value", -0.75f);
            if (nerve.Left < least - 0.001f && !nerve.Breaks && !Runs && Chance <= (nerve.Left - least) / (-1f - least) * Number("morale_break_chance", 0.75f) &&
                Number("fleeing_enabled", 1f) != 0f && (Number("cowering_enabled", 1f) == 0f || Chance <= Number("flee_chance_vs_cower", 0.1f))) nerve.Breaks = true;
        }
        if ((nerve.Rests -= dt) > 0f) return;
        nerve.Rests = 0f;
        if (nerve.Left < 0f) nerve.Left = MathF.Min(0f, nerve.Left + Number("fear_decrement_speed", 0.3f) * dt);
        else nerve.Left = Number("bravado_increment_speed") is > 0.001f and var grows ? MathF.Min(1f, nerve.Left + grows * dt) : 0f;
    }

    private bool Bolts(Nerve nerve)
    {
        bool goes = nerve.Breaks && !Runs && (nerve.Hunter != null || nerve.Knows && Number("fleeing_enabled", 1f) != 0f) && !Body.Health.Gone;
        nerve.Breaks = false;
        if (!goes) return false;
        Say("THUG_RUNA");
        Request("flee");
        return true;
    }

    public void Hound(Brawler? hunter)
    {
        if (_nerve is not { } nerve) return;
        (nerve.Hunter, nerve.Breaks) = (hunter, hunter != null);
        if (hunter != null) Note("cowering_enabled", 0f);
    }

    private bool Unengaged => _base.State.Name.ToLowerInvariant() is "combat_idle" or "noncombat_idle";

    private bool Scolds(Nerve nerve, float dt)
    {
        const float Often = 10f, Give = 5f, Soon = 0.25f, Near = 30f;
        if (!Unengaged || !_base.Graph.States.ContainsKey("flee_reaction") || (nerve.Scolds -= dt) > 0f || !World.MayScold(Body)) return false;
        nerve.Scolds = Often + Give * (2f * Chance - 1f);
        if (Chance >= 0.5f) return false;
        if (World.Runaway(Body, Near) == null)
        {
            nerve.Scolds = Soon + Soon * (2f * Chance - 1f);
            return false;
        }
        nerve.Scolds = Often;
        World.Scolds(Body);
        Request("flee_reaction");
        return true;
    }

    static partial void AddNerve()
    {
        Known[0x17C] = () => new RunsAway();
        Known[0x1AA] = () => new TellsOff();
    }

    private sealed class RunsAway() : Start("flee_layer")
    {
        public override void Begin()
        {
            Mind.Runs = true;
            Mind.World.Daunts(Body, Fright.FriendFlees, 1f);
            Mind.World.Says(Body, "flee");
        }

        public override void End() => Mind.Runs = false;
    }

    private sealed class TellsOff : Step
    {
        private bool _done;

        public override void Begin()
        {
            _done = !Body.Perform(State.Text("idle_als_category"));
            Mind.World.Says(Body, State.Text("SOUND_GROUP"));
            Mind.Say("THUG_CHLO");
        }

        public override void Glide(float dt)
        {
            if (Mind.World.Runaway(Body, float.MaxValue) is { } him) Body.Look(him.Position, dt);
        }

        public override Word Advance(float dt) => _done ? Word.Failure : Word.Success;
        public override void Again() { }
    }
}
