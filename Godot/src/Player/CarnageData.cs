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

internal static class CarnageData
{
    internal const string Name = "CARNAGE", Idle = "cng_idl";
    private const string Elder = "VENOM", Teacher = "ULTIMATE_SPIDERMAN", Path = "vententaslamcng", Prefix = "carnage_";
    private const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND";
    private const uint Soft = 0x40, Steered = 0x20A, Drawn = 0x1F0;
    private const float End = 99f, Hz = 1f / 30f;

    private readonly record struct Piece(string State, string Clip, float From = 0f, float To = End, bool Round = false, float Speed = 1f, float[]? Beats = null, (float At, string Type, string Actor, string Args)[]? Marks = null, bool Bare = false, float Rise = 0f, bool Back = false);

    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", RightFoot = "BIP01 R FOOT", Hips = "BIP01 PELVIS";

    private static readonly Piece[] Pieces =
    [
        new("idle", Idle, Round: true), new("Idle_No_Blend", Idle, Round: true), new("unconscious_to_idle", Idle, Round: true), new("Crawl_to_Idle", Idle, Round: true),
        new("ReactionRecoverCode", Idle, Round: true), new("ReactionRecoverAlsQuick", Idle, Round: true), new("ReactionRecoverAlsLong", Idle, Round: true), new("ReactionRecoverPhysics", Idle, Round: true),
        new("Fidget1", "cng_angry1"), new("Fidget2", "cng_angry3"), new("Walk", "cng_walk", Round: true), new("RUN", "cng_run", Round: true),
        new("JumpLaunch", "cng_jmplch2fly", 0.067f, 0.367f), new("JumpToFly", "cng_jmplch2fly", 0.367f), new("JumpToFlyNoBlend", "cng_jmplch2fly", 0.367f), new("CrawlToAir", "cng_jmplch2fly", 0.367f),
        new("JumpFly", "cng_jmpfly", Round: true), new("CombatFall", "cng_jmpfly", Round: true), new("CombatFallDelay", "cng_jmpfly", Round: true), new("falling_state", "cng_jmpfly", Round: true),
        new("SuperJumpLaunch", "cng_jmpprelch", 0.43f, Speed: 0.7f, Marks: [(0.18f, "SOUND_GROUP", "FAKEROOT", "jump_launch")]), new("BigJumpToFly", "cng_jmplch2fly"),
        new("BigJumpFly", "cng_jmpfly", Round: true), new("CrawlBigJumpFly", "cng_jmpfly", Round: true),
        new("SoftJmpLand", "cng_jmplnd", 0.1f, 0.333f), new("SoftJmpLandToIdle", "cng_jmplnd", 0.333f), new("SoftJmpLandToRun", "cng_jmplnd", 0.5f, 0.7f), new("StdJumpLandToRun", "cng_jmplnd", 0.5f, 0.7f),
        new("BigJmpLand", "cng_jmplnd", 0.1f), new("BigJmpLandToSlide", "cng_jmplnd", 0.1f, 0.4f), new("BigJmpLandToRun", "cng_jmplnd", 0.5f, 0.7f),
        new("ZipJumpPull", "cng_ziplch"), new("IdleZipLineToFly", "cng_ziplch2fly"),
        new("CombatJump", "cng_jmplch2fly", 0f, 0.167f, Rise: 2.2f), new("CombatJumpDelay", "cng_jmplch2fly", 0f, 0.167f, Rise: 2.2f), new("LocoCombatJump", "cng_jmplch2fly", 0f, 0.167f, Rise: 2.2f), new("LocoCombatJumpDelay", "cng_jmplch2fly", 0f, 0.167f, Rise: 2.2f),
        new("shocked_state", "cng_angry2", Round: true), new("electro_eject_state", "cng_bigejectven"),
        new("CrawlClaw", "cng_jmpkickmiss", 0.1f, Beats: [0.7f, 0.85f]), new("CrawlTentacle", "cng_tentwhiphigh", Beats: [0.6f, 0.75f]),
        new("d_slash_1_state", "cng_doubleslash1", 0.1f, Beats: [0.267f, 0.3f, 0.333f, 0.367f]), new("d_slash_2_state", "cng_doubleslash2", Beats: [0.3f, 0.367f, 0.433f, 0.5f, 0.6f, 0.7f]),
        new("Slash_8m_R1_state", "cng_slashrt4m", 0.1f, Beats: [0.333f, 0.4f, 0.467f], Marks: [(0.167f, "ATTACK", RightHand, "")]),
        new("Slash_8m_L2_state", "cng_slashlt6m", Beats: [0.433f, 0.5f, 0.6f, 0.7f, 0.8f], Marks: [(0.2f, "ATTACK", LeftHand, "")]),
        new("Leap_Slash_Forward_State", "cng_jmpattkleap", 0.05f, Beats: [0.6f, 0.7f], Marks: [(0.3f, "ATTACK", RightHand, "")], Bare: true), new("Leap_Slash_Forward_Attack_State", "cng_jmpattkhit", Beats: [0.6f, 0.7f, 0.8f, 0.9f]),
        new("Leap_Slash_Left_1_State", "cng_attack2lt_1", 0.1f), new("Leap_Slash_Left_2_State", "cng_attack2lt_2", Beats: [0.7f, 0.8f, 0.9f, 1f], Marks: [(0.2f, "ATTACK", LeftHand, "")], Bare: true),
        new("Leap_Slash_Right_1_State", "cng_attack2rt_1", 0.1f), new("Leap_Slash_Right_2_State", "cng_attack2rt_2", 0f, 1.4f, Beats: [0.7f, 0.8f, 0.9f, 1f, 1.2f], Marks: [(0.2f, "ATTACK", RightHand, "")], Bare: true),
        new("knock_back_kick_state", "cng_knockbkkickleap", 0.1f, Beats: [1f, 1.15f, 1.3f]), new("knock_back_kick_Succeed_state", "cng_knockbkkickhit", Beats: [0.7f, 0.85f, 1f]),
        new("Tentacle_Whip_1", "cng_tentwhiprt", 0.1f, Beats: [0.5f, 0.567f, 0.633f, 0.7f, 0.8f]), new("Tentacle_Whip_2", "cng_tentwhiplt", 0.15f, Beats: [0.5f, 0.6f, 0.7f, 0.8f, 0.95f]),
        new("Tentacle_Whip_high", "cng_tentwhiphigh", Beats: [0.567f, 0.667f, 0.767f]), new("Tentacle_Whip_2_Hold", "cng_tentwhiphold", Round: true),
        new("tentacle_blast", "cng_tentacleblast", 0.08f, Beats: [0.4f, 0.467f, 0.533f]),
        new("To_Tentacle_Burst_Charge_state", "cng_idl2angry2", Speed: 1.4f, Bare: true), new("Tentacle_Burst_Charge_Idle_state", "cng_angry2", Round: true, Bare: true),
        new("Tentacle_Burst_Fire_state", "cng_burst", 0.45f, Beats: [1.1f, 1.2f, 1.3f]),
        new("webzip_Kick_state", "cng_jmpkickmiss", Beats: [0.8f, 0.9f], Marks: [(0.333f, "ATTACK", RightFoot, "")], Bare: true), new("webzip_Kick_Succeed_state", "cng_jmpkickhit", 0f, 1.2f, Beats: [0.7f, 0.85f, 1f]),
        new("dodge_left_state", "cng_dodgelt", Beats: [0.433f, 0.5f, 0.567f]), new("dodge_right_state", "cng_dodgert", Beats: [0.433f, 0.5f, 0.567f]), new("jump_over_state", "cng_jumpover", 0.1f, Beats: [0.8f, 0.9f]),
        new("Healing_State", "cng_heal", Round: true),
        new(Carnage.Snares, "cng_tentacleblast", 0.08f, Bare: true), new(Carnage.Yanks, "cng_yank", 0.3f, 1.5f, Bare: true), new(Carnage.Pounds, "cng_tentwhiphigh", Bare: true), new(Carnage.Hurls, "cng_tentwhiplt", 0.1f, 1.2f, Bare: true),
        new(Carnage.Feasts, "cng_angry3", 0.55f, 0.95f, Round: true, Speed: 0.8f, Back: true), new(Carnage.Spits, "cng_tentwhiphigh", 0.1f, Bare: true),
        new(Carnage.Slams, "cng_tentaslam", Carnage.SlamFrom, 3.4f, Bare: true), new(Carnage.Dives, "cng_jmp2_smash", 0.05f), new(Carnage.Smashes, "cng_jmplndsmash", 0.067f),
        new("Prep_Throw_Prop_State", "cng_tentacleblast", 0.08f, 0.5f, Marks: [(0.3f, "ANIM_ACTION", RightHand, ""), (0.22f, "SOUND_GROUP", "FAKEROOT", "ven_grab_car")], Bare: true)
    ];

    private static readonly Dictionary<string, string> Taught = new()
    {
        ["Big_Crawl"] = "usmfall2wall", ["knock_back_start_state"] = "usmknockdwfd5m", ["knock_back_end_state"] = "usmdownbk", ["KnockDownStart"] = "usmphysics_fly", ["KnockDownLoop"] = "usmphysics_fly", ["Thrown"] = "usmphysics_fly",
        ["grapple_thrown"] = "usmphysics_fly", ["Enter_Prop_Physics_State"] = "usmknockdwfd5m", ["SuperWallJumpPreLaunch"] = "usmcrltight2crch", ["InstantSuperWallJumpLaunch"] = "usmcrwl2bounce", ["InstantSuperWallJumpLaunch_no_blend"] = "usmcrwl2bounce",
        ["CrawlUp2Rdy2Fly4Claw"] = "usmcrwl2bounce", ["CrawlDown2Rdy2Fly4Claw"] = "usmcrwl2bouncedw", ["CrawlRight2Rdy2Fly4Claw"] = "usmcrwl2bouncert", ["CrawlLeft2Rdy2Fly4Claw"] = "usmcrwl2bouncelt",
        ["CrawlUp2Rdy2Fly4Tentacle"] = "usmcrwl2bounce", ["CrawlDown2Rdy2Fly4Tentacle"] = "usmcrwl2bouncedw", ["CrawlRight2Rdy2Fly4Tentacle"] = "usmcrwl2bouncert", ["CrawlLeft2Rdy2Fly4Tentacle"] = "usmcrwl2bouncelt"
    };
    private static readonly string[] Shared = ["CrawlToZip", "FallZipJump", "Jump_Off_Wall_Left_State", "Jump_Off_Wall_Right_State", "JumpRelease", "LaunchDoubleJump", "fall_subdued", "lie_subdued", "lie_subdued_ragdoll", "knock_back_sm_start_state", "knock_back_sm_end_state"];
    private static readonly string[] Hurt = ["VenHitFd", "VenSmHitFd", "VenSmHitRt", "VenSmHitLt", "VenHitStpBk", "VenFootPlant"];
    private const string Struck = "cng_hitfd", Rises = "cng_getupbk", RisesOf = "VenGetUpBk";
    private const float Scuttles = 1.35f, Turns = 1.15f;

    internal readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius, Approach Approach = Approach.Step, Style Style = Style.Blow,
        uint Push = AnyWay, bool Alone = false, bool Only = false);

    private const uint AnyWay = 0x7FA00000, Ahead = 0x60000000, ToRight = 0x06000000, ToLeft = 0x01800000;
    private const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    internal const uint KeepsKick = 0x80000, Blasts = 0x20000;
    private const uint HeldKick = 0x80, Shot = 0x400;
    internal const string Slash1 = "Slash_Double_1", Slash2 = "Slash_Double_2", Slash3 = "Slash_8m_R1", Slash4 = "Slash_8m_L2", Leap = "Leap_Slash_Forward", LeapLeft = "Leap_Slash_Left", LeapRight = "Leap_Slash_Right", Boot = "Knock_Back_Kick",
        Whip1 = "Tentacle_Whip_1", Whip2 = "Tentacle_Whip_2", Whip3 = "Tentacle_Whip_high", Waits = "Tentacle_Whip_2_Hold", Charge = "Tentacle_Burst_Charge", Burst = "Tentacle_Burst_Fire", Blast = "tentacle_blast", Flying = "webzip_kick",
        DodgesLeft = "dodge_left", DodgesRight = "dodge_right", Over = "jump_over", Heals = "healing";
    private static readonly string[] Claws = [Slash1, Slash2, Slash3, Slash4, Leap, LeapLeft, LeapRight, Boot], Whips = [Whip1, Whip2, Whip3, Blast, Burst], Ends = [Slash4, Leap, LeapLeft, LeapRight, Boot, Whip3, Burst, Blast, Flying, DodgesLeft, DodgesRight, Over];
    private static readonly string[] Fresh = [Foot, Landing, .. Ends], Aloft = ["Jump_In_Air", "Jump_Launch", "Super_Jump_Launch", "Jump_Off_Wall_Fly", "Jump_Double", "WEB_ZIP", "Crawl_Big_Jump_To_Normal_Big_Jump_Fly"];
    internal const float Frail = 120f, Fiercer = 1.2f;
    private const float Reach = 4.2f, Leaps = 11f, Whipped = 9.5f;

    internal static readonly Strike[] Strikes =
    [
        new(Slash1, Punch, [.. Fresh, Whip1, Whip2], 0f, Reach, 10f, "Wounded_Big_Left", 1.15f, 0.75f, Alone: true),
        new(Slash2, Punch, [Slash1], 0f, Reach, 10f, "Wounded_Big_Right", 1.15f, 0.75f, Alone: true),
        new(Slash3, Punch, [Slash2], 0f, Reach + 1f, 10f, "Wounded_Big_Left", 1.2f, 0.75f, Alone: true),
        new(Slash4, Punch, [Slash3], 0f, Reach + 1f, 10f, "Knock_Down_Blow", 1.2f, 0.75f, Alone: true, Style: Style.Heavy),
        new(Leap, Punch, Fresh, Reach, Leaps, 10f, "Knock_Down_Blow", 0.9f, 0.6f, Style: Style.Heavy),
        new(LeapLeft, Punch, [Foot, .. Claws, .. Whips], 1.2f, 7f, 10f, "Knock_Down_Blow", 0.9f, 1f, Push: ToLeft, Style: Style.Heavy),
        new(LeapRight, Punch, [Foot, .. Claws, .. Whips], 1.2f, 7f, 10f, "Knock_Down_Blow", 0.9f, 1f, Push: ToRight, Style: Style.Heavy),
        new(Boot, Kick, [Slash1, Slash2, Slash3], 0f, 7f, 15f, "Knock_Down_Blow", 1.4f, 0.75f, Alone: true, Style: Style.Heavy),
        new(Whip1, Kick, Fresh, 0f, Whipped, 6f, "Slap_Left", 0f, 0.9f, Approach.Aim, Alone: true),
        new(Whip2, Kick, [Whip1], 0f, Whipped, 6f, "Slap_Right", 0f, 0.9f, Approach.Aim, Alone: true),
        new(Whip3, Kick, [Whip2], 0f, Whipped, 8f, "Slap_Down", 0f, 1f, Approach.Aim, Alone: true),
        new(Waits, HeldKick, [Whip1, Whip2, Whip3, Foot, Landing], 0f, 1000f, 1.1f, "", 0f, 0.3f, Approach.Aim, Style.Timed, Alone: true, Only: true),
        new(Charge, HeldKick, [Waits], 0f, 1000f, 8f, "", 0f, 0.3f, Approach.None, Style.Timed, Alone: true, Only: true),
        new(Blast, Shot, [Foot, Landing, .. Claws, .. Whips], 0f, 14f, 8f, "Knock_Down_Blow", 0f, 0.75f, Approach.Aim, Style.Heavy, Alone: true),
        new(Flying, Kick, Aloft, 0f, 16f, 10f, "Knock_Down_Blow", 1f, 0.9f, Approach.Leap, Style.Heavy, Alone: true)
    ];

    internal static readonly (string Kind, uint Push, float Share)[] Dodges = [(DodgesLeft, ToLeft, 0.7f), (DodgesRight, ToRight, 0.7f), (Over, Ahead, 0.55f)];
    private const float Hurdled = 5.5f;

    private static Attack Untimed(string kind, string reaction, float damage, Style style, float radius, int wants = MoveTree.Nobody, Approach approach = Approach.None) =>
        new(GameAssets.Hash(kind), kind, reaction, "Dodge", damage, style, approach, 0f, radius, 3.5f, false, new Cue(0u, 0u, wants, 0f, 1000f, 0f, 1000f, 0, []));

    internal static readonly Attack Bursting = Untimed(Burst, "Knock_Down_Blow", 16f, Style.Heavy, 1.1f), Mending = Untimed(Heals, "", 60f, Style.Timed, 0.3f);
    private static readonly Attack Lashes = Untimed(Whip2, "Knock_Down_Blow", 14f * Fiercer, Style.Heavy, 1.2f), Aims = Untimed(Whip2, "Knock_Down_Blow", 14f * Fiercer, Style.Heavy, 1.2f, 3, Approach.Aim);
    internal static Attack Lashing(bool aimed) => aimed ? Aims : Lashes;
    private static readonly string[] Combos = [.. Strikes.Select(s => s.Kind).Distinct(), DodgesLeft, DodgesRight, Over];

    private readonly record struct Known(string State, uint Kind, uint Clip, uint Flags, uint Way);

    private static List<Known> Read(byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var found = new List<Known>();
        for (int at = 0; at <= data.Length - 88; at += 4)
            if (Word(at) == 0x212 && names.TryGetValue(Word(at + 4), out var state) && names.ContainsKey(Word(at + 8))) found.Add(new(state, Word(at + 8), Word(at + 20), Word(at + 12) & 0xFFFF, Word(at + 84)));
        return found;
    }

    internal static Carnage Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Carnage.Pack), elder = Pack(Elder), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Carnage.Scene).Instantiate<Carnage>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library, extraClips: $"{Elder}:{Path}") is not Skeleton3D rig || library == null || !library.HasAnimation(Idle)) throw new InvalidDataException("Carnage has no clips.");
            visual.AddChild(rig);
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = HeroData.ReadMotion(home.Children.First(e => e.Type == 1).ReadBytes(16 << 20), library, clips, names);

            byte[] manners = Resource(elder, 3, Elder).ReadBytes(4 << 20), tricks = Resource(home, 3, Name).ReadBytes(4 << 20), lessons = Resource(school, 3, Teacher).ReadBytes(4 << 20);
            var (first, own, taught) = (Read(manners, names), Read(tricks, names), Read(lessons, names));

            var moves = new AnimationLibrary();
            if (library.HasAnimation("RESET")) moves.AddAnimation("RESET", library.GetAnimation("RESET"));
            var states = new Map();
            var signals = new Dictionary<string, ClipSignal[]>();
            var (kinds, flags, ways, skips) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, float>());
            var bare = new HashSet<string>();
            foreach (var known in first.Concat(own.Where(o => !first.Exists(f => f.State == o.State))))
                (kinds[known.State], flags[known.State], ways[known.State]) = (known.Kind, known.Flags, known.Way);

            foreach (var piece in Pieces)
            {
                var source = library.GetAnimation(piece.Clip);
                float from = piece.From, to = MathF.Min(piece.To, (float)source.Length);
                Put(piece.State, piece.Back ? ClipWork.Sway(source, from, to, piece.Speed) : ClipWork.Cut(source, from, to, piece.Round, piece.Speed), [.. Slice(heard.GetValueOrDefault(piece.Clip, []), from, to, piece.Speed, piece)]);
                if (!kinds.ContainsKey(piece.State)) (kinds[piece.State], flags[piece.State], ways[piece.State]) = (GameAssets.Hash(piece.State), Soft, Steered);
            }
            foreach (var piece in Pieces.Where(p => p.Rise > 0f)) RootPath.Rise(moves.GetAnimation(Prefix + piece.State), piece.Rise);
            foreach (var known in first)
                if (names.TryGetValue(known.Clip, out var clip) && !states.ContainsKey(known.State) && (Array.IndexOf(Hurt, clip) >= 0 ? Struck : clip == RisesOf ? Rises : null) is { } mine) Share(known.State, mine);
            foreach (var (state, clip, marks) in Lifts(library)) Put(state, clip, [.. marks.Select(s => new ClipSignal(s.At, s.Type, s.Actor, s.Args.Length > 0 ? s.Args.Split(',') : []))]);

            var teacher = Resource(school, 21, Teacher);
            if (assets.School(teacher) is not (var theirs, var frame)) throw new InvalidDataException("Nobody teaches him to climb.");
            try
            {
                var lesson = new ClipWork.Lesson(frame, rig);
                var known = theirs.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
                var said = HeroData.ReadMotion(Resource(school, 1, Teacher).ReadBytes(16 << 20), theirs, known, names);
                var scratches = Scratches(assets, elder, first, names);
                uint crawls = GameAssets.Hash("Crawling"), rounds = GameAssets.Hash("crawl_transition");
                var learned = new Dictionary<(string, float), string>();
                var (_, late) = HeroData.ReadWays(lessons, names);
                foreach (var state in first)
                {
                    string? clip = Taught.GetValueOrDefault(state.State);
                    if (clip == null && (state.Kind == crawls || state.Kind == rounds || Array.IndexOf(Shared, state.State) >= 0))
                        clip = taught.Where(t => t.State == state.State && known.ContainsKey(t.Clip)).Select(t => known[t.Clip]).FirstOrDefault();
                    if (clip == null || states.ContainsKey(state.State) || !theirs.HasAnimation(clip)) continue;
                    float speed = state.Kind == crawls && state.State is not ("Air_To_Crawl" or "Big_Crawl" or "Zip_to_Crawl") ? Scuttles : state.Kind == rounds ? Turns : 1f;
                    if (!learned.TryGetValue((clip, speed), out var made))
                    {
                        learned[(clip, speed)] = made = Prefix + state.State;
                        var moved = lesson.Learn(theirs.GetAnimation(clip), speed);
                        var marks = Slice(said.GetValueOrDefault(clip, []), 0f, End, speed, default).ToList();
                        if (scratches.GetValueOrDefault(state.State) is { } claws) marks.AddRange(claws.Select(c => c with { Time = c.Time * (float)moved.Length }));
                        moves.AddAnimation(made, moved);
                        Mark(moved, signals[made] = [.. marks.OrderBy(m => m.Time)]);
                        bare.Add(made);
                    }
                    states[state.State] = made;
                    if (late.TryGetValue(state.State, out float skip)) skips[state.State] = skip / speed;
                }
            }
            finally { frame.Free(); }

            Free("d_slash_1_state", "Leap_Slash_Left_1_State", "Leap_Slash_Right_1_State", "tentacle_whip_charge_state", "To_Tentacle_Burst_Charge_state", "Tentacle_Burst_Charge_Idle_state", "Tentacle_Slam_state");
            foreach (var strike in Strikes)
                if (strike.Approach is Approach.Step or Approach.Leap or Approach.Aim)
                    foreach (string state in kinds.Where(k => k.Value == GameAssets.Hash(strike.Kind)).Select(k => k.Key).ToArray())
                        if (state is not ("Leap_Slash_Forward_Attack_State" or "knock_back_kick_Succeed_state" or "webzip_Kick_Succeed_state")) ways[state] = Drawn;
            (ways["CrawlClaw"], ways["CrawlTentacle"]) = (Drawn, Drawn);
            foreach (var (kind, _, share) in Dodges)
                foreach (string state in kinds.Where(k => k.Value == GameAssets.Hash(kind)).Select(k => k.Key)) RootPath.Reach(moves.GetAnimation(Prefix + state), share);
            RootPath.Reach(moves.GetAnimation(Prefix + "knock_back_kick_state"), 0.45f);

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);

            var tuning = Resource(elder, 56, Elder).ReadBytes(1 << 20);
            (body.States, body.Kinds, body.Ways, body.Skips) = (states, kinds, ways, skips);
            body.Repertoire = Table(Attack.Read(tuning, names));
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            (body.Unfelt, body.Limps) = (Attack.Unfelt(tuning, names), Fall.States(manners, names));
            body.Logic = new MoveRules(manners, names).With(new MoveRules(tricks, names), known => !first.Exists(f => GameAssets.Hash(f.State) == known) && own.Exists(o => GameAssets.Hash(o.State) == known || o.Kind == known));
            body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.14f, ["Fidget2"] = 0.14f, ["idle"] = 0.72f };
            body.Tuning = HeroData.ReadTuning(tuning, names);

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20), other = Resource(elder, 4, Elder).ReadBytes(16 << 20);
            body.Health.Refill(Frail);
            body.Impacts = new(Resource(home, 4, Name), entity);
            var sounds = Voice(assets, other, entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = sounds });
            VenomData.Configure(body, assets, Resource(elder, 21, Elder), sounds);
            CarnageWisps.Grow(rig, assets, model, bone => Carnage.Stance(library.GetAnimation(Idle), rig, bone, 0f));
            body.Limbs(rig, library.GetAnimation(Idle), bare, RootPath.Of(library.HasAnimation(Path) ? library.GetAnimation(Path) : null));
            sounds.Preload(signals.Values.SelectMany(c => c).Where(e => e.Is("SOUND_GROUP") || e.Is("SAY_SOUND_GROUP") || e.Is("ATTACK_WHOOSH_SOUND")).Select(e => e.Arg(0)).Where(n => n != ""));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;

            void Put(string state, Animation clip, ClipSignal[] marks)
            {
                string made = Prefix + state;
                moves.AddAnimation(made, clip);
                signals[made] = marks;
                states[state] = made;
                Mark(clip, marks);
            }

            void Share(string state, string clip)
            {
                string made = Prefix + clip;
                if (!moves.HasAnimation(made))
                {
                    var copy = ClipWork.Cut(library!.GetAnimation(clip), 0f, End);
                    moves.AddAnimation(made, copy);
                    Mark(copy, signals[made] = heard.GetValueOrDefault(clip, []));
                }
                states[state] = made;
            }

            void Free(params string[] stiff)
            {
                foreach (string state in stiff) flags[state] = Soft;
            }
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static IEnumerable<ClipSignal> Slice(ClipSignal[] all, float from, float to, float speed, Piece piece)
    {
        bool own = piece.Marks != null && Array.Exists(piece.Marks, m => m.Type == "ATTACK");
        foreach (var signal in all)
            if (signal.Time >= from - 0.001f && signal.Time <= to + 0.001f && !(piece.Bare && Hits(signal)) && !(own && signal.Is("ATTACK")))
                yield return signal with { Time = MathF.Max(0f, signal.Time - from) / speed };
        foreach (var (at, type, actor, args) in piece.Marks ?? []) yield return new ClipSignal(at, type, actor, args.Length > 0 ? args.Split(',') : []);
        foreach (float beat in piece.Beats ?? []) yield return new ClipSignal(beat, "CMBT_CHAIN", "FAKEROOT", []);
        if (piece.State != null && piece.State.StartsWith("Leap_Slash", StringComparison.Ordinal) && piece.Marks != null)
            foreach (string hand in new[] { LeftHand, RightHand })
            {
                yield return new ClipSignal(0.1f, "ATTACK_BEGIN", hand, []);
                yield return new ClipSignal(0.42f, "ATTACK_END", hand, []);
            }
    }

    private static bool Hits(ClipSignal signal) => signal.Is("ATTACK") || signal.Is("ATTACK_BEGIN") || signal.Is("ATTACK_END") || signal.Is("GRAB_START") || signal.Is("GRAB_END");

    private static void Mark(Animation clip, ClipSignal[] signals)
    {
        foreach (var (type, key) in new[] { ("ANIM_ACTION", "action_times"), ("ATTACK", "attack_times"), ("CMBT_CHAIN", "chain_times") })
        {
            float[] times = [.. signals.Where(e => e.Is(type)).Select(e => e.Time).Distinct().Order()];
            if (times.Length > 0) clip.SetMeta(key, times);
            else if (clip.HasMeta(key)) clip.RemoveMeta(key);
        }
    }

    private static IEnumerable<(string State, Animation Clip, (float At, string Type, string Actor, string Args)[] Marks)> Lifts(AnimationLibrary library)
    {
        Animation Part(string clip, float from, float to, float speed = 1f) => ClipWork.Cut(library.GetAnimation(clip), from, to, false, speed);
        foreach (var (state, rises, waits, sound) in new[] { ("Throw_Prop_Slow", 1f, true, "car_in_air_slow"), ("Throw_Prop_Fast", 1.7f, false, "car_in_air_fast") })
        {
            Animation up = Part("cng_idl2angry2", 0f, End, rises), over = Part("cng_tentwhiphigh", 0f, End);
            var whole = waits ? ClipWork.Join(false, up, Part("cng_angry2", 0f, End), over) : ClipWork.Join(false, up, over);
            float goes = (float)(whole.Length - over.Length) + Carnage.Lets;
            yield return (state, whole, [(0.05f, "SAY_SOUND_GROUP", "FAKEROOT", "exert_attack,INTERRUPT_LEQUAL,LOW"), (0.1f, "SOUND_GROUP", "FAKEROOT", "tent_med"), (goes - 0.1f, "SAY_SOUND_GROUP", "FAKEROOT", "exert_long,INTERRUPT_LEQUAL,LOW"),
                (goes - 0.05f, "SOUND_GROUP", "FAKEROOT", "ven_throw_car"), (goes, "ANIM_ACTION", RightHand, ""), (goes + 0.05f, "SOUND_GROUP", "FAKEROOT", sound)]);
        }
    }

    private static Dictionary<string, ClipSignal[]> Scratches(GameAssets assets, GameEntry elder, List<Known> states, IReadOnlyDictionary<uint, string> names)
    {
        var found = new Dictionary<string, ClipSignal[]>();
        if (elder.Children.FirstOrDefault(e => e.Type == 1 && e.Hash == GameAssets.Hash(Elder)) is not { } pages) return found;
        var marks = HeroData.Shares(pages.ReadBytes(16 << 20), names, "FX_SMALL");
        foreach (var known in states)
            if (marks.TryGetValue(known.Clip, out var some) && names[known.Kind] is "Crawling" or "crawl_transition") found[known.State] = [.. some.Where(s => s.Actor.EndsWith(" HAND", StringComparison.OrdinalIgnoreCase))];
        return found;
    }

    private static List<Attack> Table(List<Attack> venom)
    {
        var table = new List<Attack>();
        Link[] After(string[] kinds) => Array.ConvertAll(kinds, kind => new Link(GameAssets.Hash(kind), Timed(kind), Timed(kind) ? -1f : 0f, 3f));
        foreach (var strike in Strikes)
        {
            var blow = new Attack(GameAssets.Hash(strike.Kind), strike.Kind, strike.Reaction, "Dodge", strike.Style == Style.Timed ? strike.Damage : strike.Damage * Fiercer, strike.Style, strike.Approach, strike.Apart, strike.Radius, strike.Approach == Approach.Leap ? 5f : 3.5f, false,
                new Cue(strike.Push, strike.Button, 3, strike.Near, strike.Far, strike.Approach == Approach.Leap ? -20f : 0f, strike.Approach == Approach.Leap ? 20f : 3f, 0, After(strike.After))) { Rise = strike.Approach == Approach.Leap ? 0.2f : 0f };
            if (!strike.Only) table.Add(blow);
            if (strike.Alone) table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Near = 0f, Far = 1000f, Low = 0f, High = 1000f } });
        }
        foreach (var (kind, push, _) in Dodges)
            table.Add(new Attack(GameAssets.Hash(kind), kind, "", "", 0f, Style.Pose, Approach.None, 0f, 0.3f, 2f, false, new Cue(push, Jump, kind == Over ? 3 : MoveTree.Anybody, 0f, kind == Over ? Hurdled : 1000f, 0f, 1000f, 0, After([Foot, Landing, .. Combos]))));
        string[] kept = ["Combat_Jump", "Loco_Combat_Jump", "Crawl_2_Flying_Claw", "Crawl_2_Flying_Tent"];
        foreach (var old in venom.Where(a => kept.Contains(a.Name)))
            table.Add(old.Name is "Combat_Jump" or "Loco_Combat_Jump" ? old with { Cue = old.Cue with { After = After([.. Combos, Burst]) } } : old.Name.StartsWith("Crawl", StringComparison.Ordinal) ? old with { Damage = old.Damage * Fiercer, Radius = 1f, Apart = 1f, Slack = 5f } : old);
        return table;
    }

    private static bool Timed(string kind) => Array.IndexOf(Combos, kind) >= 0 && kind is not (Waits or Charge or DodgesLeft or DodgesRight or Over);

    private static SoundTable Voice(GameAssets assets, byte[] elder, byte[] entity)
    {
        var sounds = new SoundTable(assets, [Elder, "VENOM_EN", "STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(elder);
        sounds.Read(entity);
        string[] Lines(string group, int many) => [.. Enumerable.Range(1, many).Select(i => $"CAR_{group}_{i}")];
        string[] brief = Lines("Exert_Short", 3), lasting = Lines("Exert_Long", 3), hits = Lines("Exert_Attack", 3), hurt = Lines("Exert_Hit", 3), beaten = Lines("Exert_KO", 3), sneers = ["CAR_Taunt_1", .. lasting];
        foreach (var (groups, samples) in new[]
        {
            ("exert_a exert_c exert_feed", hits), ("exert_jump", lasting), ("exert_land exert_w", brief), ("exert_pain biped_physics_start hit pain", hurt), ("ko", beaten), ("roar exert_fed hungry kill_you peter", sneers),
            ("vox_inhale vox_exhale", brief), ("flip leap_long", ["vn_smalljumpwhoosh"]), ("whoosh", Lines("Swipe", 2)), ("zip", ["CAR_Webzip_1"])
        })
            foreach (string group in groups.Split(' ')) sounds.Add(group, samples);
        return sounds;
    }
}
