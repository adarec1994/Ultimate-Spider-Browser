using Godot;
using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private Foe? Dreaded => _nerve is not { } nerve ? World.Known(Body, "HERO") : nerve.Hunter is { } hunter ? World.Sees(hunter) : _foe;

    static partial void AddFear()
    {
        Known[0x5B] = () => new Wary();
        Known[0x148] = () => new GoThere();
        Known[0x179] = () => new TakesFright();
        Known[0x17A] = () => new Flees();
        AddNerve();
        AddCover();
    }

    private sealed class Wary : Step
    {
        public override void Begin() => Body.Wait(State.Text("idle_als_category"));

        public override Word Advance(float dt)
        {
            Body.Wait(State.Text("idle_als_category"));
            return Mind.Dreaded is { Standing: true } foe && Notices(foe) ? Word.Success : Word.Stay;
        }

        private bool Notices(Foe foe)
        {
            var way = foe.Position - Body.Position;
            float far = way.Length();
            bool ahead = way.Dot(Body.Forward) > far * MathF.Cos(Mathf.DegToRad(Mind.Number("vision_ang", 45f)));
            return far < Mind.Number("viable_radius", 8f) || ahead && far < Mind.Number("vision_range", 20f) && !Mind.World.Obstructed(Body.Position, foe.Position);
        }
    }

    private sealed class TakesFright : Step
    {
        public override Word Advance(float dt) => Word.Success;
        public override string Detour(Word word) => "flee_from_entity";
    }

    private sealed class Flees : Step
    {
        private bool _runs;

        public override Word Advance(float dt)
        {
            if (Mind.Dreaded is not { } foe || Mind.World.Obstructed(Body.Position, foe.Position)) return Word.Success;
            if (Refuge(foe.Position) is not { } place) return Word.Failure;
            (_runs, Mind._spot, Mind._near) = (true, place, 2f);
            return Word.Success;
        }

        public override string Detour(Word word) => _runs ? "fleeing_from_entity" : "";

        private Vector3? Refuge(Vector3 from)
        {
            const float Off = 0.5f, Furthest = 90f;
            float far = State.Number("desired_distance", 30f), enough = State.Number("distance_for_reflect", 0.75f * far), least = State.Number("min_distance_for_flee", 4f);
            var here = Body.Position;
            var at = here;
            var best = from + (here - from).Normalized() * far;
            if (Mind.World.Meets(here, best) is var (point, normal))
            {
                best = point + Off * normal;
                var next = best;
                far = MathF.Min(far, Furthest);
                for (int i = 0; i < (int)State.Number("num_reflections", 1f); ++i)
                {
                    var way = next - at;
                    if (way.Length() >= enough || way.Length() < 0.01f) break;
                    way = way.Bounce(normal).Normalized();
                    (at, next) = (next, next + way * far);
                    var wall = Mind.World.Meets(at, next);
                    if (wall is var (hit, off)) (next, normal) = (hit + Off * off, off);
                    if (next.DistanceSquaredTo(here) > best.DistanceSquaredTo(here)) best = next;
                    if (wall == null) break;
                }
            }
            return best.DistanceTo(here) >= least ? best : null;
        }
    }
}
