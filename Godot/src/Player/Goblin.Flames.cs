using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Goblin
{
    private const uint Tells = 490, TellsHands = 490, TellsAura = 494, TellsDark = 495, TellsFrom = 496, TellsQuick = 497, TellsBig = 498, Told = 499;
    private const float Grown = 0.6f, Strays = 14f, Longest = 8f;

    private readonly GameEffect?[] _hands = new GameEffect?[2];
    private readonly List<GameEffect> _aura = [];
    private readonly List<Node3D> _ghosts = [];
    private Vector3 _castFrom;
    private int _clutched;
    private float _held, _lit;

    public int Hands => _clutched;
    public bool Lit => _aura.Count > 0;
    public int Ghosts => _ghosts.FindAll(IsInstanceValid).Count;

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) Flash(what, at);
    }

    private void TellFire(Vector3 from, Vector3 goal, float strong)
    {
        Tell(TellsFrom, from);
        Tell(strong > Quick ? TellsBig : TellsQuick, Meets(from, from + (goal - from).Normalized() * LaserFar, 0.45f) ?? goal);
    }

    private void Clutches(int hands)
    {
        if (hands == _clutched) return;
        _clutched = hands;
        for (int i = 0; i < 2; ++i)
        {
            bool on = (hands & 1 << i) != 0;
            if (on == (_hands[i] != null)) continue;
            if (!on)
            {
                if (IsInstanceValid(_hands[i])) _hands[i]!.QueueFree();
                _hands[i] = null;
                continue;
            }
            if (Fires?.Handful() is not { } flame) continue;
            AddChild(flame);
            flame.TopLevel = true;
            flame.Scale = Vector3.One * 0.1f;
            _hands[i] = flame;
        }
        _held = 0f;
        Tell(TellsHands + (uint)hands, Middle);
    }

    private void Ignites(bool on)
    {
        if (on == Lit) return;
        _lit = 0f;
        if (on)
        {
            foreach (var flame in new[] { Fires?.Aura(), Fires?.Smoke() })
            {
                if (flame == null) continue;
                Visual.AddChild(flame);
                _aura.Add(flame);
            }
            if (!Lit) return;
            Sounds?.Play("goblin_aura", 0.7f);
        }
        else
        {
            foreach (var flame in _aura)
                if (IsInstanceValid(flame))
                {
                    flame.Emitting = false;
                    flame.Left = 1.2f;
                    flame.Kept = false;
                }
            _aura.Clear();
        }
        Tell(on ? TellsAura : TellsDark, Middle);
    }

    private void Burns(float dt)
    {
        _held += dt;
        for (int i = 0; i < 2; ++i)
            if (_hands[i] is { } flame && IsInstanceValid(flame))
            {
                flame.GlobalPosition = Tip(i == 0 ? RightHand : LeftHand) ?? Middle;
                flame.Scale = Vector3.One * Mathf.Lerp(0.1f, 1f, MathF.Min(1f, _held / Grown));
            }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        Burns(dt);
        _lit += dt;
        if (Lit && _lit > Longest) Ignites(false);
        if (_clutched != 0 && _held > Longest) Clutches(0);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is < Tells or >= Told)
        {
            if (what == GoblinEffects.Blasts) Lays(at);
            base.Shows(what, at);
            return;
        }
        if (Afar == null || GetParent() is not { } world) return;
        switch (what)
        {
            case < TellsAura: Clutches((int)(what - TellsHands)); break;
            case TellsAura: Ignites(true); break;
            case TellsDark: Ignites(false); break;
            case TellsFrom: _castFrom = at; break;
            default:
                _ghosts.RemoveAll(g => !IsInstanceValid(g));
                var ghost = new GoblinFire(this, _castFrom, at - _castFrom, what == TellsBig ? Big : Quick, null, at);
                world.AddChild(ghost);
                _ghosts.Add(ghost);
                break;
        }
    }

    private void Lays(Vector3 at)
    {
        if (Afar == null) return;
        Node3D? nearest = null;
        foreach (var ghost in _ghosts)
            if (IsInstanceValid(ghost) && ghost.GlobalPosition.DistanceTo(at) is var far && far < (nearest?.GlobalPosition.DistanceTo(at) ?? Strays)) nearest = ghost;
        if (nearest == null) return;
        _ghosts.Remove(nearest);
        nearest.QueueFree();
    }
}
