using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Linq;

namespace SpiderBrowser.Combat;

internal sealed partial class Brawler
{
    private const float Endures = 4.5f, Sinking = 20f;
    private const uint Falls = 0x1FB;
    private static readonly uint Recovering = GameAssets.Hash("Reaction_Recover"), Knocked = GameAssets.Hash("Knock_Down_Blow"), Freed = GameAssets.Hash("Web_Recover"),
        Flying = GameAssets.Hash("Fly"), Afoot = GameAssets.Hash("Idle_Walk_Run"), Senseless = GameAssets.Hash("unconscious");

    private float _spent, _shaken;
    private Vector3 _struck;
    private float _sinks;
    private bool _down;

    private bool _stands;

    public bool Recovers => Stance == Stance.Reeling && Move?.Kind == Recovering;
    public bool Aloof { get; set; }

    private float Asks(uint what)
    {
        float length = Move is { } move ? MathF.Max(0.01f, (Loops ? move.Length : move.Once) / move.Rate) : 1f;
        return what switch
        {
            MoveRules.Plight => Health.Gone ? 2f : (_laced ? Health.Tied <= 0f : _shaken >= Endures) ? 0f : 3f,
            MoveRules.Since => _spent,
            MoveRules.Moment => _clock,
            MoveRules.Share => _spent / length,
            MoveRules.Left => 30f * (length - _spent),
            MoveRules.Height => Position.Y - Held - (world.Ground(Position) ?? -10000f),
            MoveRules.Upward => Airborne ? _speed.Y : 0f,
            MoveRules.Soon => Airborne ? Until(Stature) : 0f,
            MoveRules.Aside => _aside,
            MoveRules.Fists => Pounces ? 1f : 0f,
            _ => 0f
        };
    }

    private bool Overcomes(bool over)
    {
        _stands = false;
        if (Move is not { } move) return true;
        var next = move.Kind == Recovering && Mind?.Wakes(_shaken) == true ? moves.Rules.Asked(move, Flying, Asks) : null;
        if (next == move.State) next = null;
        next ??= moves.Rules.Next(move, Asks);
        if (next == null) return over;
        if (moves.Limp(next) is { } limp)
        {
            GoLimp(limp, _struck);
            return false;
        }
        if (moves.State(next) is not { } state || state.Kind != move.Kind && state.Kind != Recovering && state.Kind != Knocked && state.Kind != Freed)
        {
            _stands = next == "idle";
            return true;
        }
        if (state != move) Play(state, state.Kind == Recovering && next != "stun_to_fly_state" || state.Kind == Freed && state.Rolls);
        return false;
    }

    private void Sink(float dt)
    {
        _speed = Vector3.Zero;
        _flight = null;
        if (Move is not { Way: Falls }) return;
        _sinks += Sinking * dt;
        float left = Asks(MoveRules.Height), step = _sinks * dt;
        Position += Vector3.Down * Math.Clamp(step, 0f, MathF.Max(0f, left));
        if (left <= step) Lie(Position.Y - Held);
    }

    private float _aside;

    public bool Dodge(string category, float aside)
    {
        _aside = aside;
        if (First(category) is not { } answer) return false;
        _acts = [answer];
        _stage = 0;
        Stance = Stance.Acting;
        Play(answer, false);
        return true;
    }

    private Move? First(string category) =>
        moves.Rules.First(GameAssets.Hash(category), Asks) is { } first && moves.State(first) is { } state ? state : moves.Kind(category).FirstOrDefault();

    private uint _posed;

    public bool Pose(string category, string from = "")
    {
        if ((from == "" ? First(category) : moves.State(from)) is not { } first) return false;
        _posed = first.Kind;
        Play(first, first.Rolls);
        return true;
    }

    public bool Posing(string category) => _posed == GameAssets.Hash(category);

    public void Unpose()
    {
        if (_posed == 0) return;
        if (Stance == Stance.Idle && Move is { } move && moves.Rules.Asked(move, Flies ? Flying : Afoot, Asks) is { } next && moves.State(next) is { } state && state.Kind == _posed)
        {
            if (state != move) Play(state, false);
            return;
        }
        _posed = 0;
    }

    private void Hold()
    {
        if (_posed == 0) return;
        if (Stance != Stance.Idle || Move is not { } move || move.Kind != _posed)
        {
            _posed = 0;
            return;
        }
        if (moves.Rules.Next(move, Asks) is { } next)
        {
            if (moves.State(next) is not { } state || state.Kind != _posed) _posed = 0;
            else if (state != move || !Loops) Play(state, state.Rolls);
        }
        else if (!Loops && _clock >= move.Once && !moves.Rules.Leads(move)) _posed = 0;
    }

    private void Lie(float ground) => (_down, _feet, _hop) = (true, ground, 0f);
}
