using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal interface INook
{
    Vector3 Place { get; }
    Vector3 Ahead { get; }
    bool Stands { get; }
    Brawler? Holder { get; set; }
}

internal sealed partial class Mind
{
    private const string Hides = "uni_sol_take_cover", Forced = "force_ability", GivesUp = "abandon_cover", Behind = "COVER_UP";
    private static readonly uint Crouched = Models.GameAssets.Hash(Behind);
    private INook? _nook;

    private void Uncover()
    {
        if (_nook?.Holder == Body) _nook.Holder = null;
        _nook = null;
    }

    private bool Screens(INook nook, Vector3 threat, float reach)
    {
        const float Nearest = 5f, Furthest = 40f, Angle = Mathf.Pi / 3f;
        if (!nook.Stands || nook.Place.DistanceTo(Body.Position) >= reach) return false;
        var way = threat - nook.Place;
        return way.Length() is >= Nearest and <= Furthest && way.Normalized().Dot(nook.Ahead) > MathF.Cos(Angle);
    }

    private bool TakesCover()
    {
        const float Reach = 75f;
        if (!Text(Forced).Equals(Hides, StringComparison.OrdinalIgnoreCase) || !_base.Graph.States.ContainsKey("find_cover")) return false;
        if (!Unengaged || _foe is not { } foe) return false;
        _set.Remove(Forced);
        Uncover();
        if (!Body.Moves.Kind(Behind).Any()) return false;
        _nook = World.Nooks.Where(n => (n.Holder == null || n.Holder == Body) && Screens(n, foe.Position, Reach)).MinBy(n => n.Place.DistanceSquaredTo(Body.Position));
        if (_nook == null) return false;
        _nook.Holder = Body;
        Request("find_cover");
        return true;
    }

    static partial void AddCover()
    {
        Known[0x16A] = () => new FindsCover();
        Known[0x16B] = () => new GoesToCover();
        Known[0x168] = () => new InCover();
    }

    private sealed class FindsCover : Step
    {
        public override void Again() { }

        public override Word Advance(float dt)
        {
            Body.Wait();
            return Mind._nook != null ? Word.Success : Word.Failure;
        }
    }

    private sealed class GoesToCover : Step
    {
        private float _stuck;
        private Vector3 _last;

        public override void Begin() => Mind.Say("THUG_TCVR");
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Mind._nook is not { Stands: true } nook) return Word.Failure;
            if (Body.Go(nook.Place, Stroll, 1f, dt) && !Body.Astray) return Word.Success;
            _stuck = Body.Position.DistanceTo(_last) < 0.2f * dt ? _stuck + dt : 0f;
            _last = Body.Position;
            if (_stuck <= 1.5f && !Body.Astray) return Word.Stay;
            Mind.Uncover();
            return Word.Failure;
        }
    }

    private sealed class InCover : Step
    {
        private const float Settles = 1f;

        public override void Begin() => Mind.Say("THUG_ICVR");
        public override void Again() { }

        public override Word Advance(float dt)
        {
            if (Foe is not { Standing: true } foe || Mind._nook is not { } nook || Mind.Number(GivesUp) != 0f || !Mind.Screens(nook, foe.Position, Settles + Body.Stature))
            {
                Mind.Uncover();
                return Word.Failure;
            }
            if (Mind._nerve is { } nerve) nerve.Knows = true;
            Body.Crouch(Behind, nook.Place, nook.Ahead, dt);
            if (Mind._ready > 0f) return Word.Stay;
            if ((Mind._next = Mind.Choose(kind: Crouched)) != null) return Word.Success;
            Mind._ready = 0.5f;
            return Word.Stay;
        }
    }
}
