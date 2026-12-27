using Godot;
using SpiderBrowser.Combat;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    internal VenomShock? Volts { get; set; }
    internal virtual void Shows(uint what, Vector3 at) => Volts?.Show(this, what, at);
    internal virtual void Likens(float dt) { }

    private static bool Bodily(Attack attack) => (int)attack.Style is < 4 or 13;

    private bool Electric(Attack attack) => Volts != null && attack.Harms && Bodily(attack) && !attack.Name.Contains("Web", StringComparison.OrdinalIgnoreCase);

    private void Charges(Assault move)
    {
        if (!Electric(move.Attack)) return;
        if (Motion.Signals(move.State).FirstOrDefault(s => s.Is("ATTACK"))?.Actor is not { } limb) return;
        int which = Array.FindIndex(VenomShock.Limbs, l => l.Equals(limb, StringComparison.OrdinalIgnoreCase));
        if (which < 0 || !VenomShock.Lucky(VenomShock.Charges)) return;
        Sounds?.Play(VenomShock.Crackle, 0.45f);
        City?.Life?.Flash(Impacts, VenomShock.Charges + (uint)which, Tip(limb) ?? Middle);
    }

    private protected virtual void Shocks(Attack attack, Vector3 at)
    {
        if (!Electric(attack)) return;
        bool last = attack.Name is "Punch5" or "Kick5";
        if (!VenomShock.Lucky(last ? VenomShock.Bursts : VenomShock.Hits)) return;
        Sounds?.Play(last ? VenomShock.Boom : VenomShock.Zap, last ? 0.9f : 0.75f);
        City?.Life?.Flash(Impacts, last ? VenomShock.Bursts : VenomShock.Hits, at);
    }
}
