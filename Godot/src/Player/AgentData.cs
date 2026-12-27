using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class AgentData
{
    internal const string Idle = "agent_idle", Sprint = "agent_sprint", WallRun = "Wall_Run_Agent", WallWalk = "Wall_Walk_Agent_", WallIdle = "Wall_Walk_Agent_Idle";
    private const string Path = "res://characters/agent_venom/moves.res", RightHand = "BIP01 R HAND", LeftHand = "BIP01 L HAND";
    private const uint Soft = 0x40;
    private const int Hits = 3, Fists = 5;

    private static readonly Dictionary<string, string> Clips = new()
    {
        ["idle"] = Idle, ["Idle_No_Blend"] = Idle, ["Walk"] = "agent_walk", ["RUN"] = "agent_run", ["Fidget1"] = "agent_twitch1", ["Fidget2"] = "agent_twitch2",
        ["JumpLaunch"] = "agent_jump", ["JumpToFly"] = "agent_fall", ["JumpFly"] = "agent_fall", ["BigJumpFly"] = "agent_fall", ["BigJumpToFly"] = "agent_fall", ["CombatFall"] = "agent_fall",
        ["JumpToFlyNoBlend"] = "agent_fall", ["CrawlToAir"] = "agent_fall", ["CrawlBigJumpFly"] = "agent_fall", ["SuperJumpLaunch"] = "agent_leap",
        ["SoftJmpLand"] = "agent_land", ["SoftJmpLandToIdle"] = "agent_land", ["SoftJmpLandToRun"] = "agent_landrun", ["BigJmpLand"] = "agent_landbig", ["BigJmpLandToSlide"] = "agent_landrun",
        ["BigJmpLandToRun"] = "agent_landrun", ["ClawStep1"] = "agent_p1", ["Claw1"] = "agent_p1", ["Claw2"] = "agent_p2", ["Claw3"] = "agent_p3",
        ["JPunch"] = "agent_airaxe", [WallRun] = "agent_wallrun", [WallRun + "_L"] = "agent_wallrun_l", [WallRun + "_R"] = "agent_wallrun_r", [WallRun + "_UL"] = "agent_wallrun_ul", [WallRun + "_UR"] = "agent_wallrun_ur",
        [WallRun + "_DL"] = "agent_wallrun_dl", [WallRun + "_DR"] = "agent_wallrun_dr", [WallIdle] = "agent_wallidle", [WallWalk + "Up"] = "agent_wallup", [WallWalk + "Down"] = "agent_walldown",
        [WallWalk + "Left"] = "agent_wallleft", [WallWalk + "Right"] = "agent_wallright"
    };

    private static readonly Dictionary<string, (float At, string Type, string Args)[]> Noises = new()
    {
        ["agent_jump"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_vault"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_vault2"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_vault3"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_vault4"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_hop1"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_hop2"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_top"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh")],
        ["agent_leap"] = [(0.02f, "SOUND_GROUP", "VN_BigJumpWhoosh"), (0.02f, "SAY_SOUND_GROUP", "exert_jump,INTERRUPT_LEQUAL,LOW")],
        ["agent_dash"] = [(0.02f, "SOUND_GROUP", "tentacle_quick")],
        ["agent_landbig"] = [(0.03f, "SOUND_GROUP", "vn_jumpland_big"), (0.03f, "TERRAIN_FX", "")],
        ["agent_grab"] = [(0.18f, "MO_START", ""), (0.1f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW"), (0.2f, "SOUND_GROUP", "whoosh")],
        ["agent_grabdash"] = [(0.12f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW"), (0.14f, "SOUND_GROUP", "whoosh")],
        ["agent_liftdash"] = [(0.02f, "SOUND_GROUP", "vn_smalljumpwhoosh"), (0.36f, "SOUND_GROUP", "ven_grab_car"), (0.36f, "SAY_SOUND_GROUP", "exert_a,INTERRUPT_LEQUAL,LOW")],
        ["agent_whipgrab"] = [(0.05f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW"), (0.12f, "SOUND_GROUP", "tentacle_large"), (0.52f, "SOUND_GROUP", "tentacle_quick")],
        ["agent_throw"] = [(0.25f, "MO_START", ""), (0.27f, "SOUND_GROUP", "whoosh"), (0.17f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW")],
        ["agent_fling"] = [(0.17f, "MO_START", ""), (0.19f, "SOUND_GROUP", "tentacle_large"), (0.12f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW")],
        ["agent_w1"] = [(0f, "ATTACK_IMPACT_SOUND", "impact,HIGH"), (0.12f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW"), (0.16f, "SOUND_GROUP", "tentacle_large")],
        ["agent_w2"] = [(0f, "ATTACK_IMPACT_SOUND", "impact,HIGH"), (0.18f, "SAY_SOUND_GROUP", "exert_c,INTERRUPT_LEQUAL,LOW"), (0.22f, "SOUND_GROUP", "tentacle_large")],
        ["agent_consume"] = [(0.08f, "SOUND_GROUP", "venom_feed_start"), (0.45f, "SOUND_GROUP", "venom_feed_loop"), (0.8f, "SOUND_GROUP", "venom_feed_loop"), (1.0f, "SOUND_GROUP", "tentacle_quick")],
        ["agent_lift"] = [(0.4f, "SOUND_GROUP", "ven_grab_car"), (0.4f, "SAY_SOUND_GROUP", "exert_a,INTERRUPT_LEQUAL,LOW")],
        ["agent_heave"] = [(0.18f, "MO_START", ""), (0.22f, "SOUND_GROUP", "ven_throw_car"), (0.12f, "SAY_SOUND_GROUP", "exert_jump,INTERRUPT_LEQUAL,LOW")],
        ["agent_hurl"] = [(0.1f, "MO_START", ""), (0.12f, "SOUND_GROUP", "ven_throw_car"), (0.16f, "SOUND_GROUP", "car_in_air_fast"), (0.1f, "SAY_SOUND_GROUP", "exert_jump,INTERRUPT_LEQUAL,LOW")]
    };

    internal static readonly WhipArc[] Arcs =
    [
        new(true, 0.107f, 0.637f, 0.12f, new Vector3(0f, 1f, 0f), [new(2.69f, 1.38f, -1.39f), new(4.43f, 1.76f, 1.42f), new(1.09f, 0.75f, 6.34f), new(-3.4f, -0.41f, 5.31f), new(-4.38f, -0.57f, 4.1f), new(-2.27f, 0.43f, 5.35f), new(2.74f, 0.99f, 5.5f), new(3.81f, 1.05f, 0.27f)]),
        new(true, 0.099f, 0.469f, 0.12f, new Vector3(1f, 0f, 0f), [new(1.68f, 2.16f, -0.75f), new(0.45f, 3.13f, -0.63f), new(0.52f, 3.97f, 1.51f), new(0.09f, 1.22f, 7.09f), new(-0.68f, -1.15f, 7.4f), new(-0.64f, -1.15f, 6.37f)])
    ];

    private static readonly string[] Aloft = ["agent_jump", "agent_gunair", "agent_lanair", "agent_sniair", "agent_pulair", "agent_vault", "agent_vault2", "agent_vault3", "agent_vault4", "agent_hop1", "agent_hop2", "agent_top", "agent_leap", "agent_dash", "agent_fall", "agent_ledge", "agent_ledgerun", "agent_dive", "agent_diving", "agent_undive"];

    internal static AnimationLibrary Moves => GD.Load<AnimationLibrary>(Path);

    internal static AnimationLibrary Own(Skeleton3D rig)
    {
        var moves = Moves;
        string[] bones = moves.GetMeta("bones").AsStringArray();
        float[] turns = moves.GetMeta("turns").AsFloat32Array(), places = moves.GetMeta("places").AsFloat32Array();
        for (int i = 0; i < bones.Length; ++i)
        {
            int bone = rig.FindBone(bones[i]);
            if (bone < 0) continue;
            var rest = new Transform3D(new Basis(new Quaternion(turns[4 * i], turns[4 * i + 1], turns[4 * i + 2], turns[4 * i + 3]).Normalized()), new Vector3(places[3 * i], places[3 * i + 1], places[3 * i + 2]));
            rig.SetBoneRest(bone, rest);
        }
        rig.ResetBonePoses();
        var own = new AnimationLibrary();
        foreach (var clip in moves.GetAnimationList()) own.AddAnimation(clip, moves.GetAnimation(clip));
        return own;
    }

    internal static void Teach(SpiderMan body, HeroMotion motion, AnimationLibrary library)
    {
        float Length(string clip) => (float)library.GetAnimation(clip).Length;
        float First(string clip, string mark) => library.GetAnimation(clip).GetMeta(mark).AsFloat32Array()[0];
        float venom = 3f * 10f / (First("venclaw_1", "chain_times") + First("venclaw_2", "chain_times") + Length("venclaw_3"));
        float combo = First("agent_p1", "chain_times") + First("agent_p2", "chain_times") + Length("agent_p3");
        float blow = venom * combo / Hits;

        var kinds = new Dictionary<string, uint>((IDictionary<string, uint>)body.Kinds);
        var flags = new Dictionary<string, uint>((IDictionary<string, uint>)motion.Flags);
        foreach (var (state, clip) in Clips)
        {
            body.States[state] = clip;
            if (state.StartsWith("Wall_", StringComparison.Ordinal)) (kinds[state], flags[state]) = (GameAssets.Hash("Crawling"), Soft);
        }
        foreach (var name in library.GetAnimationList())
            if (name.ToString() is var own && own.StartsWith("agent_"))
            {
                flags[own] = Soft;
                kinds.TryAdd(own, GameAssets.Hash(Array.IndexOf(Aloft, own) >= 0 ? "Jump_In_Air" : "Idle_Walk_Run"));
            }
        var (ways, skips) = (new Dictionary<string, uint>((IDictionary<string, uint>)body.Ways), new Dictionary<string, float>((IDictionary<string, float>)body.Skips));
        for (int n = 1; n <= Fists; ++n)
        {
            string fist = "Brute" + n, like = n == 1 ? "Claw1" : "Claw2";
            body.States[fist] = "agent_b" + n;
            kinds[fist] = GameAssets.Hash("Brute_" + n);
            if (flags.TryGetValue(like, out uint flag)) flags[fist] = flag;
            if (ways.TryGetValue(like, out uint way)) ways[fist] = way;
            if (skips.TryGetValue(like, out float skip)) skips[fist] = skip;
        }
        for (int n = 1; n <= Arcs.Length; ++n)
        {
            string whip = "Lash" + n;
            body.States[whip] = "agent_w" + n;
            kinds[whip] = GameAssets.Hash("Lash_" + n);
            if (flags.TryGetValue("Claw2", out uint flag)) flags[whip] = flag;
            if (ways.TryGetValue("Claw2", out uint way)) ways[whip] = way;
        }
        (body.Kinds, motion.Flags, body.Ways, body.Skips) = (kinds, flags, ways, skips);
        body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.12f, ["Fidget2"] = 0.08f, ["idle"] = 0.8f };

        foreach (string clip in motion.ClipSignals.Keys.Where(k => k.StartsWith("vencr")).ToArray()) motion.ClipSignals[clip] = [.. motion.ClipSignals[clip].Where(s => !s.Is("FX_SMALL"))];
        foreach (var (clip, noises) in Noises)
            motion.ClipSignals[clip] = [.. noises.Select(n => new ClipSignal(n.At, n.Type, n.Type switch { "TERRAIN_FX" => "BIP01 L TOE0", "MO_START" => RightHand, _ => "FAKEROOT" }, n.Args.Length > 0 ? n.Args.Split(',') : []))];
        foreach (var (clip, hand, cry) in new[] { ("agent_p1", RightHand, "exert_a"), ("agent_p2", LeftHand, "exert_a"), ("agent_p3", RightHand, "exert_c"),
            ("agent_b1", LeftHand, "exert_c"), ("agent_b2", RightHand, "exert_a"), ("agent_b3", RightHand, "exert_c"), ("agent_b4", RightHand, "exert_a"), ("agent_b5", LeftHand, "roar") })
        {
            float[] sweep = library.GetAnimation(clip).GetMeta("sweep").AsFloat32Array();
            motion.ClipSignals[clip] = Swings(First(clip, "attack_times"), sweep[0], sweep[1], hand, cry);
        }
        motion.ClipSignals["agent_airaxe"] = Swings(0.3f, 0.2f, 0.4f, RightHand, "exert_a");
        foreach (var name in library.GetAnimationList())
        {
            var clip = library.GetAnimation(name);
            if (!clip.HasMeta("steps")) continue;
            float[] steps = clip.GetMeta("steps").AsFloat32Array();
            motion.ClipSignals[name.ToString()] = [.. new[] { new ClipSignal(steps[0], "FOOTSTEP_L", "FAKEROOT", []), new ClipSignal(steps[1], "FOOTSTEP_R", "FAKEROOT", []) }.OrderBy(s => s.Time)];
        }

        uint[] punches = [GameAssets.Hash("Claw_Step_1"), GameAssets.Hash("Claw_1"), GameAssets.Hash("Claw_2")];
        string[] kept = ["Claw_Step_1", "Claw_1", "Claw_2", "Claw_3", "Jump_Punch", "Crawl_2_Flying_Claw"];
        Attack[] calm = [.. body.Repertoire.Where(a => kept.Contains(a.Name)).Select(a => a.Name switch
        {
            "Claw_Step_1" or "Claw_1" or "Claw_2" => a with { Damage = blow, Radius = 1.05f },
            "Claw_3" => a with { Damage = blow, Radius = 1.6f, Reaction = "Knock_Down_Blow" },
            _ => a
        })];
        float heavy = 0f;
        for (int n = 1; n <= Fists; ++n) heavy += n < Fists ? First("agent_b" + n, "chain_times") : Length("agent_b" + n);
        heavy *= venom / Fists;
        uint[] claws = [.. punches, GameAssets.Hash("Claw_3")];
        Link After(int n) => new(GameAssets.Hash("Brute_" + (n == 1 ? Fists : n - 1)), false, 0f, 0f);
        var follow = calm.First(a => a.Name == "Claw_2");
        var brawls = calm.Where(a => !a.Name.StartsWith("Claw_", StringComparison.Ordinal)).ToList();
        foreach (var opens in calm.Where(a => a.Name is "Claw_Step_1" or "Claw_1"))
            brawls.Add(Fist(opens, 1) with { Cue = opens.Cue with { After = [.. opens.Cue.After.Where(l => !claws.Contains(l.Kind)), After(1)] } });
        for (int n = 2; n <= Fists; ++n) brawls.Add(Fist(follow, n) with { Cue = follow.Cue with { After = [After(n)] } });
        Attack Fist(Attack old, int n) => old with
        {
            Category = GameAssets.Hash("Brute_" + n), Name = "Brute_" + n, Damage = heavy, Radius = n == Fists ? 1.9f : 1.3f, Reaction = n == Fists ? "Knock_Down_Blow" : old.Reaction
        };
        foreach (var fist in brawls) body.Moves.TryAdd(fist.Category, fist);
        float lash = venom * (First("agent_w1", "chain_times") + Length("agent_w2")) / 2f;
        var whips = calm.Where(a => !a.Name.StartsWith("Claw_", StringComparison.Ordinal)).ToList();
        Link[] Opening(Attack opens) => [.. opens.Cue.After.Where(l => !claws.Contains(l.Kind)), new(GameAssets.Hash("Lash_2"), false, 0f, 0f)];
        foreach (var opens in calm.Where(a => a.Name is "Claw_Step_1" or "Claw_1")) whips.Add(Whip(opens, 1, Opening(opens)));
        whips.Add(Whip(follow, 2, [new(GameAssets.Hash("Lash_1"), false, 0f, 0f)]));
        Attack Whip(Attack old, int n, Link[] after) => old with
        {
            Category = GameAssets.Hash("Lash_" + n), Name = "Lash_" + n, Damage = lash, Radius = 0.75f, Approach = Approach.Aim, Reaction = n == 2 ? "Knock_Down_Blow" : old.Reaction,
            Cue = old.Cue with { Far = MathF.Max(old.Cue.Far, 10f), After = after }
        };
        foreach (var whip in whips) body.Moves.TryAdd(whip.Category, whip);
        ((AgentVenom)body).Equip(calm, brawls, whips, calm, calm, calm, calm);
    }

    private static ClipSignal[] Swings(float lands, float from, float to, string hand, string cry) =>
    [
        new(0f, "ATTACK_IMPACT_SOUND", "FAKEROOT", ["impact", "HIGH"]), new(MathF.Max(0f, from - 0.06f), "SAY_SOUND_GROUP", "FAKEROOT", [cry, "INTERRUPT_LEQUAL", "LOW"]),
        new(MathF.Max(0f, from - 0.03f), "ATTACK_WHOOSH_SOUND", "FAKEROOT", ["whoosh"]), new(MathF.Max(0f, lands - 0.1f), "MO_START", hand, []), new(from, "ATTACK_BEGIN", hand, []), new(lands, "ATTACK", hand, []), new(to, "ATTACK_END", hand, [])
    ];
}
