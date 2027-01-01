using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class HighRoller
{
    private const uint Tells = 640, TellsShot = 640, TellsWinds = 641, TellsBlast = 642, TellsZap = 643, TellsLob = 644, TellsBoom = 645, Told = 646;

    public int Learnt { get; private set; }

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) City?.Life?.Flash(Impacts, what, at);
    }

    internal override void Shows(uint what, Vector3 at)
    {
        if (what is >= Tells and < Told) Learns(what, at);
        else if (GetParent() is { } world) Effects?.Show(world, what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null || GetParent() is not { } world) return;
        ++Learnt;
        switch (what)
        {
            case TellsBoom:
                Effects?.Show(world, ShieldEffects.Booms, at);
                Sounds?.Play("roller_boom", Loud(at), 3);
                break;
            case TellsWinds: _told = 1.4f; break;
            case TellsLob:
                _told = 1.2f;
                world.AddChild(new MercGrenade(this, Muzzle, at, true));
                Sounds?.Play("roller_launch", Loud(Middle), 3);
                break;
            case TellsZap:
                (_told, _zap) = (0f, 0f);
                Arcs(at);
                Feigns(_spark, _taser, Nozzle, at, 0f);
                break;
            default:
                _told = 1.2f;
                Feigns(what == TellsShot ? _bolt ?? _pistol : _pistol, _gun, Muzzle, at, what == TellsBlast ? BlastWide : 0f);
                break;
        }
    }

    private void Feigns(Arm? gun, Node3D? holder, Vector3 from, Vector3 at, float blast)
    {
        var gap = at - from;
        if (gap.IsZeroApprox() || gun == null || _home is not { } home) return;
        var way = gap.Normalized();
        City?.Life?.HeroFires(gun, home, holder, from, way, new Blow(0f, Harm.Shot, way), blast, null, gap.Length() + 2f);
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _told -= dt;
        if (_zap >= 0f && (_zap += dt) > 0.4f) _zap = -1f;
        _aimTime = MathF.Min(Held, _aimTime + dt);
        Shown();
    }
}
