using Godot;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private void Casts(Assault move, string limb)
    {
        const float Blind = 10f, Straight = 0.25f;
        var goal = move.First?.Place ?? Middle + (move.Heading.IsZeroApprox() ? Facing : move.Heading) * Blind;
        _web.Shoot(limb, move.Mark, move.Mark?.Place ?? goal.Lerp(Middle - Visual.GlobalBasis.Z.Normalized() * Blind, Straight));
    }
}
