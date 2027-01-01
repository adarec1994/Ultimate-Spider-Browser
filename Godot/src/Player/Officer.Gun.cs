using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Player;

public partial class Officer
{
    private const float PistolHarm = 7f, CuffReach = 2.6f;
    public int Collared { get; private set; }
    private protected override (string Owner, string Name) Weapon => (OfficerData.Name, "cop_pistol");
    private protected override string Shoots => OfficerData.Shoots;
    private protected override bool Clubs => true;

    private protected override void Shoot(Arm gun, GameEntry home, Vector3 from, Vector3 way, IMark? mark)
    {
        City?.Life?.HeroFires(gun, home, _gun, from, way, new Blow(PistolHarm, Harm.Shot, way, "Wounded_Upper", "", 0.3f, true) { Binds = Ties }, 0f, mark);
        Tell(TellsShot, Meets(from, from + way * Farthest) ?? from + way * Farthest);
        Pads.Shake(0.25f, 0.15f, 0.07f);
        if (Random.Shared.Next(9) == 0) Sounds?.Say("officer_shoots", "2", "1");
    }

    protected override void PressGrab()
    {
        if (!Collars()) base.PressGrab();
    }

    private bool Collars()
    {
        if (!IsOnFloor() || _holds > 0f || CurrentAttack != null || City?.Life?.Collars(Middle, CuffReach) is not { } caught) return false;
        Lowers();
        _guarding = false;
        ++Collared;
        Tell(TellsCuffs, caught.Place);
        var ahead = -caught.Ahead.Slide(Up).Normalized();
        var spot = caught.Place - ahead * Brawler.ArrestGap;
        GlobalPosition = new Vector3(spot.X, GlobalPosition.Y, spot.Z);
        Turned(ahead);
        Velocity = Vector3.Zero;
        PlayOnce(GunnerData.Arrests);
        _holds = Motion.Duration(GunnerData.Arrests);
        Sounds?.Say("officer_arrests", "2", "1");
        return true;
    }
}
