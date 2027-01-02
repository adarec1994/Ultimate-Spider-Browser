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
        new(371, "USM_WRESTLING_COSTUME", "U_I_BIG_SPIDEYWRES2"),
        new(0, "SPIDER_MAN_UNMASKED", "") { Title = "UNMASKED", Home = "ULTIMATE_SPIDERMAN", Body = "ULTIMATE_SPIDERMAN", Head = "PETER_PARKER_COSTUME", Bust = "res://characters/peter_parker/unmasked.res" },
        new(0, "SPIDER_MAN_JACKET", "") { Title = "JACKET", Home = "ULTIMATE_SPIDERMAN", Body = "ULTIMATE_SPIDERMAN", Head = "PETER_PARKER_COSTUME", Mixes = Mix.Jacket, Bust = "res://characters/peter_parker/jacket.res" },
        new(0, "PETER_PARKER_MASKED", "") { Title = "MASKED PETER", Home = "ULTIMATE_SPIDERMAN", Body = "ULTIMATE_SPIDERMAN", Head = "PETER_PARKER_COSTUME", Mixes = Mix.Masked, Bust = "res://characters/peter_parker/masked.res" }
    ];
    internal static readonly HeroCostume[] Venom =
    [
        new(363, "VENOM", "U_I_BIG_VENOM"),
        new(0, "VENOM_SPIDER", "FX_TRICKSPIDER"),
        new(0, "VENOM_EDDIE", "U_I_BIG_EDDIEBROCK") { Title = "EDDIE BROCK", Home = "PK_S13_ENDING_IGC", Maw = true }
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
    internal static readonly HeroCostume[] Girl =
    [
        new(0, "SPIDER_GIRL", "") { Figure = "res://characters/spider_girl/spider_girl.res", Title = "SPIDER-GIRL" },
        new(0, "SPIDER_GIRL_2099", "") { Figure = "res://characters/spider_girl/spider_girl_2099.res", Title = "SPIDER-GIRL 2099" }
    ];

    internal static readonly HeroCostume[] Electro =
    [
        new(0, "ELECTRO_SUIT", "U_I_BIG_ELEC_SUIT") { Title = "ELECTRO", Stands = new("ELECTRO_SUIT_PACK", "ELECTRO_SUIT", "elcst_idl") },
        new(0, "ELECTRO_CLASSIC", "") { Figure = ClassicData.Figure, Title = "CLASSIC" }
    ];

    internal static readonly HeroCostume[] Octopus = [new(0, "DOCTOR_OCTOPUS", "") { Figure = OctopusData.Figure, Title = "DOCTOR OCTOPUS" }];

    internal static readonly HeroCostume[] Officer =
    [
        new(0, "GMU_COP_THIN", "U_I_BIG_COP") { Title = "THIN", Stands = new("CITY_THIN_COP", "GMU_COP_THIN", "gmu_ctidl") },
        new(0, "GMU_COP_FAT", "U_I_BIG_COP") { Title = "FAT", Stands = new("CITY_FAT_COP", "GMU_COP_FAT", "gmu_cfidl") }
    ];

    private static HeroCostume Gang(string model, string clip, string icon, string title, string wears, int cut, string pack = "CITY_FTB_GANG") => new(0, wears, icon) { Title = title, Stands = new(pack, model, clip), Wears = wears, Cut = cut };

    internal static readonly HeroCostume[] MeiThug = [Gang("GANG_FTB_BASE", "gftbb_idl", "U_I_BIG_FTB_BASE", "TATTOOS", "gftbb_bhp", 2), Gang("GANG_FTB_BASE", "gftbb_idl", "U_I_BIG_FTB_BASE", "VEST", "gftbb_jlshh", 1), Gang("GANG_FTB_BASE", "gftbb_idl", "U_I_BIG_FTB_BASE", "SHIRT", "gftbb_s", 0)];
    internal static readonly HeroCostume[] MeiLieutenant = [Gang("Gang_FTB_LT", "gbs_idlnm", "U_I_BIG_FTB_LT", "DRAGON", "gftbl_bhplf", 0), Gang("Gang_FTB_LT", "gbs_idlnm", "U_I_BIG_FTB_LT", "VEST", "gftbl_vhplf", 2), Gang("Gang_FTB_LT", "gbs_idlnm", "U_I_BIG_FTB_LT", "JACKET", "gftbl_jhhlc", 0)];

    internal static readonly HeroCostume[] RollerThug = [Rolls("GANG_SRK_BASE", "gss_idlnm", "U_I_BIG_RICH_BASE", "BLAZER", "grb_cst", 0), Rolls("GANG_SRK_BASE", "gss_idlnm", "U_I_BIG_RICH_BASE", "SHIRT", "grb_j", 2), Rolls("GANG_SRK_BASE", "gss_idlnm", "U_I_BIG_RICH_BASE", "SHADES", "grb_csdhbag", 1)];
    internal static readonly HeroCostume[] RollerLieutenant = [Rolls("Gang_SRK_LT", "gsb_idlnm", "U_I_BIG_RICH_LT", "VEST", "grl_j", 0), Rolls("Gang_SRK_LT", "gsb_idlnm", "U_I_BIG_RICH_LT", "SHADES", "grl_jag", 2), Rolls("Gang_SRK_LT", "gsb_idlnm", "U_I_BIG_RICH_LT", "JACKET", "grl_jaj", 1)];
    private static HeroCostume Rolls(string model, string clip, string icon, string title, string wears, int cut) => Gang(model, clip, icon, title, wears, cut, "CITY_SRK_GANG");

    internal sealed record Likeness(string Pack, string Model, string Clip);
    internal Likeness? Stands { get; init; }
    internal string Wears { get; init; } = "";
    internal int Cut { get; init; }
    internal string Figure { get; init; } = "";
    internal string Title { get; init; } = "";
    private const float Slack = 0.01f;
    private const string Trunk = "spine2";
    private bool Maw { get; init; }
    private string Home { get; init; } = "";
    private string Body { get; init; } = "";
    private string Head { get; init; } = "";
    private enum Mix { Face, Jacket, Masked }
    private Mix Mixes { get; init; }
    internal string Bust { get; init; } = "";
    internal bool Added => Home.Length > 0 || Stands != null;
    internal Color Webs { get; init; } = Colors.White;

    internal static HeroCostume Default(bool venom) => venom ? Venom[0] : Spider[3];

    private static GameEntry? Model(GameAssets assets, string home, string name)
    {
        if (!assets.TryGet($"game://packs/pc/{home}.PCPACK", out var pack)) return null;
        uint hash = GameAssets.Hash(name);
        return pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == hash);
    }

    private static string Bare(string pack) => pack.Replace("_COSTUME", "");
    private GameEntry? Model(GameAssets assets) => Model(assets, Home.Length > 0 ? Home : Pack, Body.Length > 0 ? Body : Bare(Pack));

    internal bool Available(GameAssets assets) => Stands is { } own ? assets.TryGet($"game://packs/pc/{own.Pack}.PCPACK", out _) : Figure.Length > 0 ? ResourceLoader.Exists(Figure) : Model(assets) != null && (Head.Length == 0 || Model(assets, Head, Bare(Head)) != null);

    internal void Dress(GameAssets assets, Skeleton3D live)
    {
        if (live.GetParent()?.GetParent() is SpiderMan hero) hero.GetNodeOrNull<WebStrand>("Web")?.Paint(Webs);
        if (Figure.Length > 0)
        {
            GuestFigure.Dress(assets, live, Figure, Pack);
            return;
        }
        var skin = new Skin();
        var mesh = Fit(assets, live, Model(assets), Body.Length > 0 ? Body : Pack, skin);
        if (Head.Length > 0)
        {
            int bones = skin.GetBindCount();
            var man = Fit(assets, live, Model(assets, Head, Bare(Head)), Head, skin);
            if (Mixes != Mix.Face)
            {
                mesh = Layered.Join(mesh, man, bones, [.. Enumerable.Range(0, skin.GetBindCount()).Select(i => live.GetBoneGlobalRest(skin.GetBindBone(i)) * skin.GetBindPose(i))], Mixes == Mix.Masked);
                Cover(live, mesh, skin);
                return;
            }
            var calm = Enumerable.Range(0, skin.GetBindCount()).ToArray();
            for (int i = 0; i < calm.Length; ++i)
            {
                int to = skin.GetBindBone(i), first = i < bones ? 0 : bones, last = i < bones ? bones : calm.Length;
                if (live.GetBoneName(to).ToString() is not ("head" or "neck_aux")) continue;
                for (int k = first; k < last; ++k) if (live.GetBoneName(skin.GetBindBone(k)) == "neck") calm[i] = k;
            }
            mesh = Unmasked.Join(mesh, man, bones, calm);
        }
        if (Maw && live.FindBone("head") is >= 0 and var head)
        {
            mesh = OpenMaw.Hold(mesh, skin.GetBindCount());
            skin.AddBind(head, live.GetBoneGlobalRest(head).AffineInverse());
        }
        if (live.GetNodeOrNull<SymbioteChain>("Tongue") is { } tongue) tongue.Layers = Maw ? 0u : 1u;
        Cover(live, mesh, skin);
    }

    private static void Cover(Skeleton3D live, ArrayMesh mesh, Skin skin)
    {
        var geometry = live.GetNode<MeshInstance3D>("Geometry");
        (geometry.Mesh, geometry.Skin) = (mesh, skin);
    }

    private static string Joint(string name)
    {
        if (!name.StartsWith("bip01 ", StringComparison.Ordinal)) return name;
        string part = name[6..];
        if (part == "neck1") return "neck_aux";
        if (part.Length < 3 || part[1] != ' ') return part;
        string side = part[..1], limb = part[2..];
        if (limb.StartsWith("finger", StringComparison.Ordinal)) return $"{side}_finger_{limb[6]}_{(limb.Length > 7 ? limb[7] : '0')}";
        return $"{side}_" + limb switch { "toe0" => "toe", "foretwist" => "fore_twist0", "foretwist1" => "fore_twist1", _ => limb };
    }

    private ArrayMesh Fit(GameAssets assets, Skeleton3D live, GameEntry? found, string pack, Skin skin)
    {
        var model = found ?? throw new InvalidDataException($"Missing {pack} model.");
        var pcm = new PcmReader(model, assets);
        if (pcm.BindPoses.Length == 0) throw new InvalidDataException("Costume has no skin.");
        var mesh = pcm.ReadMesh();
        var source = CharacterRig.Create(assets, model, pcm.BindPoses, out _, out _,
            assets.Find(model, 4, GameAssets.Hash(pack)));
        try
        {
            for (int i = 0; i < source.GetBoneCount(); i++)
            {
                int from = i, to = -1;
                while (from >= 0)
                {
                    string joint = source.GetBoneName(from);
                    if (Maw && joint.EndsWith("prophand", StringComparison.Ordinal))
                    {
                        from = source.GetBoneParent(from);
                        continue;
                    }
                    to = live.FindBone(joint);
                    if (to < 0) to = live.FindBone(Joint(joint));
                    if (to >= 0) break;
                    from = source.GetBoneParent(from);
                }
                if (to < 0)
                    throw new InvalidDataException($"Unmapped {pack} bone {source.GetBoneName(i)}.");
                if (source.GetBoneGlobalRest(i).Origin.DistanceTo(live.GetBoneGlobalRest(to).Origin) > Slack && live.FindBone(Trunk) is >= 0 and var trunk && Maw)
                    skin.AddBind(trunk, live.GetBoneGlobalRest(trunk).AffineInverse());
                else skin.AddBind(to, source.GetBoneGlobalRest(from).AffineInverse());
            }
        }
        finally { source.Free(); }
        return mesh;
    }
}
