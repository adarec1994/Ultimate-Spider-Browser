using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;

namespace SpiderBrowser.Player;

public partial class SpiderMan
{
    private Attack? _sweep;
    private protected virtual Attack? Sweeping => _sweep;

    private static Attack Sweep(string name, float damage, string reaction, float radius, float flings) =>
        new(GameAssets.Hash(name), name, reaction, "Dodge", damage, Style.Heavy, Approach.None, 0f, radius, 3f, false, new Cue(0u, 0u, MoveTree.Nobody, 0f, 1000f, 0f, 1000f, 0, [])) { Flings = flings };

    private protected int Strikes(string name, float damage, string reaction, Vector3 from, Vector3 to, float radius, bool anew = true, float flings = 0f)
    {
        if (City is not { } city) return 0;
        _sweep = Sweep(name, damage, reaction, radius, flings);
        if (anew) city.BeginPropAttack();
        else city.Life?.Wields(_sweep);
        city.Strike(from, from, to, radius, damage);
        _sweep = null;
        var swept = city.Life?.Swept;
        foreach (var (surface, at) in swept ?? [])
        {
            Sounds?.Foley("ATTACK_IMPACT", surface, 1f);
            city.Life?.Flash(Impacts, Impacts.Lands, at);
        }
        return swept?.Count ?? 0;
    }
}
