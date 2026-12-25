using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private const float Bends = 200f;
    private Vector3? _goal;
    private Vector3 _meant;
    private float _slack;

    public bool Raised
    {
        get
        {
            const float Step = 1f, Beside = 1.4f;
            if (Airborne) return false;
            for (int side = 0; side < 4; ++side)
                if (_feet - world.Ground(Position + Beside * Vector3.Right.Rotated(Vector3.Up, side * MathF.PI / 2f)) > Step) return true;
            return false;
        }
    }

    private IReadOnlyList<Move> Clips(string category) => moves.Kind(category) is var all && all.Any(moves.Brief) ? [.. all.Where(m => !moves.Brief(m))] : all;
    public Move? Prepares(string category) => moves.Kind(category).FirstOrDefault(moves.Brief);
    public Move? Draws(string category) => Clips(category).FirstOrDefault();
    public bool Off => Move?.When("ANIM_ACTION") is { } at ? _clock >= at : Shown;

    public int Passed(string signal) => Move?.Signals.Count(s => s.Is(signal) && s.Time <= _clock) ?? 0;

    public void Spring(Vector3 to, float apex, float gravity, string category, float slack)
    {
        _gravity = Gravity * gravity;
        float up = MathF.Sqrt(2f * _gravity * MathF.Max(0.1f, apex - Position.Y)), down = MathF.Sqrt(2f * _gravity * MathF.Max(0.1f, apex - to.Y));
        Launch(Level(to - Position) * (_gravity / (up + down)) + Vector3.Up * up, category, Move == Draws(category));
        (_goal, _meant, _slack) = (to, to, slack);
    }

    public void Fling(Vector3 to, float speed, float gravity, string category)
    {
        _gravity = Gravity * gravity;
        var way = Level(to - Position);
        float time = MathF.Max(0.05f, way.Length() / speed);
        Launch(way / time + Vector3.Up * ((to.Y - Position.Y) / time + 0.5f * _gravity * time), category, Move == Draws(category));
        (_goal, _meant, _slack) = (to, to, 0f);
    }

    public void Bound(Vector3 to, Vector3 first, float height, float time, float far, float slack, string category)
    {
        _gravity = 8f * height / (time * time);
        int stage = Move is { } move ? Math.Max(-1, Clips(category).ToList().IndexOf(move)) : -1;
        Launch(Level(to - Position).LimitLength(far) / time + 0.5f * _gravity * time * Vector3.Up, category, stage >= 0);
        (_goal, _meant, _slack, _stage) = (to, first, slack, Math.Max(0, stage));
    }

    public bool Charges(string category) => Move != null && Move == Draws(category) && !Shown;

    public void Home(Vector3 goal)
    {
        if (_goal != null) _goal = _slack > 0f ? _meant + (goal - _meant).LimitLength(_slack) : goal;
    }

    private void Bend(float dt)
    {
        if (_goal is not { } goal || Rooted) return;
        float left = (_speed.Y + MathF.Sqrt(MathF.Max(0f, _speed.Y * _speed.Y + 2f * _gravity * (Position.Y - goal.Y)))) / _gravity;
        if (left < 0.02f) return;
        _speed += (Level(goal - Position) / left - Level(_speed)).LimitLength(Bends * dt);
    }

    private float Until(float stature)
    {
        if (world.Ground(Position) is not { } ground) return float.MaxValue;
        float height = MathF.Max(0f, Position.Y - ground - stature);
        return (_speed.Y + MathF.Sqrt(_speed.Y * _speed.Y + 2f * _gravity * height)) / MathF.Max(0.01f, _gravity);
    }

    public void Dwell(string category, int index)
    {
        if (moves.Kind(category).ElementAtOrDefault(index) is not { } move) return;
        bool stays = moves.Next(move) == null;
        Play(move, stays);
        if (stays) return;
        (_acts, _stage, Stance) = ([move], 0, Stance.Acting);
    }
}
