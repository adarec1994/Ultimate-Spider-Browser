using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using static SpiderBrowser.Player.GangData;
using static SpiderBrowser.Player.GunnerData;

namespace SpiderBrowser.Player;

internal static class RollerData
{
    internal const string Zaps = "Roller_Zap";

    internal sealed record Brat(string Model, string Entity, string Idle, (string Owner, string Weapon) Shot, string Shoots, (string Owner, string Weapon) Shown, float Life, float Runs, float Walks);

    internal static readonly Brat[] Brats =
    [
        new("GANG_SRK_BASE", "Gang_SRK_base_gunner", "gss_idlnm", ("Gang_SRK_base_gunner", "rich_pistol"), "gss_aimedgunshoot", ("GANG_SRK_BASE", "rich_tazer"), 120f, 7.6f, 2.2f),
        new("Gang_SRK_LT", "Gang_SRK_LT", "gsb_idlnm", ("Gang_SRK_LT", "rich_fullauto"), "gsb_aimedgunshoot", ("Gang_SRK_LT", "rich_fullauto"), 160f, 7f, 2.1f),
        new("Gang_SRK_boss", "Gang_SRK_boss", "gbs_idlnm", ("Gang_SRK_boss", "rich_energyweapon"), "gbs_aimedshouldershoot", ("Gang_SRK_boss", "rich_energyweapon"), 180f, 6.6f, 2f)
    ];

    private static readonly Piece[] Tasers =
    [
        new(Blow1, Blow1, School.Own, "grb_guntazfire", 0f, 0.62f, 1.15f, Lands: 0.15f, Limb: RightHand, Beats: [0.3f, 0.38f, 0.46f]), new(Blow2, Blow2, School.Fists, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.2f, Lands: 0.21f, Limb: RightHand, Beats: [0.34f, 0.41f, 0.49f]),
        new(Blow3, Blow3, School.Own, "gss_gunsweep1", 0.45f, 1.25f, 1.25f, Lands: 0.3f, Limb: RightHand, Beats: [0.44f, 0.52f, 0.6f]), new(Finish, Finish, School.Boss, "gftboss_spinchop", 0.38f, End, 1.15f, Lands: 0.37f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]),
        new(Lunges, Lunges, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f, Lands: 0.36f, Limb: RightHand, Beats: [0.6f, 0.7f]), new(Zaps, Foot, School.Own, "grb_guntazfire"), .. Kicks
    ];

    private static Piece[] Butts(string swing, float speed) =>
    [
        new(Blow1, Blow1, School.Own, swing, 0.45f, 1.25f, 1.2f * speed, Lands: 0.31f / speed, Limb: RightHand, Beats: [0.46f, 0.54f, 0.62f]), new(Blow2, Blow2, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f * speed, Lands: 0.36f / speed, Limb: RightHand, Beats: [0.5f, 0.58f, 0.66f]),
        new(Blow3, Blow3, School.Blades, "gftbl_sweep", 0.55f, 1.75f, 1.15f * speed, Lands: 0.33f / speed, Limb: RightHand, Beats: [0.46f, 0.54f, 0.62f]), new(Finish, Finish, School.Boss, "gftboss_spinchop", 0.38f, End, 1.1f * speed, Lands: 0.39f / speed, Limb: RightHand, Beats: [0.66f, 0.76f, 0.88f]),
        new(Lunges, Lunges, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f * speed, Lands: 0.36f / speed, Limb: RightHand, Beats: [0.6f, 0.7f]), .. Kicks
    ];

    private static readonly (string, uint)[] Rolls = [(RollsLeft, ToLeft), (RollsRight, ToRight)];
    private static readonly Fight[] Fights = [new(Tasers, Heavy(0.65f), Rolls), new(Butts("gbs_gunattack1", 1f), Heavy(0.8f), Rolls), new(Butts("gss_gunsweep1", 0.95f), Heavy(), Rolls)];

    private static readonly Own[][] Clips =
    [
        [
            new("idle", "gss_idlnm", true, 0x80), new("Walk", "gss_walk", true), new("RUN", "gss_run", true), new("Fidget1", "gss_boast1"), new("Fidget2", "gss_letsfight1"), new("Fidget3", "gss_heycomehere"), .. Sidesteps("gss", "gss_walk"),
            new("fall_subdued", "gss_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gss_lieground", true, Kind: "lie_subdued")
        ],
        [
            new("idle", "gsb_idlnm", true, 0x80), new("Walk", "gbs_walk", true), new("RUN", "gbs_run", true), new("Fidget1", "gbs_letsfight1"), new("Fidget2", "gbs_heycomehere"), new("Fidget3", "gsb_idl"), .. Sidesteps("gbs", "gbs_walk"),
            new("fall_subdued", "gbs_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gbs_lieground", true, Kind: "lie_subdued")
        ],
        [
            new("idle", "gbs_idlnm", true, 0x80), new("Walk", "gbs_walk", true), new("RUN", "gbs_run", true), new("Fidget1", "gbs_letsfight1"), new("Fidget2", "gbs_charge"), new("Fidget3", "gbs_idl"), .. Sidesteps("gbs", "gbs_walk"),
            new("fall_subdued", "gbs_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gbs_lieground", true, Kind: "lie_subdued")
        ]
    ];

    private static readonly (string, float)[] Idles = [("Fidget1", 0.05f), ("Fidget2", 0.05f), ("Fidget3", 0.06f), ("idle", 0.84f)];

    private static int Post(HeroRole role) => Math.Max(0, Array.IndexOf(HeroRole.Rollers, role));
    internal static (string Model, string Clip) Stands(HeroRole role) => (Brats[Post(role)].Model, Brats[Post(role)].Idle);

    internal static HighRoller Create(GameAssets assets, HeroRole role)
    {
        int post = Post(role);
        var brat = Brats[post];
        return GunnerData.Create<HighRoller>(assets, new(role, brat.Entity, brat.Idle, post switch { 0 => "gss", 1 => "gbs gsb", _ => "gbs" }, Clips[post], Idles, Heard) { Hardy = brat.Life, Look = brat.Model, Fight = Fights[post], Wears = (from, pack) => Dressed(from, pack, role.Suits[0]), Cut = role.Suits[0].Cut }, body => body.Post = (GangPost)post);
    }

    internal static void Arm(GameAssets assets, GameEntry pack, HeroRole role, Skeleton3D rig)
    {
        var (owner, weapon) = Brats[Post(role)].Shown;
        if (Gunner.Fetch(assets, pack, owner, weapon) is { } arm && Gunner.Hang(assets, rig, "Gun", arm) is { } held) held.Visible = true;
    }

    private static void Heard(SoundTable sounds)
    {
        sounds.Add("roller_launch", "GUN_MERC_GRENLNCH_SHOT_1");
        sounds.Add("roller_bounce", "GUN_MERC_GRENLNCH_BNCE_1");
        sounds.Add("roller_boom", "GUN_MERC_GRENLNCH_EXPLO_1");
        sounds.Preload(["roller_launch", "roller_bounce", "roller_boom"]);
    }
}
