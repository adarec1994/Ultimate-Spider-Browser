using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class GoblinEffects(GameAssets assets, GameEntry pack) : RhinoEffects(assets, pack)
{
    internal const uint Blasts = 480, Stomps = 481;
    private const string Ball = "FX_GG_FIREBALL", Hand = "FX_GG_FIREBALLCHRGUP", Halo = "FX_GG_AURA", Trail = "FX_GG_AURA_SMOKE", Flames = "FX_GG_FIREJUMP", Stomp = "FX_GG_FIRESTOMP", Boom = "FX_EXPLO_AERIALSM", Dust = "FX_VNM_JUMPIMPACT";

    private static readonly Dictionary<uint, Piece[]> s_own = new()
    {
        [Lands] = [new(Dust)], [Pounds] = [new(Dust, 1.3f), new(Stomp, 0.7f)], [Punches] = [new(Dust, 1.5f)], [Dashes] = [new(Dust)], [Falls] = [new(Dust, 1.6f)], [Walls] = [new(Dust, 1.6f)], [Blasts] = [new(Boom, 1.2f)], [Stomps] = [new(Stomp, 1.3f), new(Dust, 2f)]
    };

    protected override Dictionary<uint, Piece[]> Parts => s_own;
    private readonly GameAssets _files = assets;
    private readonly GameEntry _pack = pack;

    private GameEffect? Held(string name)
    {
        if (_pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is not { } entry || GameEffect.Create(_files, entry, quiet: true) is not { } effect) return null;
        effect.Kept = true;
        effect.ProcessMode = Node.ProcessModeEnum.Pausable;
        return effect;
    }

    internal GameEffect? Fireball() => Held(Ball);
    internal GameEffect? Handful() => Held(Hand);
    internal GameEffect? Aura() => Held(Halo);
    internal GameEffect? Smoke() => Held(Trail);
    internal GameEffect? Jet() => Held(Flames);
}
