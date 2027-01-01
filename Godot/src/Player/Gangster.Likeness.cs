using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Gangster
{
    private const uint Tells = 630, TellsShot = 630, TellsWinds = 631, TellsHatchet = 632, TellsLob = 633, TellsBoom = 634, TellsSlam = 635, TellsDash = 636, Told = 637;
    private float _dashed;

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
            case TellsWinds:
                (_throws, _freed, _aimTime) = (true, false, 0f);
                break;
            case TellsHatchet or TellsLob:
                _freed = true;
                world.AddChild(what == TellsLob ? new MercGrenade(this, Muzzle, at, true) : new ThrownHatchet(this, Muzzle, at, true));
                Sounds?.Play("THROW", Loud(Middle), 3);
                break;
            case TellsBoom:
                Effects?.Show(world, ShieldEffects.Booms, at);
                Sounds?.Play("EXPLODE", Loud(at), 3);
                break;
            case TellsSlam: Quakes(at); break;
            case TellsDash:
                _dashed = DashLasts;
                Trails(true);
                Sounds?.Play("whoosh", Loud(at), 2);
                break;
            case TellsShot:
                (_told, _aimTime) = (1.2f, 0f);
                var from = Muzzle;
                var gap = at - from;
                if (gap.IsZeroApprox() || _pistol is not { } gun || _home is not { } home) return;
                City?.Life?.HeroFires(gun, home, _gun, from, gap.Normalized(), new Blow(0f, Harm.Shot, gap.Normalized()), 0f, null, gap.Length() + 2f);
                break;
        }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _told -= dt;
        _aimTime = MathF.Min(Held, _aimTime + dt);
        if (_throws && _aimTime >= Throws[(int)Post].Lasts) _throws = false;
        if (_dashed > 0f && (_dashed -= dt) <= 0f) Trails(false);
        Shown();
    }
}
