using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class WolverineData
{
    internal const string Name = "wolverine", Idle = "w_idl";
    private const string Hurts = "w_hitfd";
    internal const string Sprinting = "Wolverine_Sprint", Skidding = "Wolverine_Skid", Bounding = "Wolverine_Bound", Plunging = "Wolverine_Plunge", Diving = "Wolverine_Claw_Dive", Impaling = "Wolverine_Claw_Impale",
        Guarding = "Wolverine_Guard", Parrying = "Wolverine_Parry", Grabbing = "Wolverine_Grab", Holding = "Wolverine_Hold", Slamming = "Wolverine_Slam", Kneeing = "Wolverine_Grab_Knee", Hurling = "Wolverine_Hurl";
    private const string Teacher = "ULTIMATE_SPIDERMAN", Elder = "VENOM", Prefix = "wolverine_";
    private const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "WOLVERINE_ALOFT", Guard = "WOLVERINE_GUARD", Parried = "WOLVERINE_PARRIED", Grip = "WOLVERINE_GRIP";
    private const uint Soft = 0x40, Hard = 0x20, Slow = 0x80, Drawn = 0x1F0;
    private const float End = 99f;
    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", LeftFoot = "BIP01 L FOOT", RightKnee = "BIP01 R CALF", Root = "FAKEROOT";

    private readonly record struct Part(string Clip, float From = 0f, float To = End, float Speed = 1f);
    private readonly record struct Mark(float At, string Type, string Actor = Root, string Args = "");
    private readonly record struct Piece(string State, string Kind, Part[] Parts, bool Round = false, bool Sway = false, uint Blend = Soft, float[]? Beats = null, Mark[]? Marks = null, bool Bare = false, bool Mute = false, float Reach = 1f, float Since = 0f,
        ClipHeight.Rule High = ClipHeight.Rule.Keeps);
    private const ClipHeight.Rule Treads = ClipHeight.Rule.Treads, Rests = ClipHeight.Rule.Rests;

    private static Mark Lands(float at, string limb) => new(at, "ATTACK", limb);
    private static Mark[] Sweeps(float from, float to, params string[] limbs) => [.. limbs.Select(limb => new Mark(from, "ATTACK_BEGIN", limb)), .. limbs.Select(limb => new Mark(to, "ATTACK_END", limb))];

    internal const string Claw1 = "Wolverine_Claw_1", Claw2 = "Wolverine_Claw_2", Claw3 = "Wolverine_Claw_3", Claw4 = "Wolverine_Claw_4", Claw5 = "Wolverine_Claw_5",
        Fury1 = "Wolverine_Claw_Fury_1", Fury2 = "Wolverine_Claw_Fury_2", Fury3 = "Wolverine_Claw_Fury_3", Fury4 = "Wolverine_Claw_Fury_4",
        Flurry1 = "Wolverine_Claw_Flurry_1", Flurry2 = "Wolverine_Claw_Flurry_2", Flurry3 = "Wolverine_Claw_Flurry_3", Flurry4 = "Wolverine_Claw_Flurry_4",
        Boot = "Wolverine_Boot", Knee = "Wolverine_Knee", Slide = "Wolverine_Claw_Slide", Lunge1 = "Wolverine_Claw_Lunge_1", Lunge2 = "Wolverine_Claw_Lunge_2", Pounce = "Wolverine_Claw_Pounce", Plant = "Wolverine_Claw_Plant",
        Cross = "Wolverine_Claw_Cross", Stab = "Wolverine_Claw_Stab", Spin = "Wolverine_Claw_Spin", RollsLeft = "Wolverine_Roll_Left", RollsRight = "Wolverine_Roll_Right", Vaults = "Wolverine_Vault", Springs = "Wolverine_Handspring",
        HealsIn = "Wolverine_Heal_In", Heals = "Wolverine_Heal", HealsOut = "Wolverine_Heal_Out";

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, [new(Idle)], Round: true), new("Walk", Foot, [new("w_walk")], Round: true, High: Treads), new("RUN", Foot, [new("w_run")], Round: true, High: Treads), new(Sprinting, Foot, [new("w_dash")], Round: true, High: Treads),
        new("Fidget1", Foot, [new("w_teleg1")]), new("Fidget2", Foot, [new("w_blck2rage", 0.2f, End, 0.8f)], Blend: Slow), new(Skidding, Landing, [new("w_leaplndfwd", 0.06f, End, 0.8f)], Bare: true, Mute: true, High: Rests),
        new("JumpLaunch", Aloft, [new("w_leaplaunchfwd", 0.27f)], Bare: true, Mute: true, High: Rests, Marks: [new(0.02f, "SOUND_GROUP", Args: "jump_launch")]), new("JumpToFly", Aloft, [new("w_leapinairfwd", 0.04f, 0.2f, 0.25f)], Sway: true, Bare: true, High: Rests),
        new("JumpToFlyNoBlend", Aloft, [new("w_leapinairfwd", 0.04f, 0.2f, 0.25f)], Sway: true, Blend: Hard, Bare: true, High: Rests), new("CombatFall", Aloft, [new("w_leapinairfwd", 0.04f, 0.2f, 0.25f)], Sway: true, Bare: true, High: Rests),
        new(Bounding, Aloft, [new("w_leapragelaunch", 0.22f), new("w_leaprageinair", 0f, 0.36f, 0.8f)], Bare: true, Mute: true, High: Rests, Marks: [new(0.02f, "SOUND_GROUP", Args: "jump_launch")]),
        new(Plunging, Aloft, [new("w_stabflipjmp", 0.2f, 0.233f, 0.08f)], Sway: true, Blend: Slow, Bare: true, Mute: true, High: Rests),
        new("StdJumpLandToIdl", Landing, [new("w_leaplndfwd", 0.03f)], Bare: true, High: Rests), new("StdJumpLandToRun", Landing, [new("w_leaplndfwd", 0.05f, 0.2f)], Bare: true, High: Rests), new("BigJmpLand", Landing, [new("w_stabfliplnd", 0.14f, End, 0.8f)], Bare: true, High: Rests),
        new(Diving, Aloft, [new("w_leapinairfwd", 0.33f, 0.42f, 0.35f)], Sway: true, Bare: true, Mute: true, High: Rests), new(Impaling, Landing, [new("w_leapragehit", 0.13f, End, 0.9f)], Blend: Hard, Bare: true, High: Rests),
        new(Guarding, Guard, [new("w_blckbig", 0.38f, 0.5f, 0.12f)], Sway: true, Bare: true), new(Parrying, Parried, [new("w_blckbig")], Bare: true, Reach: 0.3f),
        new(Grabbing, Grip, [new("w_wgvgrab", 0.17f)]), new(Holding, Grip, [new("w_wgvpushwol", 0f, 0.27f, 0.3f)], Sway: true), new(Slamming, Grip, [new("w_wgvwolwin")]), new(Kneeing, Grip, [new("w_kneeuppercut", 0.12f)], Bare: true), new(Hurling, Grip, [new("w_throw", 0.53f)], Bare: true),

        new(Claw1, Claw1, [new("w_twoslasha")], Beats: [0.233f, 0.267f, 0.3f, 0.333f, 0.367f], Marks: [Lands(0.16f, RightHand)]), new(Claw2, Claw2, [new("w_twoslashb")], Beats: [0.267f, 0.3f, 0.333f, 0.367f, 0.4f], Marks: [Lands(0.167f, LeftHand)]),
        new(Claw3, Claw3, [new("w_twoslashfwda")], Beats: [0.267f, 0.3f, 0.333f, 0.367f], Marks: [Lands(0.167f, RightHand)], High: Treads), new(Claw4, Claw4, [new("w_twoslashfwdb")], Beats: [0.267f, 0.333f, 0.4f, 0.467f], High: Treads),
        new(Claw5, Claw5, [new("w_clawslashrt", 0.1f)], Beats: [0.45f, 0.55f, 0.65f, 0.75f], Marks: Sweeps(0.18f, 0.34f, RightHand)),
        new(Fury1, Fury1, [new("w_attackrage2a", 0.067f)], Beats: [0.267f, 0.3f, 0.333f, 0.367f]), new(Fury2, Fury2, [new("w_attackrage2b")], Beats: [0.2f, 0.233f, 0.267f, 0.3f]), new(Fury3, Fury3, [new("w_attackrage2c")], Beats: [0.333f, 0.4f, 0.467f, 0.533f]),
        new(Fury4, Fury4, [new("w_rageb", 0.05f)], Beats: [0.65f, 0.75f, 0.85f], Marks: Sweeps(0.26f, 0.42f, LeftHand, RightHand)),
        new(Flurry1, Flurry1, [new("w_attackrage1a")], Beats: [0.2f, 0.233f, 0.267f, 0.3f]), new(Flurry2, Flurry2, [new("w_attackrage1b")], Beats: [0.2f, 0.233f, 0.267f]), new(Flurry3, Flurry3, [new("w_attackrage1c")], Beats: [0.233f, 0.267f, 0.3f, 0.333f]),
        new(Flurry4, Flurry4, [new("w_attackrage1d")], Beats: [0.3f, 0.367f, 0.433f]),
        new(Boot, Boot, [new("w_sidekick", 0.13f)], Beats: [0.5f, 0.6f, 0.7f]), new(Knee, Knee, [new("w_kneeuppercut", 0.2f)], Beats: [0.9f, 1f, 1.1f]),
        new(Slide, Slide, [new("w_slideattack", 0.13f)], Beats: [0.6f, 0.7f, 0.8f], Marks: [Lands(0.4f, RightHand), .. Sweeps(0.24f, 0.52f, LeftHand, RightHand)], Bare: true, Reach: 0.45f, Since: 0.4f),
        new(Lunge1, Lunge1, [new("w_slideattackragea", 0.1f)], Beats: [0.4f, 0.467f, 0.533f], Reach: 0.7f, Since: 0.3f), new(Lunge2, Lunge2, [new("w_slideattackrageb")], Beats: [0.4f, 0.467f, 0.533f]),
        new(Pounce, Pounce, [new("w_leapragelaunch", 0.2f), new("w_leaprageinair", 0f, End, 1.35f), new("w_leapragehit")], Beats: [0.9f, 0.967f, 1.033f], Marks: [Lands(0.62f, LeftHand)], Reach: 0.35f, Since: 0.62f),
        new(Plant, Plant, [new("w_footplant", 0.1f)], Beats: [1.45f, 1.55f, 1.65f], Marks: [Lands(0.8f, LeftFoot)]),
        new(Cross, Cross, [new("w_tableslash", 0.1f)], Beats: [0.333f, 0.4f, 0.433f], Marks: [Lands(0.2f, RightHand)], High: Treads),
        new(Stab, Stab, [new("w_stabflipatt", 0.05f), new("w_stabflipjmp", 0.1f), new("w_stabflip"), new("w_stabfliplnd")], Beats: [1.35f, 1.45f, 1.55f]),
        new(Spin, Spin, [new("w_blck_slashrt")], Beats: [0.5f, 0.6f, 0.7f], Marks: [Lands(0.17f, RightHand), .. Sweeps(0.08f, 0.3f, RightHand)]),
        new(RollsLeft, RollsLeft, [new("w_dodgerolllt")], Beats: [0.433f, 0.5f, 0.567f, 0.633f], Reach: 0.75f), new(RollsRight, RollsRight, [new("w_dodgerollrt")], Beats: [0.433f, 0.5f, 0.567f, 0.633f], Reach: 0.75f),
        new(Vaults, Vaults, [new("w_stabflipjmp", 0.1f), new("w_stabflip"), new("w_stabfliplnd")], Beats: [0.8f, 0.9f, 1f], Bare: true), new(Springs, Springs, [new("w_getup", 0.1f)], Beats: [0.433f, 0.5f, 0.567f]),
        new(HealsIn, HealsIn, [new("w_healstart")]), new(Heals, Heals, [new("w_healidl")], Round: true, Blend: Hard), new(HealsOut, HealsOut, [new("w_healout")], Blend: Hard)
    ];

    private static readonly string[] Shared = ["JumpRelease", "Jump_Off_Wall_Left_State", "Jump_Off_Wall_Right_State", "Jump_Off_Wall_Flip_State", "Jump_Off_Ceiling_Fly_State", "CrawlToAir", "fall_subdued", "lie_subdued"];
    private const float Clambers = 1.45f, Turns = 1.25f;

    private readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius = 0.45f, Style Style = Style.Blow, bool Alone = true, float Away = 0f, float Up = 0f);

    private const uint AnyWay = 0x7FA00000, Ahead = 0x60000000, ToRight = 0x06000000, ToLeft = 0x01800000, Behind = 0x18000000;
    private const uint Punch = 1, Kick = 2, Jump = 0x20, Shot = 0x400;
    internal const uint Blasts = 0x20000;
    internal const float Hardy = 150f;
    private const float Reach = 3.6f, Dashes = 11f, Leaps = 17f;
    private static readonly string[] Claws = [Claw1, Claw2, Claw3, Claw4], Furies = [Fury1, Fury2, Fury3], Flurries = [Flurry1, Flurry2, Flurry3], Dodged = [RollsLeft, RollsRight, Vaults, Springs], Mending = [HealsIn, Heals, HealsOut],
        Ends = [Claw5, Fury4, Flurry4, Boot, Knee, Slide, Lunge2, Pounce, Plant, Cross, Stab, Spin], Still = [Foot, Landing, Guard], Fresh = [.. Still, HealsOut, .. Ends], Busy = [.. Fresh, .. Claws, .. Furies, .. Flurries], Any = [.. Busy, Lunge1, .. Dodged, Parried];

    private static readonly Strike[] Strikes =
    [
        new(Claw1, Punch, Fresh, 0f, Reach, 7f, "Wounded_Left", 1.1f), new(Claw2, Punch, [Claw1], 0f, Reach, 7f, "Wounded_Right", 1.1f), new(Claw3, Punch, [Claw2], 0f, Reach, 7f, "Wounded_Big_Left", 1.1f),
        new(Claw4, Punch, [Claw3], 0f, Reach, 7f, "Wounded_Big_Right", 1.1f), new(Claw5, Punch, [Claw4, Flurry4], 0f, Reach, 11f, "Blast_Up", 1.05f, Style: Style.Heavy, Away: 1.5f, Up: 9f),
        new(Fury1, Kick, Fresh, 0f, Reach + 0.6f, 8f, "Wounded_Right", 1.15f), new(Fury2, Kick, [Fury1], 0f, Reach + 0.6f, 8f, "Wounded_Left", 1.15f), new(Fury3, Kick, [Fury2], 0f, Reach + 0.6f, 8f, "Wounded_Big_Right", 1.15f),
        new(Fury4, Kick, [Fury3, .. Flurries], 0f, Reach + 0.6f, 14f, "Knock_Down_Blow", 1.25f, 0.6f, Style.Heavy, Away: 9f, Up: 3.5f),
        new(Flurry1, Punch, Furies, 0f, Reach, 6f, "Wounded_Left", 1.1f), new(Flurry2, Punch, [Flurry1], 0f, Reach, 6f, "Wounded_Right", 1.1f), new(Flurry3, Punch, [Flurry2], 0f, Reach, 6f, "Wounded_Left", 1.1f), new(Flurry4, Punch, [Flurry3], 0f, Reach, 9f, "Knock_Down_Blow", 1.1f, Style: Style.Heavy, Away: 5f, Up: 3f),
        new(Boot, Kick, [Claw1, Claw2], 0f, Reach + 0.6f, 9f, "Knock_Down_Blow", 1.2f, Style: Style.Heavy, Away: 11f, Up: 3.2f), new(Knee, Kick, [Claw3, Claw4], 0f, Reach + 0.6f, 10f, "Blast_Up", 0.75f, Style: Style.Heavy, Away: 1f, Up: 10f),
        new(Slide, Punch, Busy, Reach, Dashes, 11f, "Knock_Down_Blow", 1.05f, 0.6f, Style.Heavy, false, 5f, 4f), new(Slide, Punch, Dodged, Reach + 1f, Dashes, 11f, "Knock_Down_Blow", 1.05f, 0.6f, Style.Heavy, false), new(Plant, Kick, Busy, Reach + 0.6f, 8.5f, 8f, "Wounded_Upper", 1.75f, Style: Style.Heavy, Alone: false, Away: 9f, Up: 2.5f), new(Plant, Kick, Dodged, Reach + 1f, 8.5f, 8f, "Wounded_Upper", 1.75f, Style: Style.Heavy, Alone: false),
        new(Lunge1, Kick, [.. Busy, .. Dodged], 8.5f, Dashes + 1f, 8f, "Wounded_Big_Left", 1.15f, 0.6f, Alone: false), new(Lunge2, Kick, [Lunge1], 0f, Reach + 1.5f, 11f, "Knock_Down_Blow", 1.15f, 0.6f, Style.Heavy, Away: 7f, Up: 3f), new(Lunge2, Punch, [Lunge1], 0f, Reach + 1.5f, 11f, "Knock_Down_Blow", 1.15f, 0.6f, Style.Heavy, Away: 7f, Up: 3f),
        new(Pounce, Shot, Any, 0f, Leaps, 14f, "Knock_Down_Blow", 1f, 0.7f, Style.Heavy, Away: 5f, Up: 2.5f),
        new(Cross, Punch, Dodged, 0f, Reach + 1f, 11f, "Knock_Down_Blow", 1.05f, 0.6f, Style.Heavy, Away: 6f, Up: 3f), new(Stab, Kick, [.. Dodged, Parried], 0f, Reach + 1f, 14f, "Knock_Down_Blow", 1.25f, 0.5f, Style.Heavy, Away: 3f, Up: 3f),
        new(Spin, Punch, [Parried], 0f, Reach + 1f, 14f, "Knock_Down_Blow", 1f, 0.9f, Style.Heavy, Away: 8f, Up: 3f)
    ];

    private static readonly (string Kind, uint Push)[] Dodges = [(RollsLeft, ToLeft), (RollsRight, ToRight), (Vaults, Ahead), (Springs, Behind)];
    private const float Over = 4.6f;

    private static Attack Plain(string kind, float damage, string reaction, float radius, Style style, Approach approach = Approach.None, float apart = 0f) =>
        new(GameAssets.Hash(kind), kind, reaction, "Dodge", damage, style, approach, apart, radius, 4f, false, new Cue(0u, 0u, approach == Approach.None ? MoveTree.Nobody : 3, 0f, 1000f, 0f, 1000f, 0, []));

    internal static readonly Attack Begins = Plain(HealsIn, 0f, "", 0.3f, Style.Pose), Mends = Plain(Heals, 60f, "", 0.3f, Style.Timed), Ceases = Plain(HealsOut, 0f, "", 0.3f, Style.Pose);

    internal static Vector2? Throw(string kind) => Array.Find(Strikes, s => s.Kind == kind) is { Away: > 0f } strike ? new Vector2(strike.Away, strike.Up) : null;

    internal static Attack Charging(string kind, bool aimed)
    {
        var strike = Array.Find(Strikes, s => s.Kind == kind);
        return aimed ? Plain(kind, strike.Damage, strike.Reaction, strike.Radius, strike.Style, Approach.Step, strike.Apart) : Plain(kind, strike.Damage, strike.Reaction, strike.Radius, strike.Style);
    }

    internal static Wolverine Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Wolverine.Pack), school = Pack(Teacher), elder = Pack(Elder);

        var body = GD.Load<PackedScene>(HeroRole.Wolverine.Scene).Instantiate<Wolverine>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(Idle)) throw new InvalidDataException("Wolverine has no clips.");
            visual.AddChild(rig);
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in home.Children.Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;
            var own = new MoveSet(assets, home, library, Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var signals = new Dictionary<string, ClipSignal[]>(heard);
            var states = new Map();
            var (kinds, flags, ways, skips) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, float>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var (clip, until, speed, whose) in new (string, float, float, Predicate<string>)[] { (Hurts, 0.5f, 1.15f, _ => true), (Idle, 0.1f, 1f, state => state.StartsWith("ReactionRecoverAls") || state == "ReactionRecoverCode") })
            {
                string made = Prefix + "brief_" + clip;
                var brief = ClipWork.Cut(library.GetAnimation(clip), 0f, until, false, speed);
                moves.AddAnimation(made, brief);
                ClipMarks.Keep(brief, signals[made] = [.. heard.GetValueOrDefault(clip, []).Where(s => s.Time <= until).Select(s => s with { Time = s.Time / speed })]);
                foreach (var state in kinds.Keys.Where(s => whose(s) && string.Equals(states[s].AsString(), clip, StringComparison.OrdinalIgnoreCase)).ToArray()) states[state] = made;
            }

            float stature = RootPath.Of(library.GetAnimation(Idle))?.Floor(0f) ?? visual.Position.Y;
            var height = new ClipHeight(rig, stature);
            foreach (var piece in Pieces)
            {
                var parts = Array.ConvertAll(piece.Parts, p => ClipWork.Cut(library.GetAnimation(p.Clip), p.From, p.To, piece.Round && piece.Parts.Length == 1, p.Speed));
                var clip = parts.Length == 1 ? parts[0] : ClipWork.Join(piece.Round, parts);
                height.Level(clip, piece.High);
                if (piece.Sway) clip = ClipWork.Sway(clip, 0f, (float)clip.Length);
                if (piece.Reach != 1f) RootPath.Reach(clip, piece.Reach, piece.Since);
                string made = Prefix + piece.State;
                moves.AddAnimation(made, clip);
                ClipMarks.Keep(clip, signals[made] = [.. Marked(piece, parts, heard).OrderBy(m => m.Time)]);
                State(piece.State, made, GameAssets.Hash(piece.Kind), piece.Blend, 0u);
            }
            foreach (var strike in Strikes) ways[strike.Kind] = Drawn;
            RootPath.Arc(moves.GetAnimation(Prefix + Vaults), 0.08f, 0.68f, Over, 1.9f);
            RootPath.Arc(moves.GetAnimation(Prefix + Stab), 0.62f, 1.23f, Over, 2.1f);
            RootPath.Squat(moves.GetAnimation(Prefix + Plant), 0.74f);

            Climb(assets, school, elder, rig, library.GetAnimation(Idle), (state, clip, kind, blend, way, skip, marks) =>
            {
                string made = Prefix + state;
                if (!moves.HasAnimation(made))
                {
                    moves.AddAnimation(made, clip);
                    ClipMarks.Keep(clip, signals[made] = marks);
                }
                State(state, made, kind, blend, way);
                if (skip > 0f) skips[state] = skip;
            }, state => states.ContainsKey(state) && state is not ("fall_subdued" or "lie_subdued"));
            uint crawls = GameAssets.Hash("Crawling"), rounds = GameAssets.Hash("crawl_transition");
            var known = kinds.Where(k => k.Value == crawls || k.Value == rounds).Select(k => GameAssets.Hash(k.Key)).Append(crawls).Append(rounds).ToHashSet();

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);
            (body.States, body.Kinds, body.Ways, body.Skips) = (states, kinds, ways, skips);
            body.Repertoire = Table();
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            var falls = Fall.States(MoveSet.Named(assets, home, 3, Name)!.ReadBytes(4 << 20), names).ToDictionary(f => f.Key, f => f.Value);
            if (falls.TryGetValue(Wolverine.Flung, out var flung))
            {
                falls[Wolverine.Tumbles] = flung with { Force = 8f, Rise = 12f };
                uint fells = GameAssets.Hash("Knock_Down_Blow");
                foreach (string state in falls.Where(f => f.Value.Category == fells && f.Value.Exits.Length == 0).Select(f => f.Key).ToArray()) falls[state] = flung with { Force = 5f, Rise = 9f };
            }
            (body.Logic, body.Limps) = (own.Rules.With(new MoveRules(Resource(school, 3, Teacher).ReadBytes(4 << 20), names), known.Contains), falls);
            body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.12f, ["Fidget2"] = 0.12f, ["idle"] = 0.76f };
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);
            body.Weighs = (attack, flair, _) => (attack.Damage + flair) * body.Wrath;
            body.Streak = assets.ResolveTexture(model, "fx_m_trail");

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, Name), entity);
            var sounds = Voice(assets, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20));
            body.AddChild(new HeroSounds { Name = "Foley", Table = sounds });
            VenomData.Configure(body, assets, Resource(elder, 21, Elder), sounds);
            if (body.GetNodeOrNull<MeshInstance3D>("Web/FX_VENOMCLAW") is { } claws) claws.Mesh = WolverineEffects.Gashes();
            body.Effects = new WolverineEffects(assets, home);
            sounds.Preload(signals.Values.SelectMany(c => c).Where(e => e.Is("SOUND_GROUP") || e.Is("SAY_SOUND_GROUP")).Select(e => e.Arg(0)).Where(n => n != "").Concat(["heal", "Block", "growl", "pain", "ko"]));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static void Climb(GameAssets assets, GameEntry school, GameEntry elder, Skeleton3D rig, Animation stance, Action<string, Animation, uint, uint, uint, float, ClipSignal[]> keep, Func<string, bool> mine)
    {
        var names = assets.Mount.HashNames;
        GameEntry Resource(uint type) => school.Children.First(e => e.Type == type && e.Hash == GameAssets.Hash(Teacher));
        if (assets.School(Resource(21)) is not (var theirs, var frame)) throw new InvalidDataException("Nobody teaches Wolverine to climb.");
        try
        {
            var lesson = new ClipWork.Lesson(frame, rig);
            var fists = new Fists(rig, stance);
            var known = theirs.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var said = HeroData.ReadMotion(Resource(1).ReadBytes(16 << 20), theirs, known, names);
            byte[] lessons = Resource(3).ReadBytes(4 << 20);
            var (_, late) = HeroData.ReadWays(lessons, names);
            var scratches = CarnageData.Scratches(assets, elder, CarnageData.Read(elder.Children.First(e => e.Type == 3 && e.Hash == GameAssets.Hash(Elder)).ReadBytes(4 << 20), names), names);
            uint crawls = GameAssets.Hash("Crawling"), rounds = GameAssets.Hash("crawl_transition");
            foreach (var state in CarnageData.Read(lessons, names))
            {
                bool climbs = state.Kind == crawls || state.Kind == rounds;
                if (!climbs && Array.IndexOf(Shared, state.State) < 0 || mine(state.State) || !known.TryGetValue(state.Clip, out var clip)) continue;
                float speed = state.Kind == crawls && state.State is not ("Air_To_Crawl" or "Big_Crawl" or "Zip_to_Crawl") ? Clambers : state.Kind == rounds ? Turns : 1f;
                var moved = lesson.Learn(theirs.GetAnimation(clip), speed);
                fists.Close(moved);
                if (climbs) fists.Dig(moved);
                var marks = said.GetValueOrDefault(clip, []).Select(s => s with { Time = s.Time / speed }).ToList();
                if (scratches.GetValueOrDefault(state.State) is { } claws) marks.AddRange(claws.Select(c => c with { Time = c.Time * (float)moved.Length }));
                keep(state.State, moved, state.Kind, state.Flags, state.Way, late.GetValueOrDefault(state.State) / speed, [.. marks.OrderBy(m => m.Time)]);
            }
            foreach (string clip in SpiderMan.CarCombatClips)
                if (theirs.HasAnimation(clip))
                {
                    var moved = lesson.Learn(theirs.GetAnimation(clip));
                    fists.Close(moved);
                    keep(clip, moved, 0u, Soft, 0u, 0f, said.GetValueOrDefault(clip, []));
                }
        }
        finally { frame.Free(); }
    }

    private static List<ClipSignal> Marked(Piece piece, Animation[] parts, Dictionary<string, ClipSignal[]> heard)
    {
        var marks = new List<ClipSignal>();
        float at = 0f;
        for (int i = 0; i < parts.Length && !piece.Mute; ++i)
        {
            var (clip, from, to, speed) = piece.Parts[i];
            foreach (var signal in heard.GetValueOrDefault(clip, []))
                if (signal.Time >= from - 0.001f && signal.Time <= to + 0.001f && !signal.Is("CMBT_CHAIN") && !signal.Is("ANIM_ACTION") && !(piece.Bare && Harms(signal)) && !(i > 0 && signal.Is("ATTACK_IMPACT_SOUND")))
                    marks.Add(signal with { Time = at + MathF.Max(0f, signal.Time - from) / speed, Actor = signal.Actor == "BIP01 R THIGH" ? RightKnee : signal.Actor });
            at += (float)parts[i].Length;
        }
        foreach (var (time, type, actor, args) in piece.Marks ?? []) marks.Add(new ClipSignal(time, type, actor, args.Length > 0 ? args.Split(',') : []));
        foreach (float beat in piece.Beats ?? []) marks.Add(new ClipSignal(beat, "CMBT_CHAIN", Root, []));
        if (marks.FindAll(m => m.Is("ATTACK")) is not { Count: > 0 } blows) return marks;
        float lands = blows.Min(b => b.Time);
        marks.RemoveAll(m => m.Is("ATTACK_END") && m.Time <= lands);
        for (int i = 0; i < marks.Count; ++i)
            if (marks[i].Is("ATTACK_BEGIN") && marks[i].Time < lands) marks[i] = marks[i] with { Time = lands };
        if (!marks.Exists(m => m.Is("ATTACK_IMPACT_SOUND"))) marks.Add(new ClipSignal(0f, "ATTACK_IMPACT_SOUND", Root, ["impact", "HIGH"]));
        return marks;
    }

    private static bool Harms(ClipSignal signal) => signal.Is("ATTACK") || signal.Is("ATTACK_BEGIN") || signal.Is("ATTACK_END") || signal.Is("ATTACK_IMPACT_SOUND");

    private static List<Attack> Table()
    {
        var table = new List<Attack>();
        static Link[] After(string[] kinds) => Array.ConvertAll(kinds, kind => new Link(GameAssets.Hash(kind), kind.StartsWith("Wolverine_", StringComparison.Ordinal) && !Dodged.Contains(kind) && !Mending.Contains(kind), -1f, 3f));
        foreach (var strike in Strikes)
        {
            var blow = new Attack(GameAssets.Hash(strike.Kind), strike.Kind, strike.Reaction, "Dodge", strike.Damage, strike.Style, Approach.Step, strike.Apart, strike.Radius, 3.5f, false,
                new Cue(AnyWay, strike.Button, 3, strike.Near, strike.Far, 0f, 3f, 0, After(strike.After)));
            table.Add(blow);
            if (strike.Alone) table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Near = 0f, Far = 1000f, High = 1000f } });
        }
        foreach (var (kind, push) in Dodges)
            table.Add(new Attack(GameAssets.Hash(kind), kind, "", "", 0f, Style.Pose, Approach.None, 0f, 0.3f, 2f, false, new Cue(push, Jump, kind == Vaults ? 3 : MoveTree.Anybody, 0f, kind == Vaults ? 5f : 1000f, 0f, 1000f, 0, After([.. Any.Except(Still), .. Mending]))));
        return table;
    }

    private static Tuning Learned(byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var tuning = HeroData.ReadTuning(table, names);
        foreach (string never in new[] { "wallrun", "wall_run", "web_tie", "web_yank", "super_jump", "swing", "dodge_web" }) tuning["loco_allow_" + never] = 0f;
        foreach (string always in new[] { "crawl", "web_splat", "web_zip" }) tuning["loco_allow_" + always] = 1f;
        (tuning["jump_run_height"], tuning["jump_run_distance"]) = (3.4f, 11f);
        (tuning["jump_wall_crawl_height"], tuning["jump_wall_crawl_distance"], tuning["jump_wall_idle_height"], tuning["jump_wall_idle_distance"]) = (4.5f, 13f, 4.5f, 11f);
        (tuning["has_dive_fall"], tuning["always_apply_subdue"]) = (0f, 1f);
        return tuning;
    }

    private static SoundTable Voice(GameAssets assets, byte[] entity, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["V02_WOLVERINE", "V02_WOLVERINE_EN", "STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        string[] Takes(string group, int many) => [.. Enumerable.Range(1, many).Select(i => $"WOL_{group}_{i}")];
        string[] Lines(params string[] lines) => Array.ConvertAll(lines, line => "V02_01GP" + line);
        foreach (var (groups, samples) in new[]
        {
            ("exert_big exert_long", Takes("Exert_Large", 3)), ("exert_jump", Takes("Exert", 3)), ("hit exert_pain exert_hit biped_physics_start", Takes("Pain", 6)), ("punch_blocked", ["WOL_Block"]),
            ("threat", Lines("08_WOL_ComeOn01", "13_WOL_BubIAmTheB02", "14_WOL_SeeTheseCl02", "15_WOL_BadIdeaBub01", "18_WOL_BubYouHave02", "19_WOL_IveHadJust02")), ("rage", Lines("22_WOL_WellNowImG", "11_WOL_Grrr", "12_WOL_Yyagghh")),
            ("gloat", Lines("23_WOL_IllGiveYo", "03_WOL_ICanGarund03", "24_WOL_WhatsItGon")), ("scold", Lines("17_WOL_TheHellAre02", "16_WOL_WhatKindOf03", "20_WOL_WhatTheOo02"))
        })
            foreach (string group in groups.Split(' ')) sounds.Add(group, samples);
        return sounds;
    }
}
