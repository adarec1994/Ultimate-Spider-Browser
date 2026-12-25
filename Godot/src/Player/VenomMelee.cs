using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;

namespace SpiderBrowser.Player;

public partial class Venom
{
    private static readonly uint LeapJump = GameAssets.Hash("Loco_Combat_Jump");

    protected override bool StrikesAtNobody => !_preparing;
    protected override bool Occupied => _preparing || Heaving;

    private protected override (IMark? Mark, int Zone) Seeks(CityLife life, Vector3 way, bool web) =>
        base.Seeks(life, way, web) is var found && web && found.Zone > CityLife.Targeted && life.Passer(Middle, way) is { Mark: not null } other ? other : found;

    protected override bool Springboard(uint kind, uint was, Vector3 direction)
    {
        if (was != LeapJump) return base.Springboard(kind, was, direction);
        (_fromWall, _launchType, _launchDirection) = (false, JumpType.SuperRun, direction);
        Takeoff();
        PlayOnce("BigJumpToFly");
        return true;
    }

    private static readonly (float At, float Hard, float Long)[] Breaks = [(0.7f, 0.3f, 1f), (1.4f, 0.4f, 1f), (1.8f, 1f, 0.1f)];
    private bool _landed;

    private static void Shake(float hard, float time) => Input.StartJoyVibration(0, hard, hard, time);

    private protected override void Starts(Attack attack)
    {
        base.Starts(attack);
        _landed = false;
        if (attack.Script == "feed_attack") Told?.Invoke("VENOM_HAS_FED");
        else if (attack.Script == "feed_loop") Drains();
    }

    private protected override void Runs(Attack attack, float before, float now, bool landed)
    {
        base.Runs(attack, before, now, landed);
        _landed |= landed;
        switch (attack.Script)
        {
            case "back_breaker" when _landed:
                foreach (var (at, hard, time) in Breaks)
                    if (before <= at && now > at) Shake(hard, time);
                break;
            case "face_smash" when before <= 0.65f && now > 0.65f: Shake(1f, 0.12f); break;
            case "feed_loop": Relish(now - before, landed); break;
        }
    }

    private protected override void Ends(Attack attack)
    {
        base.Ends(attack);
        if (attack.Script == "feed_loop") SwallowRest();
    }
}
