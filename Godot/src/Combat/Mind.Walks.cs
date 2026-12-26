using Godot;
using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private const float Ambling = 1.4f;

    private sealed class Gunner : Step
    {
        private const float Pause = 2f;

        public override void Begin() => Mind.World.Yields(Body);

        public override Word Advance(float dt)
        {
            Body.Wait("Inside_Car_Turret_State");
            return Foe != null && Time > Pause && Mind.World.MayAttack(Body) ? Word.Threat : Word.Stay;
        }
    }

    static partial void AddWalks()
    {
        Known[0x10C] = () => new Gunner();
        Known[0xB1] = () => new Dawdle();
        Known[0xB3] = () => new ChoosePavement();
        Known[0xA0] = () => new ChooseSpot();
        foreach (int kind in new[] { 0xAF, 0xA7 }) Known[kind] = () => new Amble();
        Known[0xB0] = () => new Linger(0.5f);
        Known[0xB4] = () => new Linger(1.5f);
        Known[0xB2] = () => new Linger(0f);
    }

    private sealed class Dawdle : Step
    {
        private float _until;

        public override void Begin() => _until = 0.5f + 1.5f * Mind.Chance;

        public override Word Advance(float dt)
        {
            Body.Wait();
            return Time < _until ? Word.Stay : Mind.World.Stroll(Body) != null ? Word.Success : Word.Failure;
        }
    }

    private sealed class ChoosePavement : Step
    {
        public override Word Advance(float dt) => (Mind._spot = Mind.World.Stroll(Body)) != null ? Word.Success : Word.Failure;
    }

    private sealed class ChooseSpot : Step
    {
        public override Word Advance(float dt)
        {
            Mind._spot = Body.Position + Body.Forward.Rotated(Vector3.Up, Mathf.Pi * (Mind.Chance - 0.5f)) * Mathf.Lerp(4f, 12f, Mind.Chance);
            return Word.Success;
        }
    }

    private sealed class Amble : Step
    {
        private float _stuck;
        private Vector3 _last;

        public override Word Advance(float dt)
        {
            if (Mind._spot is not { } spot) return Word.Failure;
            if (Body.Go(spot, State.Number("goto_speed", Ambling), State.Number("reached_radius", 1f), dt)) return Body.Astray ? Word.Failure : Word.Success;
            _stuck = Body.Position.DistanceTo(_last) < 0.2f * dt ? _stuck + dt : 0f;
            _last = Body.Position;
            return _stuck > 1.5f ? Word.Failure : Word.Stay;
        }
    }

    private sealed class Linger(float time) : Step
    {
        public override Word Advance(float dt)
        {
            Body.Wait();
            return Time < time ? Word.Stay : Word.Success;
        }
    }
}
