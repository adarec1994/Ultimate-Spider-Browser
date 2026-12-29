using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Boomerang
{
    private const uint Tells = 540, TellsThrow = 540, TellsHurl = 541, TellsCircle = 542, TellsRight = 543, TellsLeft = 544, TellsBurst = 545, TellsRound = 546, TellsWard = 547, TellsPlain = 548, TellsJets = 549, TellsCold = 550, Told = 551;
    private const float Reminds = 1f, Cools = 1.8f;
    private readonly GameEffect?[] _flames = new GameEffect?[2];
    private readonly int[] _feet = [-1, -1];
    private readonly List<ThrownBlade> _ghosts = [];
    private float _warded, _reminds, _burns = -1f;
    private bool _burnt;

    public int Learnt { get; private set; }
    public int Ghosts => _ghosts.FindAll(IsInstanceValid).Count;
    public bool Burning => _flames[0] != null || _flames[1] != null;
    public int Holding => (_held[0] is { Visible: true } ? 1 : 0) + (_held[1] is { Visible: true } ? 1 : 0);

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) City?.Life?.Flash(Impacts, what, at);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Tells and < Told)
        {
            Learns(what, at);
            return;
        }
        if (GetParent() is not { } world) return;
        if (what == BoomerangEffects.Booms && Afar != null)
        {
            _ghosts.RemoveAll(g => !IsInstanceValid(g));
            if (_ghosts.Find(g => g.Bursts) is { } late) late.QueueFree();
        }
        Effects?.Show(world, what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null || GetParent() is not { } world) return;
        ++Learnt;
        switch (what)
        {
            case TellsThrow or TellsHurl or TellsCircle:
                (_act, _actTime) = (what == TellsThrow ? Act.Throws : what == TellsHurl ? Act.Hurls : Act.Circles, 0f);
                break;
            case TellsRight or TellsLeft or TellsBurst:
                _ghosts.RemoveAll(g => !IsInstanceValid(g));
                var ghost = new ThrownBlade(this, Palm, at, null, what == TellsLeft ? -1f : 1f, what == TellsBurst, ghost: true);
                _ghosts.Add(ghost);
                world.AddChild(ghost);
                break;
            case TellsRound: world.AddChild(new CirclingBlade(this, MathF.Atan2(Onward.X, Onward.Z), true)); break;
            case TellsWard:
                _warded = 0f;
                Wards(true);
                break;
            case TellsPlain: Wards(false); break;
            case TellsJets: _burns = 0f; break;
            case TellsCold: _burns = -1f; break;
        }
    }

    private void Glimmers()
    {
        bool burns = !Stricken && !Down && (Afar != null ? _burns >= 0f : _jets || _brakes);
        if (Afar == null)
        {
            _reminds -= 1f / Engine.PhysicsTicksPerSecond;
            if (burns != _burnt || burns && _reminds <= 0f) Tell(burns ? TellsJets : TellsCold, Middle);
            if (burns != _burnt || _reminds <= 0f) _reminds = Reminds;
            _burnt = burns;
        }
        for (int i = 0; i < 2; ++i)
        {
            if (burns && _flames[i] == null && _feet[i] >= 0 && Effects?.Flame() is { } made)
            {
                AddChild(_flames[i] = made);
                made.TopLevel = true;
            }
            if (_flames[i] is not { } flame) continue;
            if (!burns || !IsInstanceValid(flame))
            {
                if (IsInstanceValid(flame)) flame.QueueFree();
                _flames[i] = null;
                continue;
            }
            var foot = Rig.GlobalTransform * Rig.GetBoneGlobalPose(_feet[i]);
            var down = -Visual.GlobalBasis.Y.Normalized();
            flame.GlobalTransform = new Transform3D(Basis.LookingAt(-down, MathF.Abs(down.Y) > 0.98f ? Onward : Up), foot.Origin + down * 0.12f);
        }
        int left = Warding ? 0 : Afar != null ? Math.Max(0, Most - Ghosts) : _stock;
        for (int i = 0; i < 2; ++i) if (_held[i] is { } hand) hand.Visible = left > i;
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _spins += dt;
        _actTime += dt;
        if (_act != Act.None && (!Doing.TryGetValue(_act, out var doing) || _actTime > doing.Lasts)) _act = Act.None;
        if (_burns >= 0f && (_burns += dt) > Cools) _burns = -1f;
        if (Warding && (_warded += dt) > 1f) Wards(false);
        Glimmers();
    }
}
