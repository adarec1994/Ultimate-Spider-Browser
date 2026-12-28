using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System.Collections.Generic;
using System.Linq;
using static SpiderBrowser.Player.RhinoData;

namespace SpiderBrowser.Player;

internal static class GoblinData
{
    internal const string Name = "GREEN_GOBLIN", Idle = "gg_idle";
    internal const string Winding = "Goblin_Winds", Blazing = "Goblin_Blaze", Hanging = "Goblin_Hangs", Volley = "Goblin_Volley";
    private const string Rise = "gg_jmplndnm2";

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, [new(Idle)], Round: true), new("Walk", Foot, [new("gg_walk")], Round: true, High: Treads), new("RUN", Foot, [new("gg_run")], Round: true, High: Treads),
        new("Fidget1", Foot, [new("gg_taunt_1_in"), new("gg_taunt_1"), new("gg_taunt_1"), new("gg_taunt_1_out")], Blend: Slow),
        new(Charging, Charging, [new("gg_run", 0f, End, 1.6f)], Round: true, High: Treads), new(Skidding, Landing, [new(Rise, 0.12f, End, 0.85f)], Bare: true, High: Rests), new(Crashing, Crashing, [new("gg_hit_bel", 0f, 0.95f)], Bare: true, High: Rests),
        new("JumpLaunch", Aloft, [new("gg_jmplch2", 0.12f)], Bare: true, High: Rests), new("JumpToFly", Aloft, [new("gg_jmp2")], Bare: true, High: Rests), new("JumpFly", Aloft, [new("gg_jmpfallnm2", 0f, End, 0.2f)], Sway: true, Bare: true, High: Rests),
        new("SoftJmpLand", Landing, [new(Rise, 0.3f, 0.52f, 1.5f)], Bare: true, High: Rests), new("BigJmpLand", Landing, [new(Rise, 0.1f)], Bare: true, High: Rests),
        new(Leaping, Aloft, [new("gg_jmp2", 0f, 0.35f)], Bare: true, Mute: true, High: Rests), new(Soaring, Aloft, [new("gg_jmp2", 0.35f, End, 0.4f)], Sway: true, Bare: true, Mute: true, High: Rests), new(Touching, Landing, [new("gg_jmplndpch", 0.08f)], Bare: true, High: Rests),
        new(Diving, Aloft, [new("gg_firejmplnd", 0.12f, 0.2f, 0.3f)], Sway: true, Bare: true, Mute: true, High: Rests), new(Slamming, Landing, [new("gg_jmplndpch", 0.06f, 0.36f), new(Rise, 0.22f)], Blend: Hard, Bare: true, High: Rests),
        new(Reeling, Hurt, [new("gg_hit_lt", 0f, 0.8f)], High: Rests), new("fall_subdued", "fall_subdued", [new("gg_bghurt_fall_1", 0.3f, 1.75f, 1.2f)], Bare: true, High: Rests), new("lie_subdued", "lie_subdued", [new("gg_bghurt_2", 0f, End, 0.6f)], Sway: true, Bare: true, Mute: true, High: Rests),
        new(Winding, Winding, [new("gg_firejmpchg", 0f, End, 1.9f)], Bare: true, High: Rests), new(Blazing, Aloft, [new("gg_firejmplch", 0.6f, End, 0.9f)], Bare: true, High: Rests), new(Hanging, Aloft, [new("gg_firejmphng", 0.1f, 0.5f, 0.5f)], Sway: true, Bare: true, Mute: true, High: Rests),

        new(Backhand, Backhand, [new("gg_slap", 0.12f, End, 1.15f)], Bare: true, Beats: [0.4f, 0.5f, 0.62f, 0.75f], Marks: [(0.25f, "ATTACK", LeftHand, "")], High: Rests),
        new(BackhandLeft, BackhandLeft, [new("gg_pch_rt", 0.2f, End, 1.2f)], Bare: true, Beats: [0.45f, 0.55f, 0.7f, 0.85f], Marks: [(0.25f, "ATTACK", RightHand, "")], High: Rests),
        new(Uppercut, Uppercut, [new("gg_upp_cut", 0.25f, 1.7f, 1.15f)], Bare: true, Beats: [0.95f, 1.1f, 1.25f], Marks: [(0.36f, "ATTACK", RightHand, "")], High: Rests),
        new(Dash, Dash, [new("gg_pch_rt", 0.15f, End, 1.1f)], Bare: true, Beats: [0.7f, 0.85f, 1f, 1.15f], Marks: [(0.32f, "ATTACK", RightHand, "")], High: Rests),
        new(Headbutt, Headbutt, [new("gg_countgrb", 0.08f, 0.95f, 1.15f), new(Rise, 0.26f, End, 1.1f)], Bare: true, Beats: [0.55f, 0.65f, 0.8f, 0.95f], Marks: [(0.38f, "ATTACK", RightHand, "")], High: Rests),
        new(Stomp, Stomp, [new("gg_countgrb", 0.78f, 1.5f, 1.2f), new(Rise, 0.26f, End, 1.1f)], Bare: true, Beats: [0.65f, 0.8f, 0.95f], Marks: [(0.36f, "ATTACK", RightHand, "")], High: Rests),
        new(Shockwave, Shockwave, [new("gg_fireb1_chg", 0.85f, End, 1.4f), new("gg_fireb1", 0.2f, End, 1.15f), new("gg_fireb1_rec")], Bare: true, Beats: [0.95f, 1.05f, 1.2f], Marks: [(0.66f, "ATTACK", RightHand, "")], High: Rests),
        new(Volley, Volley, [new("gg_fireb1_chg1", 0.6f, 1.6f, 1.6f), new("gg_fireb1", 0.2f, 1f, 1.2f), new("gg_fireb2", 0.12f, 1.2f, 1.2f), new(Rise, 0.3f)], Bare: true, Beats: [2.1f, 2.3f], Marks: [(1.05f, "ATTACK", RightHand, "")], High: Rests),
        new(Roar, Roar, [new("gg_firejmpchg", 0f, 0.95f, 1.3f), new("gg_fireb2", 0.2f, 0.5f, 1f), new("gg_taunt_1_in"), new("gg_taunt_1"), new("gg_taunt_1_out")], Bare: true, Beats: [1.6f, 1.8f, 2f], Marks: [(0.3f, "ATTACK", RightHand, "")], High: Rests),
        new(Bash, Bash, [new("gg_pch_rt", 0.3f, 1.25f, 1.25f)], Bare: true, Marks: [(0.18f, "ATTACK", RightHand, "")], Reach: 9f, High: Rests), new(Ram, Ram, [new("gg_upp_cut", 0.38f, 1.35f, 1.25f)], Bare: true, Marks: [(0.24f, "ATTACK", RightHand, "")], Reach: 10f, High: Rests),

        new(Grabbing, Grabbing, [new("gg_grbthrowbk", 0.13f, 0.5f), new("gg_fireb1_chg", 0.05f, 0.25f, 0.5f)], Bare: true, High: Rests), new(Holding, Foot, [new("gg_fireb1_chg", 0.22f, 0.55f, 0.4f)], Sway: true, Bare: true, High: Rests),
        new(Smashing, Smashing, [new("gg_countgrb", 0f, 0.9f, 0.85f), new(Rise, 0.26f)], Bare: true, High: Rests), new(Hurling, Hurling, [new("gg_fireb1", 0.15f, End, 0.9f), new("gg_fireb1_rec")], Bare: true, High: Rests),
        new(Grinding, Grinding, [new("gg_countgrb", 0.8f, 1.5f, 0.75f), new(Rise, 0.26f)], Bare: true, High: Rests),

        new("Prep_Throw_Prop_State", Foot, [new("gg_grbthrowbk", 0.1f, 0.4f, 0.9f)], Bare: true, High: Rests), new(Hoisting, Foot, [new("gg_upp_cut", 0.51f, 0.8f, 0.6f)], Blend: Hard, Bare: true, Marks: [(0.48f, "ANIM_ACTION", RightHand, ""), (0.1f, "SOUND_GROUP", Root, "rhi_arm_stuck")], High: Rests),
        new(Lifted, Foot, [new("gg_upp_cut", 0.76f, 0.84f, 0.1f)], Sway: true, Blend: Hard, Bare: true, Mute: true, Marks: [(0.9f, "ANIM_ACTION", RightHand, "")], High: Rests),
        new(TossingHigh, Foot, [new("gg_upp_cut", 0.84f, 1.05f, 0.9f), new("gg_fireb1", 0.72f), new("gg_fireb1_rec")], Bare: true, Marks: [(0.26f, "ANIM_ACTION", RightHand, "")], High: Rests),
        new(Tossing, Foot, [new("gg_fireb1", 0.25f), new("gg_fireb1_rec")], Bare: true, Marks: [(0.45f, "ANIM_ACTION", RightHand, "")], High: Rests), new(TossingBack, Foot, [new("gg_grbthrowbk", 0.37f)], Bare: true, Marks: [(0.55f, "ANIM_ACTION", RightHand, "")], High: Rests),
        new(TossingLeft, Foot, [new("gg_fireb1", 0.25f), new("gg_fireb1_rec")], Bare: true, Marks: [(0.45f, "ANIM_ACTION", RightHand, "")], High: Rests), new(TossingRight, Foot, [new("gg_fireb1", 0.25f), new("gg_fireb1_rec")], Bare: true, Marks: [(0.45f, "ANIM_ACTION", RightHand, "")], High: Rests)
    ];

    internal const float Strong = 280f;
    private const float Reach = 5.2f;
    private static readonly string[] Fresh = [Foot, Landing, Dash, Stomp, Uppercut, Shockwave, Volley, Roar], Any = [.. Fresh, Backhand, BackhandLeft, Headbutt];

    private static readonly Strike[] Strikes =
    [
        new(Backhand, Punch, [.. Fresh, Headbutt], 0f, Reach, 15f, "Wounded_Big_Right", 1.9f, 1.4f),
        new(BackhandLeft, Punch, [Backhand], 0f, Reach + 1f, 16f, "Wounded_Big_Left", 2f, 1.4f),
        new(Uppercut, Punch, [BackhandLeft], 0f, Reach + 1f, 26f, "Enter_Prop_Physics", 1.9f, 1.5f, 9f),
        new(Dash, Punch, Any, Reach, 16f, 22f, "Enter_Prop_Physics", 2.2f, 1.5f, 14f, Alone: false),
        new(Headbutt, Kick, [.. Fresh, Backhand, BackhandLeft], 0f, 1000f, 18f, "Enter_Prop_Physics", 1.8f, 1.6f, 6f, Approach.None),
        new(Stomp, Kick, [Headbutt], 0f, 1000f, 24f, "Enter_Prop_Physics", 1.6f, 1.8f, 9f, Approach.None),
        new(Shockwave, Shot, Any, 0f, 60f, 0f, "Wounded_Upper", 0f, 0.2f, 0f, Approach.Aim)
    ];

    internal static readonly Attack Volleying = Untimed(Volley, 0f, 0.2f, 0f);

    internal static Rhino Create(GameAssets assets) => RhinoData.Create(assets, new Cast(HeroRole.Goblin, Name, Name, Idle, Pieces, Strikes, Strong, new() { ["Fidget1"] = 0.1f, ["idle"] = 0.9f }, Voice, (files, pack) => new GoblinEffects(files, pack), tuning =>
        (tuning["jump_run_height"], tuning["jump_run_distance"], tuning["jump_idle_height"]) = (6f, 17f, 6f)));

    private static SoundTable Voice(GameAssets assets, byte[] entity)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        string[] Lines(string group, int many) => [.. Enumerable.Range(1, many).Select(i => $"{group}_{i}")];
        string[] growls = Lines("GRE_Attack_Growl", 3), taunts = Lines("GRE_Taunt", 6), swings = ["VenomBigSwing1", "VenomBigSwing3"],
            words = ["S07_02GP25_GRE_Kill", "S07_02GP15_GRE_Burn", "S07_02GP23_GRE_Destroy", "S07_02GP22_GRE_KillYou", "S07_02GP18_GRE_Fire", "S07_02GP19_GRE_MoreFire", "S07_02GP16_GRE_Buuuurrrnn", "S07_02GP24_GRE_DieDieDIE"];
        foreach (var (groups, samples) in new[]
        {
            ("exert_attack attack_slap attack_leap", growls), ("exert_long attack_smash goblin_words", words), ("laugh attack_success", taunts), ("pain clank", Lines("GRE_Pain", 3)), ("ko", ["S07_02GP26_GRE_Gyaaaahhh"]), ("goblin_roar", Lines("GRE_Roar", 2)),
            ("rhi_groundslam wall_hit rhi_fist_punch_ground", ["GRE_pound"]), ("rhi_dashpch rhi_doublefistslam ArmRaise_Swipe rhi_arm_stuck", swings), ("rhi_arm_down_generic", ["GG_FS_JumpLand_v1"]),
            ("goblin_fireball", ["GG_Fireball_Throw", "GRE_fireball"]), ("goblin_boom", ["GG_Fireball_Hit"]), ("hit_car", ["IMP_Car_Big_1", "IMP_Car_Big_2"]), ("goblin_slap", ["GG_BitchSlap"]), ("goblin_stomp", ["GG_BlockStomp"]), ("goblin_firejump", ["GRE_firejump"]), ("goblin_firestomp", ["GRE_firestomp"]), ("goblin_aura", ["GRE_Aura_Fire"]), ("goblin_recharge", ["GRE_recharge"])
        })
            foreach (string group in groups.Split(' ')) sounds.Add(group, samples);
        return sounds;
    }
}
