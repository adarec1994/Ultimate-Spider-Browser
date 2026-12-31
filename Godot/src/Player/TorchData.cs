using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class TorchData
{
    internal const string Name = "JOHNNY_STORM", Idle = "js_hoveridl", Stands = "js_talk01", Library = "res://characters/human_torch/moves.res";
    private const string Teacher = "ULTIMATE_SPIDERMAN", Prefix = "torch_", Foot = "Idle_Walk_Run", Aloft = "TORCH_ALOFT", Works = "TORCH_WORKS";
    private const uint Hard = 0x20, Soft = 0x40, Slow = 0x80;
    private const float End = 99f;
    internal const float Hardy = 160f;

    internal const string Hovers = "Torch_Hover", Flies = "Torch_Fly", Climbs = "Torch_Climb", ClimbsSteep = "Torch_Climb_Steep", Plunges = "Torch_Plunge", PlungesSteep = "Torch_Plunge_Steep", BanksLeft = "Torch_Bank_Left", BanksRight = "Torch_Bank_Right", LiftsOff = "Torch_Lift_Off", Cheers = "Torch_Cheer", Chats = "Torch_Chat",
        ThrowsLeft = "Torch_Throw_Left", ThrowsRight = "Torch_Throw_Right", StreamsIn = "Torch_Stream_In", Streams = "Torch_Stream", StreamsOut = "Torch_Stream_Out", Hit1 = "Torch_Hit_1", Hit2 = "Torch_Hit_2", Hit3 = "Torch_Hit_3", Hit4 = "Torch_Hit_4",
        Rises = "Torch_Rise", SlamsIn = "Torch_Slam_In", Slams = "Torch_Slam", Lands = "Torch_Slam_Land", Dives = "Torch_Dive", LandsHard = "Torch_Dive_Land", DashesIn = "Torch_Dash_In", Dashes = "Torch_Dash", DashesOut = "Torch_Dash_Out", Spins = "Torch_Spin",
        NovasIn = "Torch_Nova_In", NovasHeld = "Torch_Nova_Hold", Novas = "Torch_Nova", DodgesAhead = "Torch_Dodge_Ahead", DodgesBack = "Torch_Dodge_Back", Guards = "Torch_Guard", Parries = "Torch_Parry", Reeling = "Torch_Reel", Flung = "Torch_Flung";

    private readonly record struct Piece(string State, string Clip, float From = 0f, float To = End, float Speed = 1f, bool Round = false, uint Blend = Soft, string Kind = Works);

    private static readonly Piece[] Pieces =
    [
        new("idle", Stands, Round: true, Blend: Slow, Kind: Foot), new("JumpToFly", Idle, Round: true, Blend: Slow, Kind: Aloft),
        new(Hovers, Idle, Round: true, Blend: Slow, Kind: Aloft), new(Flies, "js_flyfd", Round: true, Blend: Slow, Kind: Aloft), new(Climbs, "js_bankup30idl", Round: true, Blend: Slow, Kind: Aloft), new(ClimbsSteep, "js_bankup60idl", Round: true, Blend: Slow, Kind: Aloft),
        new(Plunges, "js_bankdn30idl", Round: true, Blend: Slow, Kind: Aloft), new(PlungesSteep, "js_bankdn60idl", Round: true, Blend: Slow, Kind: Aloft), new(BanksLeft, "js_bankfdltidl", Round: true, Blend: Slow, Kind: Aloft), new(BanksRight, "js_bankfdrtidl", Round: true, Blend: Slow, Kind: Aloft),
        new(LiftsOff, "js_liftoff", 0.24f, 1.5f, 1.5f), new(Cheers, "js_win01", Blend: Slow), new(Chats, "js_lose01", Blend: Slow),
        new(ThrowsLeft, "light_1", 0.16f, 0.8f, 1.2f, Blend: Hard), new(ThrowsRight, "light_2", 0.24f, 0.85f, 1.2f, Blend: Hard), new(StreamsIn, "stream_in", 0.3f, End, 1.4f), new(Streams, "stream", Round: true, Blend: Hard), new(StreamsOut, "stream_out", 0f, 1.1f, 1.4f, Blend: Hard),
        new(Hit1, "light_1", 0.1f, 1f, 1.15f, Blend: Hard), new(Hit2, "light_2", 0.1f, 1f, 1.15f, Blend: Hard), new(Hit3, "light_3", 0.1f, 1.2f, 1.25f, Blend: Hard), new(Hit4, "light_4", 0f, 1.3f, 1.2f, Blend: Hard),
        new(Rises, "rise", 0.1f, 1.5f, 1.1f), new(SlamsIn, "slam_in", 0f, End, 1.4f), new(Slams, "slam", Round: true, Blend: Hard), new(Lands, "slam_land", 0.05f, 1.4f, 1.3f, Blend: Hard), new(Dives, "comet", 0.75f, 1.5f, 1.1f), new(LandsHard, "comet_land", 0f, End, 1.2f, Blend: Hard),
        new(DashesIn, "dash_in", 1.35f, End, 1.6f), new(Dashes, "dash", 0.13f, 0.6f, Blend: Hard), new(DashesOut, "dash", 0.68f, 1.4f, 1.3f, Blend: Hard), new(Spins, "spin", 0.2f, 2.45f, 1.1f),
        new(NovasIn, "nova", 2.95f, 3.3f, 1.5f), new(NovasHeld, "nova", 3.3f, 3.66f, 1f, Round: true, Blend: Hard), new(Novas, "nova", 3.74f, 5.6f, 1.25f, Blend: Hard), new(DodgesAhead, "dodge_ahead", 0.03f, 1.4f, 1.7f, Blend: Hard), new(DodgesBack, "dodge_back", 0.03f, 1.4f, 1.7f, Blend: Hard),
        new(Guards, "guard", Round: true), new(Parries, "guard_hit", 0f, 0.7f, 1.4f, Blend: Hard), new(Reeling, "downed", 0.03f, 0.42f, 1.1f, Blend: Hard), new(Flung, "tumble", 0.03f, End, 1.2f, Blend: Hard)
    ];

    private static readonly Dictionary<string, (string Clip, bool Round)> Taught = new() { ["fall_subdued"] = ("downed", false), ["lie_subdued"] = ("downed_loop", true) };

    internal static HumanTorch Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Torch.Pack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Torch.Scene).Instantiate<HumanTorch>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(Idle)) throw new InvalidDataException("Human Torch has no clips.");
            visual.AddChild(rig);
            foreach (var clip in GD.Load<AnimationLibrary>(Library) is { } made ? made.GetAnimationList() : throw new InvalidDataException("Human Torch has no attacks.")) library.AddAnimation(clip, made.GetAnimation(clip));
            var clips = library.GetAnimationList().Where(n => n.ToString().StartsWith("js_")).ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in home.Children.Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;
            var own = new MoveSet(assets, home, library, Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var piece in Pieces)
            {
                string made = Prefix + piece.State;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(piece.Clip), piece.From, piece.To, piece.Round, piece.Speed));
                State(piece.State, made, GameAssets.Hash(piece.Kind), piece.Blend, 0u);
            }
            foreach (var state in CarnageData.Read(Resource(school, 3, Teacher).ReadBytes(4 << 20), names))
            {
                if (!Taught.TryGetValue(state.State, out var taught)) continue;
                string lesson = Prefix + state.State;
                moves.AddAnimation(lesson, ClipWork.Cut(library.GetAnimation(taught.Clip), 0f, End, taught.Round));
                State(state.State, lesson, state.Kind, Soft, 0u);
            }

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (heard, flags);
            (body.States, body.Kinds, body.Ways) = (states, kinds, ways);
            body.Logic = own.Rules;
            body.IdleWeights = new Dictionary<string, float> { ["idle"] = 1f };
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, Name), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20)) });
            body.Equip(rig, new TorchEffects(assets));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static Tuning Learned(byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var tuning = HeroData.ReadTuning(table, names);
        foreach (string never in new[] { "crawl", "wallrun", "wall_run", "web_tie", "web_yank", "super_jump", "swing", "dodge", "dodge_web" }) tuning["loco_allow_" + never] = 0f;
        foreach (string always in new[] { "web_splat", "web_zip", "aerial_hit_react" }) tuning["loco_allow_" + always] = 1f;
        (tuning["has_dive_fall"], tuning["always_apply_subdue"]) = (0f, 1f);
        return tuning;
    }

    private static SoundTable Heard(GameAssets assets, byte[] entity, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        string Line(string name) => "CIT_RCJS" + name;
        string[] hits = [.. Enumerable.Range(1, 7).Select(i => $"REA_01HR{i:00}_MT1_hit")];
        foreach (string group in new[] { "exert_pain", "exert_hit", "pain" }) sounds.Add(group, hits);
        foreach (string silent in new[] { "taunt", "get_wet", "biped_physics_start", "exert_a", "exert_big", "exert_long", "exert_jump", "exert_attack" }) sounds.Add(silent);
        foreach (var (group, samples) in new (string, string[])[]
        {
            ("torch_shouts", [Line("49_JOH_Ha"), Line("51_JOH_YatZhee"), Line("52_JOH_EatIt"), Line("13_JOH_HaLetsDoIt"), Line("06_JOH_HaHaHa")]),
            ("torch_boasts", [Line("06_JOH_HaHaHa"), Line("50_JOH_Winnnah"), Line("55_JOH_VictoryIsM"), Line("53_JOH_OhThatHadT"), Line("10_JOH_WhateverYo"), Line("02_JOH_ICantBeInQ")]),
            ("torch_fireball", ["GG_Fireball_Throw"]), ("torch_boom", ["GG_Fireball_Hit"]), ("torch_firejump", ["GRE_firejump"]), ("torch_stomp", ["GRE_firestomp"]), ("torch_charge", ["GRE_recharge"]), ("torch_stream", ["GUN_GANG_FLAMETHROWER_LP"]), ("torch_burn", ["GRE_fireball"]), ("torch_launch", ["GRE_fireball"]),
            ("torch_swing", ["misco007", "misco008", "misco009", "misco010"]), ("punch_blocked", ["punch_blocked"])
        }) sounds.Add(group, samples);
        sounds.Preload(["torch_launch", "HOVER", "FLIGHT", "torch_fireball", "torch_boom", "torch_firejump", "torch_stomp", "torch_charge", "torch_stream", "torch_burn", "torch_swing", "punch_blocked", "impact"]);
        return sounds;
    }
}
