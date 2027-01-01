using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

public partial class Mercenary
{
    private const uint Tells = 620, TellsShot = 620, TellsHeavy = 621, TellsLob = 622, TellsBoom = 623, Told = 624;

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
        if (what == TellsBoom)
        {
            Effects?.Show(world, ShieldEffects.Booms, at);
            Sounds?.Play("merc_boom", Loud(at), 3);
            return;
        }
        (_told, _aimTime) = (1.2f, 0f);
        var from = Muzzle;
        if (what == TellsLob)
        {
            world.AddChild(new MercGrenade(this, from, at, true));
            Sounds?.Play("merc_launch", Loud(from), 3);
            return;
        }
        var gap = at - from;
        if (gap.IsZeroApprox() || _pistol is not { } gun || _home is not { } home) return;
        var way = gap.Normalized();
        int count = Gun == MercGun.Shotgun ? Pellets : 1;
        for (int i = 0; i < count; ++i)
        {
            var goes = i == 0 ? way : Strays(way, Wide);
            City?.Life?.HeroFires(gun, home, _gun, from, goes, new Blow(0f, Harm.Shot, goes), what == TellsHeavy ? 1f : 0f, null, gap.Length() + 2f, i > 0);
        }
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        _told -= dt;
        _aimTime = MathF.Min(Levelled, _aimTime + dt);
        Shown();
    }
}
