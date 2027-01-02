using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

internal sealed record HeroRole(string Name, string Title, bool Symbiote = false, string Figure = "", string Home = "", string Icon = "", GuestKit? Kit = null, bool Roams = false)
{
    internal static readonly HeroRole Spider = new("SpiderMan", "SPIDER-MAN", Icon: "U_I_BIG_SPIDEY"), Venom = new("Venom", "VENOM", Symbiote: true, Icon: "U_I_BIG_VENOM"),
        Gwen = new("SpiderGwen", "SPIDER-GWEN", Figure: "res://characters/spider_gwen/original.res", Kit: GwenData.Kit),
        Miles = new("MilesMorales", "MILES MORALES", Figure: "res://characters/miles_morales/miles_morales.res", Kit: MilesData.Kit),
        Girl = new("SpiderGirl", "SPIDER-GIRL", Figure: "res://characters/spider_girl/spider_girl.res", Kit: GirlData.Kit),
        Sable = new("SilverSable", "SILVER SABLE", Home: "PK_V04_VENOM_VS_SILVER_SABLE", Icon: "U_I_BIG_SABLE", Roams: true),
        Torch = new("HumanTorch", "HUMAN TORCH", Home: "CH_VWR_JOHNNY_STORM", Icon: "U_I_BIG_HUMANTORCH", Roams: true),
        Carnage = new("Carnage", "CARNAGE", Symbiote: true, Home: "CH_VWR_CARNAGE", Icon: "U_I_BIG_CARNAGE", Roams: true),
        Rhino = new("Rhino", "RHINO", Symbiote: true, Home: "S04_RHINO_PHASE1", Icon: "U_I_BIG_RHINO", Roams: true),
        Wolverine = new("Wolverine", "WOLVERINE", Home: "CH_VWR_WOLVERINE", Icon: "U_I_BIG_WOLVERINE", Roams: true),
        Beetle = new("Beetle", "BEETLE", Home: "PK_V10_BEETLE", Icon: "U_I_BIG_BEETLE", Roams: true),
        Goblin = new("GreenGoblin", "GREEN GOBLIN", Symbiote: true, Home: "PK_S07_GG_VS_SPIDEY", Icon: "U_I_BIG_GREENGOBLIN", Roams: true),
        Electro = new("Electro", "ELECTRO", Home: "ELECTRO_SUIT_PACK", Icon: "U_I_BIG_ELEC_SUIT", Roams: true),
        Octopus = new("DoctorOctopus", "DOCTOR OCTOPUS", Home: "ELECTRO_SUIT_PACK", Roams: true),
        Boomerang = new("Boomerang", "BOOMERANG", Home: "CITY_BOOMERANG", Icon: "U_I_BIG_BOMMERANG", Roams: true),
        Shocker = new("Shocker", "SHOCKER", Home: "CITY_SHOCKER", Icon: "U_I_BIG_SHOCKER", Roams: true),
        Agent = new("ShieldAgent", "S.H.I.E.L.D. AGENT", Home: "HOT_PURSUIT_SABLE_PACK", Icon: "U_I_BIG_SHIELDAGENTS", Roams: true),
        Officer = new("PoliceOfficer", "NYPD OFFICER", Home: "CITY_THIN_COP", Icon: "U_I_BIG_COP", Roams: true),
        Gunner = new("MercGunner", "MERC: MACHINE GUN", Home: "PK_V03_THROW_DOWN", Icon: "U_I_BIG_SABLE_MERC", Roams: true), Shotgunner = new("MercShotgun", "MERC: SHOTGUN", Home: "PK_V03_THROW_DOWN", Icon: "U_I_BIG_SABLE_MERC", Roams: true),
        Grenadier = new("MercGrenadier", "MERC: GRENADES", Home: "PK_V03_THROW_DOWN", Icon: "U_I_BIG_SABLE_MERC", Roams: true), Rifleman = new("MercRifle", "MERC: ENERGY RIFLE", Home: "CH_VWR_GMU_SABLE_MERC", Icon: "U_I_BIG_SABLE_MERC", Roams: true),
        MeiThug = new("MeiHuaThug", "MEI HUA BANG THUG", Home: "CITY_FTB_GANG", Icon: "U_I_BIG_FTB_BASE", Roams: true), MeiLieutenant = new("MeiHuaLieutenant", "MEI HUA BANG LIEUTENANT", Home: "CITY_FTB_GANG", Icon: "U_I_BIG_FTB_LT", Roams: true),
        MeiBoss = new("MeiHuaBoss", "MEI HUA BANG BOSS", Home: "CITY_FTB_GANG", Icon: "U_I_BIG_FTB_BOSS", Roams: true),
        RollerThug = new("HighRollerThug", "HIGH ROLLERS THUG", Home: "CITY_SRK_GANG", Icon: "U_I_BIG_RICH_BASE", Roams: true), RollerLieutenant = new("HighRollerLieutenant", "HIGH ROLLERS LIEUTENANT", Home: "CITY_SRK_GANG", Icon: "U_I_BIG_RICH_LT", Roams: true),
        RollerBoss = new("HighRollerBoss", "HIGH ROLLERS BOSS", Home: "CITY_SRK_GANG", Icon: "U_I_BIG_RICH_BOSS", Roams: true);
    internal static readonly HeroRole[] Mercs = [Gunner, Shotgunner, Grenadier, Rifleman];
    internal static readonly HeroRole[] MeiHua = [MeiThug, MeiLieutenant, MeiBoss], Rollers = [RollerThug, RollerLieutenant, RollerBoss];
    internal static readonly HeroRole[] All = [Spider, Venom, Gwen, Miles, Girl, Sable, Torch, Carnage, Rhino, Wolverine, Beetle, Goblin, Electro, Octopus, Boomerang, Shocker, Agent, Officer, .. Mercs, .. MeiHua, .. Rollers];

    internal string Scene => $"res://src/Player/{Name}.tscn";
    internal string Pack => Home.Length > 0 ? Home : Symbiote ? "VENOM" : "ULTIMATE_SPIDERMAN";
    internal bool Guest => Figure.Length > 0;
    internal bool Massive => this == Rhino || this == Goblin;
    internal bool Stalked => this == Beetle || this == Electro || this == Boomerang || this == Shocker || this == Agent || this == Torch || this == Octopus || Hired || Ganged;
    internal bool Hired => Array.IndexOf(Mercs, this) >= 0;
    internal bool Rolls => Array.IndexOf(Rollers, this) >= 0;
    internal bool Ganged => Rolls || Array.IndexOf(MeiHua, this) >= 0;
    internal bool Joins => Guest;
    internal bool Changes => this == Officer || this == Electro || this == Octopus || this == MeiThug || this == MeiLieutenant || this == RollerThug || this == RollerLieutenant;
    internal HeroCostume[] Suits => this == Officer ? HeroCostume.Officer : this == Electro ? HeroCostume.Electro : this == Octopus ? HeroCostume.Octopus : this == MeiThug ? HeroCostume.MeiThug : this == MeiLieutenant ? HeroCostume.MeiLieutenant : this == RollerThug ? HeroCostume.RollerThug : this == RollerLieutenant ? HeroCostume.RollerLieutenant : this == Carnage || Massive ? [HeroCostume.Default(true)] : Symbiote ? HeroCostume.Venom : this == Spider ? HeroCostume.Spider : this == Gwen ? HeroCostume.Gwen : this == Miles ? HeroCostume.Miles : this == Girl ? HeroCostume.Girl : [HeroCostume.Default(false)];
    internal bool Available(GameAssets assets) => Guest ? ResourceLoader.Exists(Figure) : this == Octopus && !OctopusData.Ready ? false : assets.TryGet($"game://packs/pc/{Pack}.PCPACK", out _);

    internal static HeroRole? Named(string name)
    {
        foreach (var role in All)
            if (role.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || role.Title.Equals(name, StringComparison.OrdinalIgnoreCase)) return role;
        return null;
    }

    internal static HeroRole Of(SpiderMan hero) => hero is Player.Sable ? Sable : hero is Player.Wolverine ? Wolverine : hero is Player.Beetle ? Beetle : hero is Player.Electro ? Electro : hero is Player.Octopus ? Octopus : hero is Player.Boomerang ? Boomerang : hero is Player.Shocker ? Shocker : hero is Player.Officer ? Officer : hero is ShieldAgent ? Agent : hero is HumanTorch ? Torch : hero is Player.Carnage ? Carnage : hero is Player.Goblin ? Goblin : hero is Player.Rhino ? Rhino : hero is Player.Venom ? Venom : hero.NamedRole;
}
