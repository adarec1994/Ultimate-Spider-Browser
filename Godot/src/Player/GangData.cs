using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static SpiderBrowser.Player.GunnerData;

namespace SpiderBrowser.Player;

internal enum GangPost { Thug, Lieutenant, Boss }

internal static class GangData
{
    internal const string Hurls = "Gang_Hurl", Slams = "Gang_Slam", Dashes = "Gang_Dash", FlipsBack = "Gang_Flip_Back", FlipsOver = "Gang_Flip_Over";
    internal const string Blow1 = "Gang_Blow_1", Blow2 = "Gang_Blow_2", Blow3 = "Gang_Blow_3", Finish = "Gang_Finish", Kick1 = "Gang_Kick_1", Kick2 = "Gang_Kick_2", FlashKick = "Gang_Flash_Kick", Sweeps = "Gang_Sweep",
        Lunges = "Gang_Lunge", LeapKick = "Gang_Leap_Kick", DropKick = "Gang_Drop_Kick", Tosses = "Gang_Toss";

    internal sealed record Hand(string Model, string Entity, string Idle, (string Owner, string Weapon) Shot, string Shoots, (string Owner, string Weapon)[] Melee, float Life, float Runs, float Walks, (float Run, float Walk, float Strafe) Strides);

    internal static readonly Hand[] Hands =
    [
        new("GANG_FTB_BASE", "GANG_FTB_BASE", "gftbb_idl", ("Gang_FTB_base_gunner", "fou_hatchet"), "", [("GANG_FTB_BASE", "fou_tonfa")], 120f, 7.8f, 2.3f, (7.1f, 1.31f, 1.1f)),
        new("Gang_FTB_LT", "Gang_FTB_Lt_gunner", "gbs_idlnm", ("Gang_FTB_Lt_gunner", "fou_SMG"), "gbs_aimedgunshoot", [("Gang_FTB_LT", "fou_mace")], 190f, 6.4f, 2f, (5.4f, 1.32f, 2.5f)),
        new("Gang_FTB_boss", "Gang_FTB_boss", "gftboss_idlnm", ("Gang_FTB_boss", "fou_grenade"), "", [("Gang_FTB_boss", "fou_sword")], 140f, 8.6f, 2.4f, (5.4f, 1.85f, 3.2f))
    ];

    internal static readonly Piece[] Kicks =
    [
        new(Kick1, Kick1, School.Acrobat, "ss_kick1", 0.08f, Lands: 0.25f, Limb: RightFoot, Beats: [0.4f, 0.47f, 0.55f]), new(Kick2, Kick2, School.Acrobat, "ss_kcksider", 0.47f, 1.4f, 1.1f, Lands: 0.23f, Limb: RightFoot, Beats: [0.4f, 0.5f, 0.6f]),
        new(Tosses, Tosses, School.Acrobat, "ss_defkckthrow", Lands: 0.33f, Limb: RightFoot, Beats: [1.05f, 1.15f])
    ];

    private static readonly Piece[] Leaps =
    [
        new(FlashKick, FlashKick, School.Acrobat, "ss_bckflipkck", 0.5f, 1.9f, 1.15f, Lands: 0.24f, Limb: RightFoot, Beats: [0.85f, 0.95f, 1.05f], Reach: 0.5f), new(LeapKick, LeapKick, School.Acrobat, "ss_knockbkkickleap", 0.05f, Lands: 0.38f, Limb: RightFoot, Beats: [0.65f, 0.8f], Reach: 0.4f),
        new(DropKick, DropKick, School.Acrobat, "ss_jmpflipkck", 0f, Lands: 0.2f, Limb: RightFoot, Beats: [0.6f, 0.8f], High: ClipHeight.Rule.Keeps),
        new(FlipsBack, FlipsBack, School.Acrobat, "ss_jmpflipb", 0.15f, 1.3f, 1.2f, Beats: [0.75f, 0.85f, 0.95f]), new(FlipsOver, FlipsOver, School.Acrobat, "ss_jmpflipftwist", 0.15f, 1.35f, 1.2f, Beats: [0.8f, 0.9f, 1f], Reach: 0.95f)
    ];

    private static readonly Piece[] Tonfas =
    [
        new(Blow1, Blow1, School.Own, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.25f, Lands: 0.2f, Limb: RightHand, Beats: [0.32f, 0.39f, 0.46f]), new(Blow2, Blow2, School.Own, "gftbb_tonfuattack2", 0.4f, 1.35f, 1.2f, Lands: 0.22f, Limb: RightHand, Beats: [0.34f, 0.41f, 0.49f]),
        new(Blow3, Blow3, School.Own, "gftbl_sweep", 0.55f, 1.6f, 1.35f, Lands: 0.28f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f, 0.55f]), new(Finish, Finish, School.Own, "gftboss_spinchop", 0.38f, End, 1.2f, Lands: 0.35f, Limb: RightHand, Beats: [0.58f, 0.68f, 0.78f]),
        new(Sweeps, Sweeps, School.Own, "gftbl_sweep", 0.55f, 1.75f, 1.2f, Lands: 0.32f, Limb: RightHand, Beats: [0.58f, 0.68f, 0.78f]), new(Lunges, Lunges, School.Own, "gftbl_stab", 0.25f, 1.35f, 1.15f, Lands: 0.35f, Limb: RightHand, Beats: [0.58f, 0.68f]),
        new(Hurls, Foot, School.Own, "gftbb_hatchetthrow", 0.3f, 1.1f, 1.2f), .. Kicks, .. Leaps
    ];

    private static readonly Piece[] Maces =
    [
        new(Blow1, Blow1, School.Own, "gftbl_sweep", 0.55f, 1.75f, 1.1f, Lands: 0.35f, Limb: RightHand, Beats: [0.48f, 0.56f, 0.64f]), new(Blow2, Blow2, School.Own, "gftbl_stab", 0.25f, 1.35f, 1.05f, Lands: 0.38f, Limb: RightHand, Beats: [0.5f, 0.58f, 0.66f]),
        new(Blow3, Blow3, School.Own, "gbs_gunsweep1", 0.2f, 1.2f, 1.1f, Lands: 0.44f, Limb: RightHand, Beats: [0.58f, 0.66f, 0.74f]), new(Finish, Finish, School.Own, "gftboss_spinchop", 0.38f, End, 1f, Lands: 0.43f, Limb: RightHand, Beats: [0.72f, 0.84f, 0.96f]),
        new(Lunges, Lunges, School.Own, "gftbl_stab", 0.25f, 1.35f, 1.05f, Lands: 0.38f, Limb: RightHand, Beats: [0.62f, 0.72f]), new(Slams, Foot, School.Own, "gftboss_spinchop", 0.3f, End, 1f), .. Kicks
    ];

    private static readonly Piece[] Swords =
    [
        new(Blow1, Blow1, School.Own, "gftboss_punrstab", 0.5f, 1.35f, 1.3f, Lands: 0.24f, Limb: RightHand, Beats: [0.32f, 0.39f, 0.46f]), new(Blow2, Blow2, School.Own, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.3f, Lands: 0.2f, Limb: RightHand, Beats: [0.31f, 0.38f, 0.45f]),
        new(Blow3, Blow3, School.Own, "gftbl_sweep", 0.6f, 1.6f, 1.45f, Lands: 0.24f, Limb: RightHand, Beats: [0.32f, 0.39f, 0.46f]), new(Finish, Finish, School.Own, "gftboss_spinchop", 0.38f, End, 1.3f, Lands: 0.33f, Limb: RightHand, Beats: [0.52f, 0.62f, 0.72f]),
        new(Sweeps, Sweeps, School.Own, "gftbl_sweep", 0.55f, 1.75f, 1.3f, Lands: 0.3f, Limb: RightHand, Beats: [0.54f, 0.64f, 0.74f]), new(Lunges, Lunges, School.Own, "gftboss_punrstab", 0.4f, End, 1.2f, Lands: 0.31f, Limb: RightHand, Beats: [0.52f, 0.62f, 0.72f]),
        new(Hurls, Foot, School.Own, "gftboss_throw", 0.27f, 0.95f, 1.1f), new(Dashes, Foot, School.Own, "gftboss_punrstab", 0.84f, 0.96f), .. Kicks, .. Leaps
    ];

    private static Strike[] Nimble(float harm)
    {
        string[] ends = [Finish, FlashKick, Sweeps, Lunges, LeapKick, DropKick, Tosses], dodged = [RollsLeft, RollsRight, FlipsBack, FlipsOver], links = [Blow1, Blow2, Blow3, Kick1, Kick2], fresh = [.. Still, .. ends, .. dodged];
        return
        [
            new(Blow1, Punch, fresh, 0f, Near, 6f * harm, "Wounded_Left", 1.15f), new(Blow2, Punch, [Blow1], 0f, Near, 6f * harm, "Wounded_Right", 1.15f), new(Blow3, Punch, [Blow2], 0f, Near, 7f * harm, "Wounded_Big_Left", 1.15f),
            new(Finish, Punch, [Blow3], 0f, Near, 12f * harm, "Knock_Down_Blow", 1.2f, 0.9f, Style.Heavy, Away: 7f, Up: 4f),
            new(Kick1, Kick, fresh, 0f, Near + 0.6f, 6f * harm, "Wounded_Big_Right", 1.25f), new(Kick2, Kick, [Kick1], 0f, Near + 0.6f, 7f * harm, "Wounded_Big_Left", 1.3f), new(FlashKick, Kick, [Kick2, Blow1, Blow2, Blow3], 0f, Near + 0.6f, 12f * harm, "Blast_Up", 1.1f, 0.6f, Style.Heavy, Away: 2f, Up: 9f),
            new(Sweeps, Punch, [Kick1, Kick2], 0f, Near + 0.6f, 11f * harm, "Knock_Down_Blow", 1.3f, 1f, Style.Heavy, Away: 7f, Up: 3f),
            new(Lunges, Punch, fresh, Near, Far, 9f * harm, "Knock_Down_Blow", 1.3f, 0.6f, Style.Heavy, Away: 6f, Up: 3f), new(LeapKick, Kick, fresh, Near + 0.6f, Far + 1f, 9f * harm, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Away: 9f, Up: 3.5f),
            new(DropKick, Punch, [Aloft], 0f, 14f, 9f * harm, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Approach.Leap), new(DropKick, Kick, [Aloft], 0f, 14f, 9f * harm, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Approach.Leap),
            new(Tosses, Grab, [.. fresh, .. links], 0f, Near, 10f * harm, "Knock_Down_Blow", 0.85f, 0.5f, Style.Heavy, Away: -5.5f, Up: 6f),
            new(Finish, Punch, [Parry], 0f, 5f, 14f * harm, "Knock_Down_Blow", 1.2f, 0.9f, Style.Heavy, Away: 8f, Up: 4f), new(FlashKick, Kick, [Parry], 0f, 5f, 14f * harm, "Blast_Up", 1.1f, 0.7f, Style.Heavy, Away: 2f, Up: 10f)
        ];
    }

    internal static Strike[] Heavy(float harm = 1f)
    {
        string[] ends = [Finish, Kick2, Lunges, Tosses], dodged = [RollsLeft, RollsRight], links = [Blow1, Blow2, Blow3, Kick1], fresh = [.. Still, .. ends, .. dodged];
        return
        [
            new(Blow1, Punch, fresh, 0f, Near, 10f * harm, "Wounded_Big_Left", 1.25f, 0.7f), new(Blow2, Punch, [Blow1], 0f, Near, 11f * harm, "Wounded_Big_Right", 1.3f, 0.7f), new(Blow3, Punch, [Blow2], 0f, Near, 12f * harm, "Wounded_Big_Left", 1.25f, 0.8f),
            new(Finish, Punch, [Blow3], 0f, Near, 20f * harm, "Knock_Down_Blow", 1.3f, 1.1f, Style.Heavy, Away: 10f, Up: 5f),
            new(Kick1, Kick, fresh, 0f, Near + 0.6f, 9f * harm, "Wounded_Big_Right", 1.3f, 0.6f), new(Kick2, Kick, [Kick1], 0f, Near + 0.6f, 13f * harm, "Knock_Down_Blow", 1.35f, 0.7f, Style.Heavy, Away: 9f, Up: 4f),
            new(Finish, Kick, [Blow1, Blow2, Blow3], 0f, Near, 18f * harm, "Knock_Down_Blow", 1.3f, 1.1f, Style.Heavy, Away: 10f, Up: 5f), new(Finish, Punch, [Kick1], 0f, Near + 0.6f, 18f * harm, "Knock_Down_Blow", 1.3f, 1.1f, Style.Heavy, Away: 10f, Up: 5f),
            new(Lunges, Punch, fresh, Near, Far, 14f * harm, "Knock_Down_Blow", 1.35f, 0.8f, Style.Heavy, Away: 9f, Up: 4f), new(Lunges, Kick, fresh, Near + 0.6f, Far, 14f * harm, "Knock_Down_Blow", 1.35f, 0.8f, Style.Heavy, Away: 9f, Up: 4f),
            new(Tosses, Grab, [.. fresh, .. links], 0f, Near, 14f * harm, "Knock_Down_Blow", 0.95f, 0.6f, Style.Heavy, Away: -7f, Up: 7f), new(Finish, Punch, [Parry], 0f, 5f, 22f * harm, "Knock_Down_Blow", 1.3f, 1.1f, Style.Heavy, Away: 11f, Up: 5f)
        ];
    }

    private static readonly (string, uint)[] Flips = [(RollsLeft, ToLeft), (RollsRight, ToRight), (FlipsBack, Backward), (FlipsOver, Ahead)];
    private static readonly Fight[] Fights = [new(Tonfas, Nimble(1f), Flips), new(Maces, Heavy(), [(RollsLeft, ToLeft), (RollsRight, ToRight)]), new(Swords, Nimble(1.2f), Flips)];

    private static readonly Own[][] Clips =
    [
        [
            new("idle", "gftbb_idl", true, 0x80), new("Walk", "gftbb_walk", true), new("RUN", "gftbb_run", true), new("Fidget1", "gss_boast1"), new("Fidget2", "gss_letsfight1"), new("Fidget3", "gftbb_heycomehere"), .. Sidesteps("gftbb", "gftbb_walk"),
            new("fall_subdued", "gss_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gftbb_lieground", true, Kind: "lie_subdued")
        ],
        [
            new("idle", "gbs_idlnm", true, 0x80), new("Walk", "gbs_walk", true), new("RUN", "gbs_run", true), new("Fidget1", "gbs_letsfight1"), new("Fidget2", "gbs_heycomehere"), .. Sidesteps("gbs", "gbs_walk"),
            new("fall_subdued", "gbs_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gbs_lieground", true, Kind: "lie_subdued")
        ],
        [
            new("idle", "gftboss_idlnm", true, 0x80), new("Walk", "gftboss_walk", true), new("RUN", "gftboss_run", true), new("Fidget1", "gftboss_idl"), new("Fidget2", "gftboss_letsfight1"), new("Fidget3", "gftboss_charge"), .. Sidesteps("gftboss", "gftboss_walk").Select(Swapped),
            new("fall_subdued", "gftboss_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gftboss_lieground", true, Kind: "lie_subdued")
        ]
    ];

    private static Own Swapped(Own step) => step.Clip == "gftboss_strafelt" ? step with { Clip = "gftboss_strafert" } : step.Clip == "gftboss_strafert" ? step with { Clip = "gftboss_strafelt" } : step;

    private static readonly (string, float)[][] Idles = [[("Fidget1", 0.05f), ("Fidget2", 0.05f), ("Fidget3", 0.05f), ("idle", 0.85f)], [("Fidget1", 0.07f), ("Fidget2", 0.05f), ("idle", 0.88f)], [("Fidget1", 0.08f), ("Fidget2", 0.05f), ("Fidget3", 0.03f), ("idle", 0.84f)]];

    internal static int Post(HeroRole role) => Math.Max(0, Array.IndexOf(HeroRole.MeiHua, role));
    internal static (string Model, string Clip) Stands(HeroRole role) => role.Rolls ? RollerData.Stands(role) : (Hands[Post(role)].Model, Hands[Post(role)].Idle);

    internal static Gangster Create(GameAssets assets, HeroRole role)
    {
        int post = Post(role);
        var hand = Hands[post];
        void Hears(SoundTable sounds) => Heard(assets, role, (GangPost)post, sounds);
        return GunnerData.Create<Gangster>(assets, new(role, hand.Entity, hand.Idle, post == 1 ? "gbs" : post == 2 ? "gss gftboss" : "gss gftbb", Clips[post], Idles[post], Hears) { Hardy = hand.Life, Look = hand.Model, Fight = Fights[post], Wears = (from, pack) => Dressed(from, pack, role.Suits[0]), Cut = role.Suits[0].Cut }, body => body.Post = (GangPost)post);
    }

    internal static Outfit? Dressed(GameAssets assets, GameEntry pack, HeroCostume? suit)
    {
        if (suit is not { Wears.Length: > 0 }) return null;
        foreach (var entity in pack.Children.Where(e => e.Type == 4 && e.Size > 15000))
            if (Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames)?.Outfits.FirstOrDefault(o => o.Name.Equals(suit.Wears, StringComparison.OrdinalIgnoreCase)) is { } found) return found;
        return null;
    }

    internal static List<BoneAttachment3D> Carry(GameAssets assets, GameEntry pack, GangPost post, Skeleton3D rig)
    {
        var held = new List<BoneAttachment3D>();
        foreach (var (owner, weapon) in Hands[(int)post].Melee)
        {
            if (MoveSet.Named(assets, pack, 56, owner) is not { } table) continue;
            foreach (var arm in Combat.Arm.Read(pack, table.ReadBytes(1 << 20), assets.Mount.HashNames).Where(a => a.Name.Equals(weapon, StringComparison.OrdinalIgnoreCase)))
                if (Gunner.Hang(assets, rig, "Melee" + held.Count, arm) is { } one)
                {
                    one.Visible = true;
                    held.Add(one);
                }
        }
        return held;
    }

    internal static void Arm(GameAssets assets, GameEntry pack, HeroRole role, Skeleton3D rig)
    {
        if (role.Rolls) RollerData.Arm(assets, pack, role, rig);
        else Carry(assets, pack, (GangPost)Post(role), rig);
    }

    private static void Heard(GameAssets assets, HeroRole role, GangPost post, SoundTable sounds)
    {
        if (!assets.TryGet($"game://packs/pc/{role.Pack}.PCPACK", out var pack)) return;
        if (post != GangPost.Lieutenant && pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(Hands[(int)post].Shot.Weapon)) is { } item) sounds.Read(item.ReadBytes(1 << 20));
        if (post == GangPost.Lieutenant && assets.TryGet($"game://packs/pc/{HeroRole.Rhino.Pack}.PCPACK", out var rhino))
            foreach (var entity in rhino.Children.Where(e => e.Type == 4 && e.Hash == GameAssets.Hash(RhinoData.Name))) sounds.Take(entity.ReadBytes(16 << 20), "rhi_groundslam");
        if (post == GangPost.Boss)
        {
            foreach (string group in new[] { "exert_pain", "exert_hit", "pain", "biped_physics_start", "ko" }) sounds.Add(group, "SIL_Pain_2", "SIL_Pain_3", "SIL_Pain_5");
            foreach (string group in new[] { "boast", "rush_attack" }) sounds.Add(group);
        }
        sounds.Preload(["THROW", "EXPLODE", "BOUNCE", "rhi_groundslam"]);
    }
}
