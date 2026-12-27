using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class AgentEffects
{
    internal const uint Dash = 200, Hop = 201, Bound = 202, Lands = 203, Crash = 204, Tread = 205, Heave = 206, Smash = 207, Finish = 208, Burst = 209,
        Swells = 210, Shrinks = 211, Holds = 212, Frees = 213, Eats = 214, Unfurls = 215, Lashes = 216, Hooks = 230, Shots = 231, Loads = 232, Booms = 240, Smokes = 242, Zaps = 241, Orders = 6;

    private readonly record struct Piece(string Name, float Lasts, Color? Tint = null, float Size = 1f);

    private static readonly Dictionary<uint, Piece[]> Parts = new()
    {
        [Hop] = [new("FX_DUSTCLOUD", 0.05f, new Color(1f, 1f, 1f, 0.6f))],
        [Bound] = [new("FX_CONCRETEHIT_LG", 0.12f)],
        [Lands] = [new("FX_VNM_JUMPIMPACT", 0.3f)],
        [Crash] = [new("FX_RHINO_FTSTEP", 0.14f)],
        [Tread] = [new("FX_DUSTCLOUD", 0.02f, new Color(1f, 1f, 1f, 0.3f))],
        [Smokes] = [new("FX_DUSTCLOUD", 0.05f, new Color(1.5f, 1.5f, 1.6f, 0.7f), 0.33f)],
        [Heave] = [new("FX_VNM_JUMPIMPACT", 0.3f)],
        [Smash] = [new("FX_GENHIT_LG", 0.3f)],
        [Finish] = [new("FX_GENHIT_LG", 0.3f), new("FX_CONCRETEHIT_BAR", 0.06f)],
        [Burst] = [new("FX_GENHIT_MED", 0.3f)],
        [Zaps] = [new("FX_GENHIT_MED", 0.25f)]
    };

    private readonly GameAssets _assets;
    private readonly Dictionary<string, GameEntry> _found = [];
    internal Texture2D? Trail { get; }

    internal AgentEffects(GameAssets assets)
    {
        _assets = assets;
        foreach (string home in new[] { "S03_FX_PACK", "V02_CUTSCENE1_PACK", "S01_GAMEPLAY_PACK" })
        {
            if (!assets.TryGet($"game://packs/pc/{home}.PCPACK", out var pack)) continue;
            foreach (string name in Parts.Values.SelectMany(p => p).Select(p => p.Name).Distinct())
                if (!_found.ContainsKey(name) && pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is { } entry && GameEffect.Create(assets, entry, quiet: true) is { } trial)
                {
                    _found[name] = entry;
                    trial.Free();
                }
        }
        if (assets.TryGet("game://packs/pc/ULTIMATE_SPIDERMAN.PCPACK", out var spider) && spider.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash("ULTIMATE_SPIDERMAN")) is { } model)
            Trail = assets.ResolveTexture(model, "fx_m_trail");
    }

    internal bool Show(Node world, uint what, Vector3 at)
    {
        if (!Parts.TryGetValue(what, out var pieces)) return false;
        foreach (var (name, lasts, tint, size) in pieces)
        {
            if (!_found.TryGetValue(name, out var entry) || GameEffect.Create(_assets, entry, quiet: true) is not { } effect) continue;
            world.AddChild(effect);
            effect.Left = lasts + 1.4f;
            world.GetTree().CreateTimer(lasts, false).Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(effect)) effect.Emitting = false;
            };
            if (tint is { } colour) effect.Tint = colour;
            effect.GlobalPosition = at;
            (effect.Size, effect.Scale) = (size, Vector3.One * size);
        }
        return true;
    }
}
