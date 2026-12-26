using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private const int Plain = Regard.Plain, Vague = Regard.Vague, Lost = Regard.Lost;
    private const float Glance = 0.15f, Silence = 5f, Stroll = 4f;
    private readonly bool _soldier, _police;
    public bool Soldier => _soldier;
    private Regard? _eye;
    private int _sight => _eye?.Level ?? Lost;
    private int _searches;
    private float _glance, _ready, _quiet;
    private float? _round;
    private Vector3? _spot;
    private float _near = 1f;

    private void Watch(float dt)
    {
        if (!_soldier) return;
        float often = Number("target_selection_time", -1f);
        _round = (_round ?? 0.5f * Chance * (0.9f + 0.2f * Chance) * often) - dt;
        bool round = often >= 0f && _round <= 0f;
        if (round) _round = (0.9f + 0.2f * Chance) * often;
        if (!round && ((_glance -= dt) > 0f || Number("allow_target_maintance", 1f) == 0f)) return;
        _glance = Glance * (1f + Chance);
        _eye = World.Looks(Body, round);
    }

    private int Look()
    {
        if (_foe is not { } foe) return Lost;
        var gap = foe.Position - Body.Position;
        float distance = gap.Length();
        bool ahead = distance < Number("vision_range", 40f) && gap.Dot(Body.Forward) > distance * MathF.Cos(Mathf.DegToRad(Number("vision_ang", 45f)));
        if ((ahead || distance < Number("viable_radius", 15f)) && !World.Obstructed(Body.Position, foe.Position)) return Plain;
        return distance < Number("aware_radius", 40f) ? Vague : Lost;
    }

    public void Say(string cue)
    {
        if (_quiet > 0f) return;
        _quiet = Silence;
        World.Says(Body, cue);
    }

    private void Tick(float dt)
    {
        _ready -= dt * Body.Fierce;
        _quiet -= dt;
        if (_nerve is { } nerve) Steel(nerve, dt);
        if (!_soldier) return;
        _arrests -= dt;
        Watch(dt);
        TakesPlace(dt);
    }

    private const int Places = 8;
    private int _place = -1;
    private float _places;

    private Vector3 Place(int which, Vector3 centre) => centre + Vector3.Back.Rotated(Vector3.Up, Mathf.Tau * which / Places) * Number("desired_combat_radius", 5f);

    private void TakesPlace(float dt)
    {
        if ((_places -= dt) >= 0f) return;
        _places = 0.2f + 0.3f * Chance;
        var ring = World.Ring;
        if (_foe is not { Played: true } hero)
        {
            if (_place >= 0 && ring[_place].Holder == Body) ring[_place] = default;
            _place = -1;
            return;
        }
        if (Body.Speed.LengthSquared() > 0.01f) return;
        _place = Enumerable.Range(0, Places).MinBy(i => Place(i, hero.Position).DistanceSquaredTo(Body.Position));
        float far = Place(_place, hero.Position).DistanceSquaredTo(Body.Position);
        if (ring[_place].Holder == null || far < ring[_place].Far) ring[_place] = (Body, far);
    }

    private Vector3 Standing(Vector3 centre)
    {
        const int Further = 2;
        if (World.Ring[_place].Holder is { } holder && holder != Body)
        {
            int left = (_place + Further) % Places, right = (_place + Places - Further) % Places;
            _place = Place(left, centre).DistanceSquaredTo(Body.Position) < Place(right, centre).DistanceSquaredTo(Body.Position) ? left : right;
        }
        return Place(_place, centre);
    }

    static partial void AddSoldiers()
    {
        Known[0x1AC] = () => new OffGuard();
        Known[0x1AB] = () => new Prowl();
        Known[0x111] = () => new CloseIn();
        Known[0x197] = () => new Search();
        Known[0x195] = () => new Seek();
        Known[0x194] = () => new Idle();
        Known[0xFD] = () => new Start("arrest_thug_layer");
        Known[0xFE] = () => new FindCulprit();
        Known[0x100] = () => new GoArrest();
        Known[0xFC] = () => new Arrest();
        Known[0xFB] = () => new Skip();
        Known[0x11B] = () => new Follows();
    }

    private sealed class OffGuard : Step
    {
        public override void Begin() => Mind.Say("THUG_IDLE");
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind._nerve is { } nerve) nerve.Knows = false;
            Body.Wait(State.Text("idle_als_category") is { Length: > 0 } named ? named : "idle");
            if (Foe is { Standing: true } && Mind._sight < Lost) return Word.Success;
            return Mind._way != null && State.Has("to_state_on_failure") ? Word.Failure : Word.Stay;
        }
    }

    private sealed class Prowl : Step
    {
        private float _near, _far, _often, _next, _within;
        private Vector3? _goal;
        private bool _faces;

        public override void Begin()
        {
            (_near, _far) = (Mind.Number("min_engage_distance", 5f), Mind.Number("max_engage_distance", 10f));
            _often = Mind.Number("movement_update_time", 1f / 3f);
            (_next, _goal, Mind._next) = (0f, null, null);
            Mind.World.Yields(Body);
        }

        public override void Again() => _goal = null;

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe || Mind._sight >= Lost || Mind._police && Beaten(foe)) return Word.Failure;
            if (Mind._nerve is { } nerve) nerve.Knows = true;
            Move(foe, dt);
            if (!foe.Standing || Mind._sight > Plain || Mind._ready > 0f) return Word.Stay;
            if (!Mind.World.MayAttack(Body))
            {
                Mind._ready = 2f * Mind.Chance;
                return Word.Stay;
            }
            if ((Mind._next = Mind.Choose()) == null)
            {
                Mind._ready = 0.5f;
                Mind.World.Yields(Body);
                return Word.Stay;
            }
            Mind.Say("THUG_ATKN");
            return Word.Success;
        }

        public override string Detour(Word word) => word == Word.Failure && Mind._police ? "arrest_thug" : "";

        private void Move(in Foe foe, float dt)
        {
            if ((_next -= dt) < 0f)
            {
                _next = (0.4f * Mind.Chance + 0.8f) * _often;
                if (Mind.Number("hold_position") != 0f) _goal = null;
                else if (Mind._sight > Plain) (_goal, _within, _faces) = (foe.Position, 1f, false);
                else if (Mind.Distance > _far) (_goal, _within, _faces) = Mind._place < 0 ? (foe.Position, 0.5f * (_near + _far), false) : (Mind.Standing(foe.Position), 1f, false);
                else if (_goal == null && Mind._place >= 0)
                {
                    float radius = Mind.Number("desired_combat_radius", 5f);
                    Round(Mind.Standing(foe.Position), foe.Position, radius - 1f, radius + 2f, Mathf.Pi / 6f);
                }
                else if (_goal == null)
                {
                    Mind.Say("THUG_WATK");
                    Round(Body.Position, foe.Position, _near, _far, Mathf.Pi / 2f);
                }
            }
            if (_goal is { } goal && !(_faces ? Body.Sidle(goal, foe.Position, Stroll, _within, dt) : Body.Go(goal, Stroll, _within, dt))) return;
            _goal = null;
            Body.Wait();
            Body.Look(foe.Position, dt);
        }

        private void Round(Vector3 from, Vector3 centre, float near, float far, float swing)
        {
            const float Longest = 30f, Least = 4f, Off = 1f;
            float margin = 0.1f * (far - near);
            var goal = Beside(centre, from - centre, near + margin, far - margin, swing);
            goal = Body.Position + (goal - Body.Position).LimitLength(Longest);
            var wall = Mind.World.Meets(Body.Position, goal);
            if (wall is { } there) goal = there.Point + there.Normal;
            if (goal.DistanceTo(Body.Position) > Least) (_goal, _within, _faces) = (goal, 1f, true);
            else if (wall != null)
            {
                goal = Beside(centre, centre - from, near + 0.25f * (far - near), far - margin, swing);
                if (Mind.World.Meets(from, goal) is { } other) goal = other.Point - (goal - from).Normalized() * Off;
                if (goal.DistanceTo(Body.Position) > Least) (_goal, _within, _faces) = (goal, 1f, false);
            }
        }

        private Vector3 Beside(Vector3 centre, Vector3 way, float near, float far, float swing)
        {
            way.Y = 0f;
            way = way.LengthSquared() < 1e-8f ? Vector3.Back.Rotated(Vector3.Up, Mathf.Tau * Mind.Chance) : way.Normalized();
            return (centre + way.Rotated(Vector3.Up, swing * (2f * Mind.Chance - 1f)) * Mathf.Lerp(near, far, Mind.Chance)) with { Y = Body.Position.Y };
        }
    }

    private sealed class CloseIn : Step
    {
        private bool _there;

        public override void Begin() => Mind._next ??= Mind.Choose();

        public override Word Advance(float dt)
        {
            if (Foe is not { } foe || Mind._next is not { } chain || Mind._soldier && !Mind.World.HasTurn(Body)) return Word.Failure;
            float distance = Mind.Distance;
            _there = distance >= chain.Near && distance <= chain.Far;
            if (_there) return Word.Success;
            if (distance > chain.Far) Body.Go(foe.Position, Mind.Number("move_to_attack_speed", Stroll), MathF.Max(chain.Near, 0.25f), dt);
            else
            {
                var away = (Body.Position - foe.Position) with { Y = 0f };
                Body.Sidle(Body.Position + (away.IsZeroApprox() ? -Body.Forward : away.Normalized()) * (chain.Near * chain.Near + 1.5f), foe.Position, Stroll, 1f, dt);
            }
            return Body.Astray ? Word.Failure : Word.Stay;
        }

        public override void Again() { }

        public override void End()
        {
            if (_there) return;
            Mind._ready = Rest(Mind._next, Body);
            Mind._next = null;
            Mind.World.Yields(Body);
        }
    }

    private static float Rest(Chain? chain, Brawler body) => chain is { Pause: >= 0f and var own } ? own : chain == null ? 0f : body.Moves.Recovery;

    private sealed class Search() : Start("search_layer")
    {
        public override Word Watch() => Foe is { } foe && !Beaten(foe) && Mind._sight < Lost ? Word.Success : Word.Stay;
    }

    private sealed class Seek : Step
    {
        private const float There = 4f, Off = 1f;

        public override void Begin() => Mind._searches = Why == Word.Stay ? 0 : Mind._searches + 1;
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind._searches >= (int)State.Number("max_search_count", 3f)) return Word.Failure;
            var last = Mind._eye?.Place ?? Body.Position;
            if (Mind._searches == 0 && last.DistanceTo(Body.Position) > There)
            {
                (Mind._spot, Mind._near) = (last, 2f);
                return Word.Success;
            }
            float radius = MathF.Max(1f, State.Number("search_radius", 10f));
            var way = (last - Body.Position) with { Y = 0f };
            way = way.LengthSquared() < 1e-6f ? Vector3.Back.Rotated(Vector3.Up, Mathf.Tau * Mind.Chance) : way.Normalized();
            var spot = last + way.Rotated(Vector3.Up, Mathf.Pi * (Mind.Chance - 0.5f)) * radius * Mathf.Lerp(0.1f, 1f, Mind.Chance);
            if (Mind.World.Meets(Body.Position, spot) is { } wall) spot = wall.Point - (spot - Body.Position).Normalized() * Off;
            Mind._spot = spot;
            return Word.Success;
        }
    }

    private sealed class Follows : Step
    {
        private const float Behind = 2f;
        private Brawler? _prey;

        public override void Begin()
        {
            _prey = Mind._set.GetValueOrDefault("follow_target") as Brawler;
            if (Mind.Number("follow_forces_flee") != 0f) _prey?.Mind?.Hound(Body);
        }

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (_prey is not { } prey || Mind.World.Sees(prey) is not { } him)
            {
                Body.Wait();
                return Word.Failure;
            }
            Body.Go(him.Position, Mind.Number("follow_speed", 5f), 1f, dt);
            if (Body.Position.DistanceTo(him.Position - Behind * him.Forward) < Mind.Number("follow_exit_dist"))
            {
                Mind.World.Tells(Body, "TGT_FOLLOW_CAUGHT");
                return Word.Success;
            }
            prey.Mind?.Note("goto_speed", Mind.Number("follow_target_speed", 5f));
            return Word.Stay;
        }
    }

    private static bool Beaten(in Foe foe) => foe is { Standing: false, Points: <= 0f };

    private float _arrests;

    private bool Cuffs()
    {
        if (!_police || !Unengaged || _arrests > 0f) return false;
        _arrests = Often();
        if (World.Culprit(Body) == null) return false;
        Request("arrest_thug");
        return true;
    }

    private float Often(float often = 10f, float give = 5f) => often + give * (2f * Chance - 1f);

    public bool Arresting { get; private set; }

    private sealed class FindCulprit : Step
    {
        public override void Again() { }

        public override Word Advance(float dt)
        {
            Body.Wait();
            return Mind.World.Culprit(Body) != null ? Word.Success : Word.Failure;
        }
    }

    private sealed class GoArrest : Step
    {
        public override void Begin() => Mind.Arresting = true;
        public override void End() => Mind.Arresting = false;
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind.World.Culprit(Body) is not { } foe) return Word.Failure;
            return !Body.Go(foe.Position + foe.Forward * Brawler.ArrestGap, Stroll, 0.3f, dt) ? Word.Stay : Body.Astray ? Word.Failure : Word.Success;
        }
    }

    private sealed class Arrest : Step
    {
        private bool _done;

        public override void Begin()
        {
            _done = Mind.World.Arrests(Body);
            if (_done) Mind.Say("SH09_COPARREST");
        }

        public override void Again() { }
        public override Word Advance(float dt) => _done ? Word.Success : Word.Failure;
    }

    private sealed class GoThere : Step
    {
        private float _stuck;
        private Vector3 _last;

        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind._spot is not { } spot) return Word.Failure;
            if (Body.Go(spot, Mind.Runs ? Mind.Number("goto_speed", Stroll) : Stroll, Mind._near, dt)) return Body.Astray ? Word.Failure : Word.Success;
            _stuck = Body.Position.DistanceTo(_last) < 0.2f * dt ? _stuck + dt : 0f;
            _last = Body.Position;
            return _stuck > 0.5f ? Word.Failure : Word.Stay;
        }

        public override void End() => Mind._near = 1f;
    }
}
