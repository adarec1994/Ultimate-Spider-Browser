using Godot;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed record HeroRole(string Name, string Title, bool Symbiote = false, string Figure = "")
{
    internal static readonly HeroRole Spider = new("SpiderMan", "SPIDER-MAN"), Venom = new("Venom", "VENOM", Symbiote: true),
        Gwen = new("SpiderGwen", "SPIDER-GWEN", Figure: "res://characters/spider_gwen/spider_gwen.res");
    internal static readonly HeroRole[] All = [Spider, Venom, Gwen];

    internal string Scene => $"res://src/Player/{Name}.tscn";
    internal string Pack => Symbiote ? "VENOM" : "ULTIMATE_SPIDERMAN";
    internal bool Guest => Figure.Length > 0;
    internal bool Available(GameAssets assets) => Guest ? ResourceLoader.Exists(Figure) : assets.TryGet($"game://packs/pc/{Pack}.PCPACK", out _);

    internal static HeroRole? Named(string name) => Array.Find(All, r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Title.Equals(name, StringComparison.OrdinalIgnoreCase));
    internal static HeroRole Of(SpiderMan hero) => Named(hero.Name) ?? (hero is Player.Venom ? Venom : Spider);
}
