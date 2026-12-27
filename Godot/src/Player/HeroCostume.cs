using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed record HeroCostume(int Label, string Pack, string Icon)
{
    private static readonly Color Charcoal = new("1d1d22");

    internal static readonly HeroCostume[] Spider =
    [
        new(366, "ARACHNO_MAN_COSTUME", "U_I_BIG_ARACHNOMAN"),
        new(367, "PETER_PARKER_COSTUME", "U_I_BIG_PETERPARKER"),
        new(368, "PETER_HOODED_COSTUME", "U_I_BIG_PPHOODIE"),
        new(369, "ULTIMATE_SPIDERMAN", "U_I_BIG_SPIDEY"),
        new(370, "USM_BLACKSUIT_COSTUME", "U_I_BIG_SPIDEYBLACK") { Webs = Charcoal },
        new(371, "USM_WRESTLING_COSTUME", "U_I_BIG_SPIDEYWRES2")
    ];
    internal static readonly HeroCostume[] Venom =
    [
        new(363, "VENOM", "U_I_BIG_VENOM"),
        new(0, "VENOM_SPIDER", "FX_TRICKSPIDER")
    ];
    internal static readonly HeroCostume[] Gwen =
    [
        new(0, "SPIDER_GWEN", "") { Figure = "res://characters/spider_gwen/original.res", Title = "SPIDER-GWEN" },
        new(0, "INTO_THE_SPIDER_GWEN", "") { Figure = "res://characters/spider_gwen/spider_gwen.res", Title = "INTO THE SPIDERVERSE" },
        new(0, "GWEN_STACY", "") { Figure = "res://characters/spider_gwen/gwen_stacy.res", Title = "GWEN STACY" },
        new(0, "GWENOM", "") { Figure = "res://characters/spider_gwen/gwenom.res", Title = "GWENOM", Webs = Charcoal }
    ];
    internal static readonly HeroCostume[] Miles =
    [
        new(0, "MILES_MORALES", "") { Figure = "res://characters/miles_morales/miles_morales.res", Title = "MILES MORALES" }
    ];

    internal static readonly HeroCostume[] Agent =
    [
        new(0, "AGENT_VENOM", "") { Figure = "res://characters/agent_venom/agent_venom.res", Title = "AGENT VENOM" }
    ];

    internal string Figure { get; init; } = "";
    internal string Title { get; init; } = "";
    internal Color Webs { get; init; } = Colors.White;

    internal static HeroCostume Default(bool venom) => venom ? Venom[0] : Spider[3];

    private GameEntry? Model(GameAssets assets)
    {
        if (!assets.TryGet($"game://packs/pc/{Pack}.PCPACK", out var pack)) return null;
        uint hash = GameAssets.Hash(Pack.Replace("_COSTUME", ""));
        return pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == hash);
    }

    internal bool Available(GameAssets assets) => Figure.Length > 0 ? ResourceLoader.Exists(Figure) : Model(assets) != null;

    internal void Dress(GameAssets assets, Skeleton3D live)
    {
        if (live.GetParent()?.GetParent() is SpiderMan hero) hero.GetNodeOrNull<WebStrand>("Web")?.Paint(Webs);
        if (Figure.Length > 0)
        {
            GuestFigure.Dress(assets, live, Figure, Pack);
            return;
        }
        var model = Model(assets) ?? throw new InvalidDataException($"Missing {Pack} model.");
        var pcm = new PcmReader(model, assets);
        if (pcm.BindPoses.Length == 0) throw new InvalidDataException("Costume has no skin.");
        var mesh = pcm.ReadMesh();
        var source = CharacterRig.Create(assets, model, pcm.BindPoses, out _, out _,
            assets.Find(model, 4, GameAssets.Hash(Pack)));
        try
        {
            var skin = new Skin();
            for (int i = 0; i < source.GetBoneCount(); i++)
            {
                int from = i, to = -1;
                while (from >= 0)
                {
                    to = live.FindBone(source.GetBoneName(from));
                    if (to >= 0) break;
                    from = source.GetBoneParent(from);
                }
                if (to < 0)
                    throw new InvalidDataException($"Unmapped {Pack} bone {source.GetBoneName(i)}.");
                skin.AddBind(to, source.GetBoneGlobalRest(from).AffineInverse());
            }
            var geometry = live.GetNode<MeshInstance3D>("Geometry");
            geometry.Mesh = mesh;
            geometry.Skin = skin;
        }
        finally { source.Free(); }
    }
}
