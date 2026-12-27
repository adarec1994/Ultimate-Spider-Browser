using Godot;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed record HeroRole(string Name, string Title, bool Symbiote = false, string Figure = "", string Home = "", string Icon = "", GuestKit? Kit = null)
{
    internal static readonly HeroRole Spider = new("SpiderMan", "SPIDER-MAN", Icon: "U_I_BIG_SPIDEY"), Venom = new("Venom", "VENOM", Symbiote: true, Icon: "U_I_BIG_VENOM"),
        Gwen = new("SpiderGwen", "SPIDER-GWEN", Figure: "res://characters/spider_gwen/original.res", Kit: GwenData.Kit),
        Miles = new("MilesMorales", "MILES MORALES", Figure: "res://characters/miles_morales/miles_morales.res", Kit: MilesData.Kit),
        Agent = new("AgentVenom", "AGENT VENOM", Figure: "res://characters/agent_venom/agent_venom.res", Home: "VENOM"),
        Sable = new("SilverSable", "SILVER SABLE", Home: "PK_V04_VENOM_VS_SILVER_SABLE", Icon: "U_I_BIG_SABLE");
    internal static readonly HeroRole[] All = [Spider, Venom, Gwen, Miles, Sable, Agent];

    internal string Scene => $"res://src/Player/{Name}.tscn";
    internal string Pack => Home.Length > 0 ? Home : Symbiote ? "VENOM" : "ULTIMATE_SPIDERMAN";
    internal bool Guest => Figure.Length > 0;
    internal bool Joins => Guest && this != Agent;
    internal HeroCostume[] Suits => Symbiote ? HeroCostume.Venom : this == Spider ? HeroCostume.Spider : this == Gwen ? HeroCostume.Gwen : this == Miles ? HeroCostume.Miles : this == Agent ? HeroCostume.Agent : [HeroCostume.Default(false)];
    internal bool Available(GameAssets assets) => Guest ? ResourceLoader.Exists(Figure) : assets.TryGet($"game://packs/pc/{Pack}.PCPACK", out _);

    internal static HeroRole? Named(string name) => Array.Find(All, r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Title.Equals(name, StringComparison.OrdinalIgnoreCase));
    internal static HeroRole Of(SpiderMan hero) => hero is Player.Sable ? Sable : hero is Player.AgentVenom ? Agent : hero is Player.Venom ? Venom : Named(hero.Name) ?? Spider;
}
