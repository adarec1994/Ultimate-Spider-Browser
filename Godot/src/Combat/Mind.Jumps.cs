using Godot;
using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private abstract class StdJump : Step
    {
        private const float Turns = 0.1f;
        private int _part;
        protected Vector3 From, Ahead;
        protected string Category => State.Text("jump_als_category") is { Length: > 0 } named ? named : "Jump";
        protected virtual bool Off => Body.Off;
        protected abstract Vector3? Goal();
        protected abstract Vector3 After();

        public override void Begin()
        {
            (From, Ahead, _part) = (Body.Position, Body.Forward, 0);
            if (Resumed) return;
            if (Body.Prepares(Category) is { } first) Body.Show(first);
            else Draw();
        }

        public override void Again() { }

        private void Draw()
        {
            _part = 1;
            Body.Show(Body.Draws(Category));
        }

        public override Word Advance(float dt)
        {
            if (Resumed) return Word.Failure;
            if (_part == 2 && !Body.Airborne) return Body.Stance == Stance.Acting ? Word.Stay : Down;
            if (Goal() is not { } goal) return Word.Failure;
            if (_part < 2) Body.Turn(Body.Draws(Category) is { Backward: true } ? Body.Position - goal : goal - Body.Position, MathF.PI * dt / Turns);
            if (_part == 0 && Time >= Turns) Draw();
            if (_part == 1 && Off)
            {
                _part = 2;
                Spring(goal);
            }
            else if (_part == 2)
            {
                Body.Home(goal);
                return Aloft(goal, dt);
            }
            return Word.Stay;
        }

        protected virtual void Spring(Vector3 goal)
        {
            float low = State.Number("height_min", 3f), most = State.Number("height_max", 3f), high = 0.5f * (low + most);
            float near = State.Number("height_range_dist_min", -1f), far = State.Number("height_range_dist_max", -1f);
            if (near >= 0f) high = Map(((goal - Body.Position) with { Y = 0f }).Length(), near, far, low, most);
            if (goal.Y + high < Body.Position.Y) goal.Y = Body.Position.Y - high + 0.1f;
            Body.Spring(goal, goal.Y + high, State.Number("gravity", 8f), Category, State.Number("cheat_radius", -1f));
        }

        protected virtual Word Down => Word.Success;
        protected virtual Word Aloft(Vector3 goal, float dt) => Word.Stay;

        public override bool Moves => _part == 2 && !Body.Airborne;
        public override void Glide(float dt) => Body.Turn(After(), 10f * dt);
    }
}
