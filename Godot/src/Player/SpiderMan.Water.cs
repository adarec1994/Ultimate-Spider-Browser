using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private const float Abyss = -80f, Dive = 2.2f, Blackout = 0.2f;
    private bool _washed;
    private float _under;

    internal bool Underwater { get => Eye.Underwater; set => Eye.Underwater = value; }
    protected virtual (float Back, float Down) Clinging => (0.42f, 0.4f);

    private bool Drowned() => City is { } city ? !city.Encloses(GlobalPosition) && (GlobalPosition.Y < Abyss || city.Story is not { Playing: true, Echoes: false } && city.IsWater(Middle)) : GlobalPosition.Y < Abyss;

    private void GoesUnder()
    {
        if (City is not { } city || GlobalPosition.Y < Abyss || city.WayOut(Middle) == null)
        {
            LeaveWater();
            return;
        }
        city.Splash(Middle);
        Revive();
        (Visible, Underwater, _under) = (false, true, Dive);
        GlobalPosition = GlobalPosition with { Y = -2f - RootOffset.Y };
        ResetPhysicsInterpolation();
    }

    private bool Dives(float dt)
    {
        if (_under <= 0f) return false;
        float before = _under;
        _under -= dt;
        if (before > Blackout && _under <= Blackout) City?.Hud?.Fade(true, Blackout);
        if (_under > 0f) return true;
        (Visible, Underwater) = (true, false);
        City?.Hud?.Fade(false, 0.5f);
        LeaveWater();
        Sounds?.Say("get_wet", "WAIT", "HIGH");
        return true;
    }

    internal void LeaveWater()
    {
        if (City?.WayOut(Middle) is { } mark) ClimbOut(mark);
        else Respawn();
    }

    private protected (Vector3 Wall, Vector3 Ledge)? Quay(Transform3D mark)
    {
        const float Behind = 0.6f, Below = 0.1f, Reach = 2f, Over = 2f, Drop = 3f;
        Vector3 up = mark.Basis.Y.Normalized(), ahead = -mark.Basis.Z.Normalized();
        Vector3 from = mark.Origin - up * Below - ahead * Behind, over = mark.Origin + up * Over + ahead * Behind;
        return Ray(from, from + ahead * Reach) is { } wall && Ray(over, over - up * Drop) is { } ledge ? (wall.Position, ledge.Position) : null;
    }

    private protected virtual void ClimbOut(Transform3D mark)
    {
        Vector3 up = mark.Basis.Y.Normalized(), ahead = -mark.Basis.Z.Normalized(), at = mark.Origin;
        uint from = Kinds.GetValueOrDefault(Motion.Selected);
        Renew();
        var (back, down) = Clinging;
        if (Quay(mark) is var (wall, ledge)) at = (wall with { Y = ledge.Y }) - ahead * back - up * down;
        (Wall, Facing) = (-ahead, up);
        (_wallTime, _slack, _strayed) = (0f, 0f, 0f);
        Grasp(from, Wall, at + ahead * back);
        (GlobalPosition, _moved, _firm, _cut, _washed) = (at - RootOffset, Vector3.Zero, true, true, true);
        if (Tuning.Flag("loco_allow_wallrun", true)) (_course, _courseUp) = (Facing, Wall);
        Visual.Transform = new Transform3D(Basis.LookingAt(Facing, Wall), RootOffset);
        _peak = GlobalPosition.Y;
        ResetPhysicsInterpolation();
    }
}
