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

internal static class OfficerData
{
    internal const string Name = "GMU_COP_THIN", Stout = "GMU_COP_FAT", Pack = "CITY_THIN_COP", StoutPack = "CITY_FAT_COP", Idle = "gmu_ctidl", StoutIdle = "gmu_cfidl", Shoots = "GMU_CTAimedGunShoot", Gang = "CITY_FTB_GANG", Extras = "CITY_CARA_COP_ANIM_PACK;CITY_COVER_COP_PACK";
    private const string Acrobat = "CH_VWR_SABLE", Roller = "CH_VWR_SHOCKER", Teacher = "ULTIMATE_SPIDERMAN", Prefix = "officer_";
    private const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "OFFICER_ALOFT", Guard = "OFFICER_GUARD", Parry = "OFFICER_PARRY";
    private const uint Soft = 0x40, Hard = 0x20, Slow = 0x80, Drawn = 0x1F0;
    private const float End = 99f;
    internal const float Hardy = 120f;

    internal const string Guards = "Officer_Guard", Parries = "Officer_Parry", Arrests = "Officer_Arrests", Drives = "Officer_Drives", GetsIn = "Officer_Gets_In", GetsOut = "Officer_Gets_Out",
        RollsLeft = "Officer_Roll_Left", RollsRight = "Officer_Roll_Right", Strafes = "Officer_Strafe_";
    internal static readonly string[] Ways = ["Ahead", "AheadRight", "Right", "BackRight", "Back", "BackLeft", "Left", "AheadLeft"];
    private const string Strike1 = "Officer_Strike_1", Strike2 = "Officer_Strike_2", Strike3 = "Officer_Strike_3", Chop = "Officer_Spin_Chop", Kick1 = "Officer_Kick_1", Kick2 = "Officer_Kick_2",
        Smash = "Officer_Smash", Sweep = "Officer_Sweep", Lunge = "Officer_Lunge", Tosses = "Officer_Toss";

    private enum School { Own, Fists, Boss, Blades, Acrobat, Roller }
    private readonly record struct Piece(string State, string Kind, School From, string Clip, float Start = 0f, float Stop = End, float Speed = 1f, bool Round = false, uint Blend = Soft, float Lands = -1f, string Limb = "", float[]? Beats = null, float Reach = 1f, ClipHeight.Rule High = ClipHeight.Rule.Treads);
    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", LeftFoot = "BIP01 L FOOT", RightFoot = "BIP01 R FOOT", Root = "FAKEROOT";
    private const ClipHeight.Rule Rests = ClipHeight.Rule.Rests;

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, School.Own, Idle, Round: true, Blend: Slow), new("Walk", Foot, School.Own, "gmu_ctwalk", Round: true), new("RUN", Foot, School.Own, "gmu_ctrun", Round: true),
        new("Fidget1", Foot, School.Own, "gmu_ctlost"), new("Fidget2", Foot, School.Own, "gmu_ctidlnm"),
        new(Arrests, Arrests, School.Own, "gmu_ctarrestbk"), new("Officer_Cheers", Foot, School.Own, "gmu_ctcheer"),
        new(Drives, Drives, School.Own, "gss_cara_idl_df", Round: true, High: ClipHeight.Rule.Keeps), new(GetsIn, GetsIn, School.Own, "gss_cara_getin_df", High: ClipHeight.Rule.Keeps), new(GetsOut, GetsOut, School.Own, "gss_cara_getout_df", High: ClipHeight.Rule.Keeps),
        new(Strafes + "Back", Foot, School.Own, "gss_strafebk", Round: true), new(Strafes + "Left", Foot, School.Own, "gss_strafelt", Round: true), new(Strafes + "Right", Foot, School.Own, "gss_strafert", Round: true), new(Strafes + "AheadLeft", Foot, School.Own, "gss_strafefdlt", Round: true),
        new(Strafes + "AheadRight", Foot, School.Own, "gss_strafefdrt", Round: true), new(Strafes + "BackLeft", Foot, School.Own, "gss_strafebklt", Round: true), new(Strafes + "BackRight", Foot, School.Own, "gss_strafebkrt", Round: true), new(Strafes + "Ahead", Foot, School.Own, "gmu_ctwalk", Round: true),
        new("JumpLaunch", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, High: ClipHeight.Rule.Keeps), new("JumpToSwing", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, 0.5f, High: ClipHeight.Rule.Keeps), new("JumpToFly", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Slow, High: Rests),
        new("JumpToFlyNoBlend", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Hard, High: Rests), new("CombatFall", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, High: Rests),
        new("StdJumpLandToIdl", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, High: Rests), new("StdJumpLandToRun", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, 0.55f, High: Rests),
        new(Guards, Guard, School.Fists, "gftbb_block", 0.1f, End, Round: true), new(Parries, Parry, School.Fists, "gftbb_block", 0f, 0.4f),
        new("fall_subdued", "fall_subdued", School.Own, "gss_knockdwfd"), new("lie_subdued", "lie_subdued", School.Own, "gss_lieground", Round: true),

        new(Strike1, Strike1, School.Fists, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.2f, Lands: 0.21f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f]), new(Strike2, Strike2, School.Blades, "gftbl_sweep", 0.55f, 1.6f, 1.35f, Lands: 0.28f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f, 0.55f]),
        new(Strike3, Strike3, School.Fists, "gftbb_tonfuattack2", 0.4f, 1.35f, 1.1f, Lands: 0.24f, Limb: RightHand, Beats: [0.38f, 0.45f, 0.53f]), new(Chop, Chop, School.Boss, "gftboss_spinchop", 0.38f, End, 1.15f, Lands: 0.37f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]),
        new(Kick1, Kick1, School.Acrobat, "ss_kick1", 0.08f, Lands: 0.25f, Limb: RightFoot, Beats: [0.4f, 0.47f, 0.55f]), new(Kick2, Kick2, School.Acrobat, "ss_kcksider", 0.47f, 1.4f, 1.1f, Lands: 0.23f, Limb: RightFoot, Beats: [0.4f, 0.5f, 0.6f]),
        new(Smash, Smash, School.Boss, "gftboss_punrstab", 0.4f, End, 1.15f, Lands: 0.32f, Limb: RightHand, Beats: [0.55f, 0.65f, 0.75f]),
        new(Sweep, Sweep, School.Blades, "gftbl_sweep", 0.55f, 1.75f, 1.15f, Lands: 0.33f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]), new(Lunge, Lunge, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f, Lands: 0.36f, Limb: RightHand, Beats: [0.6f, 0.7f]),
        new(Tosses, Tosses, School.Acrobat, "ss_defkckthrow", Lands: 0.33f, Limb: RightFoot, Beats: [1.05f, 1.15f]),
        new(RollsLeft, RollsLeft, School.Roller, "sh_rolldodgelt", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f), new(RollsRight, RollsRight, School.Roller, "sh_rolldodgert", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f)
    ];

    private readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius = 0.5f, Style Style = Style.Blow, Approach Approach = Approach.Step, float Away = 0f, float Up = 0f);
    private const uint AnyWay = 0x7FA00000, ToRight = 0x06000000, ToLeft = 0x01800000;
    private const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    private const float Near = 3.2f, Far = 9f;
    private static readonly string[] Dodged = [RollsLeft, RollsRight], Ends = [Chop, Smash, Sweep, Lunge, Tosses], Still = [Foot, Landing, Guard], Fresh = [.. Still, .. Ends, .. Dodged], Links = [Strike1, Strike2, Strike3, Kick1, Kick2];

    private static readonly Strike[] Strikes =
    [
        new(Strike1, Punch, Fresh, 0f, Near, 6f, "Wounded_Left", 1.15f), new(Strike2, Punch, [Strike1], 0f, Near, 6f, "Wounded_Right", 1.15f), new(Strike3, Punch, [Strike2], 0f, Near, 7f, "Wounded_Big_Left", 1.15f),
        new(Chop, Punch, [Strike3], 0f, Near, 12f, "Knock_Down_Blow", 1.2f, 0.8f, Style.Heavy, Away: 7f, Up: 4f),
        new(Kick1, Kick, Fresh, 0f, Near + 0.6f, 6f, "Wounded_Big_Right", 1.25f), new(Kick2, Kick, [Kick1], 0f, Near + 0.6f, 8f, "Knock_Down_Blow", 1.3f, 0.5f, Style.Heavy, Away: 6f, Up: 3f),
        new(Smash, Kick, [Strike1, Strike2, Strike3], 0f, Near, 11f, "Knock_Down_Blow", 1.2f, 0.7f, Style.Heavy, Away: 3f, Up: 5f), new(Sweep, Punch, [Kick1], 0f, Near + 0.6f, 11f, "Knock_Down_Blow", 1.3f, 1f, Style.Heavy, Away: 7f, Up: 3f),
        new(Lunge, Punch, Fresh, Near, Far, 9f, "Knock_Down_Blow", 1.3f, 0.6f, Style.Heavy, Away: 6f, Up: 3f),
        new(Tosses, Grab, [.. Fresh, .. Links], 0f, Near, 10f, "Knock_Down_Blow", 0.85f, 0.5f, Style.Heavy, Away: -5.5f, Up: 6f),
        new(Chop, Punch, [Parry], 0f, 5f, 14f, "Knock_Down_Blow", 1.2f, 0.9f, Style.Heavy, Away: 8f, Up: 4f), new(Smash, Kick, [Parry], 0f, 5f, 14f, "Knock_Down_Blow", 1.2f, 0.8f, Style.Heavy, Away: 4f, Up: 6f)
    ];

    private static readonly (string Kind, uint Push)[] Dodges = [(RollsLeft, ToLeft), (RollsRight, ToRight)];

    internal const int Badge = 1;

    internal static Outfit? Cap(GameAssets assets, GameEntry pack)
    {
        foreach (var entity in pack.Children.Where(e => e.Type == 4 && e.Size > 15000))
            if (Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames) is { } clothes && clothes.Outfits.FirstOrDefault(o => o.Name.StartsWith("cop", StringComparison.OrdinalIgnoreCase)) is { } found) return found;
        return null;
    }

    internal static string Clip(string state) => Prefix + state;

    internal static Vector2? Force(string kind) => Array.Find(Strikes, s => s.Kind == kind) is { Up: > 0f } strike ? new Vector2(strike.Away, strike.Up) : null;

    internal static Officer Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Officer.Pack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Officer.Scene).Instantiate<Officer>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var built, extraClips: Extras, parts: Cap(assets, home)?.Parts) is not Skeleton3D rig || built == null || !built.HasAnimation(Idle)) throw new InvalidDataException("The police officer has no clips.");
            visual.AddChild(rig);
            var library = new AnimationLibrary();
            foreach (var clip in built.GetAnimationList()) library.AddAnimation(clip, (Animation)built.GetAnimation(clip).Duplicate());
            Wardrobe.Dress(rig.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, home, model), Cap(assets, home), Badge);

            float stature = RootPath.Of(library.GetAnimation(Idle))?.Floor(0f) ?? visual.Position.Y;
            var height = new ClipHeight(rig, stature);
            var schools = new Dictionary<School, (AnimationLibrary Clips, Dictionary<string, ClipSignal[]> Heard)> { [School.Own] = (library, Signals(home, library, names)) };
            foreach (var clip in library.GetAnimationList()) if (clip != "RESET" && !clip.ToString().Contains("_cara_")) height.Level(library.GetAnimation(clip), ClipHeight.Rule.Treads);
            foreach (var (which, pack, whose) in new[] { (School.Fists, Gang, "GANG_FTB_BASE"), (School.Boss, Gang, "Gang_FTB_boss"), (School.Blades, Gang, "Gang_FTB_LT"), (School.Acrobat, Acrobat, "sable"), (School.Roller, Roller, "SHOCKER") })
                schools[which] = Learn(assets, Pack(pack), whose, rig, Pieces.Where(p => p.From == which).Select(p => p.Clip).Distinct().ToArray());
            var own = new MoveSet(assets, home, library, Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var signals = new Dictionary<string, ClipSignal[]>(schools[School.Own].Heard);
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var (clip, until, speed) in new[] { ("gss_hitfd", 0.5f, 1.2f), ("gss_hitfd1", 0.55f, 1.2f), ("gss_hitfd2", 0.55f, 1.2f), ("gss_hitfd3", 0.5f, 1.2f), ("gss_tired", 0.15f, 1f) })
            {
                if (!library.HasAnimation(clip)) continue;
                string made = Prefix + "brief_" + clip;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(clip), 0f, until, false, speed));
                foreach (var state in kinds.Keys.Where(s => string.Equals(states[s].AsString(), clip, StringComparison.OrdinalIgnoreCase)).ToArray()) states[state] = made;
            }
            foreach (var piece in Pieces)
            {
                var (clips, heard) = schools[piece.From];
                var clip = ClipWork.Cut(clips.GetAnimation(piece.Clip), piece.Start, piece.Stop, piece.Round, piece.Speed);
                if (piece.From != School.Own) height.Level(clip, piece.High);
                if (piece.High == ClipHeight.Rule.Keeps && !piece.Clip.Contains("_cara_")) RootPath.Level(clip, null, stature);
                if (piece.Reach != 1f) RootPath.Reach(clip, piece.Reach);
                string made = Prefix + piece.State;
                moves.AddAnimation(made, clip);
                ClipMarks.Keep(clip, signals[made] = Marked(piece, heard.GetValueOrDefault(piece.Clip, [])));
                State(piece.State, made, GameAssets.Hash(piece.Kind), piece.Blend, piece.Lands >= 0f ? Drawn : 0u);
            }

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);
            (body.States, body.Kinds, body.Ways) = (states, kinds, ways);
            body.Repertoire = Table();
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            (body.Logic, body.Limps) = (own.Rules, Falls(Fall.States(MoveSet.Named(assets, home, 3, Name)!.ReadBytes(4 << 20), names).ToDictionary(f => f.Key, f => f.Value)));
            body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.08f, ["Fidget2"] = 0.08f, ["idle"] = 0.84f };
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, Name), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20)) });
            (body.Stature, body.Hips) = (stature, $"{rig.Name}:{rig.GetBoneName(0)}");
            body.Equip(assets, home, rig, own, new ShieldEffects(assets), Pack(Gang));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static Dictionary<string, ClipSignal[]> Signals(GameEntry pack, AnimationLibrary library, IReadOnlyDictionary<uint, string> names)
    {
        var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
        var heard = new Dictionary<string, ClipSignal[]>();
        foreach (var pages in pack.Children.Where(e => e.Type == 1))
            foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;
        return heard;
    }

    private static (AnimationLibrary, Dictionary<string, ClipSignal[]>) Learn(GameAssets assets, GameEntry pack, string whose, Skeleton3D rig, string[] wanted)
    {
        var model = pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == GameAssets.Hash(whose)) ?? throw new InvalidDataException("Missing " + whose);
        if (assets.School(model) is not (var theirs, var frame)) throw new InvalidDataException($"Nobody of {whose} teaches the police officer.");
        try
        {
            var lesson = new ClipWork.Lesson(frame, rig);
            var heard = Signals(pack, theirs, assets.Mount.HashNames);
            var learned = new AnimationLibrary();
            foreach (string clip in wanted) learned.AddAnimation(clip, lesson.Learn(theirs.GetAnimation(clip)));
            return (learned, heard);
        }
        finally { frame.Free(); }
    }

    private static Dictionary<string, Fall> Falls(Dictionary<string, Fall> falls)
    {
        if (!falls.TryGetValue(Officer.Flung, out var flung)) flung = falls.Values.FirstOrDefault();
        if (flung == null) return falls;
        falls[Officer.Flung] = flung;
        falls[Officer.Tumbles] = flung with { Force = 8f, Rise = 12f };
        return falls;
    }

    private static ClipSignal[] Marked(Piece piece, ClipSignal[] heard)
    {
        var marks = new List<ClipSignal>();
        foreach (var signal in heard)
            if (signal.Time >= piece.Start - 0.001f && signal.Time <= piece.Stop + 0.001f && (signal.Is("FOOTSTEP_L") || signal.Is("FOOTSTEP_R") || signal.Is("SOUND_GROUP") && signal.Arg(0).ToLowerInvariant() is "kick" or "leg" or "arm" or "jump_launch" or "jump_land" or "bodyfall"))
                marks.Add(signal with { Time = (signal.Time - piece.Start) / piece.Speed });
        if (piece.Lands >= 0f)
        {
            marks.Add(new ClipSignal(piece.Lands, "ATTACK", piece.Limb, []));
            marks.Add(new ClipSignal(MathF.Max(0f, piece.Lands - 0.1f), "MO_START", piece.Limb, []));
            marks.Add(new ClipSignal(0f, "ATTACK_IMPACT_SOUND", Root, ["impact", "HIGH"]));
            if (piece.Limb is LeftHand or RightHand) marks.Add(new ClipSignal(MathF.Max(0f, piece.Lands - 0.08f), "SOUND_GROUP", Root, ["whoosh"]));
        }
        else if (piece.Beats != null) marks.Add(new ClipSignal(0.04f, "SOUND_GROUP", Root, ["whoosh"]));
        foreach (float beat in piece.Beats ?? []) marks.Add(new ClipSignal(beat, "CMBT_CHAIN", Root, []));
        return [.. marks.OrderBy(m => m.Time)];
    }

    private static List<Attack> Table()
    {
        var table = new List<Attack>();
        static Link[] After(string[] kinds) => Array.ConvertAll(kinds, kind => new Link(GameAssets.Hash(kind), Links.Contains(kind) || Ends.Contains(kind) || Dodged.Contains(kind), -1f, 3f));
        foreach (var strike in Strikes)
        {
            bool aloft = strike.Approach == Approach.Leap;
            var blow = new Attack(GameAssets.Hash(strike.Kind), strike.Kind, strike.Reaction, "Dodge", strike.Damage, strike.Style, strike.Approach, strike.Apart, strike.Radius, 3.5f, false,
                new Cue(AnyWay, strike.Button, aloft ? 0 : 3, strike.Near, strike.Far, aloft ? -4f : 0f, aloft ? 14f : 3f, 0, After(strike.After)));
            table.Add(blow);
            if (!aloft && strike.Near == 0f && strike.Button != Grab && !strike.After.Contains(Parry)) table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Far = 1000f, High = 1000f } });
        }
        foreach (var (kind, push) in Dodges)
            table.Add(new Attack(GameAssets.Hash(kind), kind, "", "", 0f, Style.Pose, Approach.None, 0f, 0.3f, 2f, false, new Cue(push, Jump, MoveTree.Anybody, 0f, 1000f, 0f, 1000f, 0, After([.. Links, .. Ends, .. Dodged]))));
        return table;
    }

    private static Tuning Learned(byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var tuning = HeroData.ReadTuning(table, names);
        foreach (string never in new[] { "crawl", "wallrun", "wall_run", "web_tie", "web_yank", "super_jump", "swing", "dodge_web" }) tuning["loco_allow_" + never] = 0f;
        foreach (string always in new[] { "web_splat", "web_zip" }) tuning["loco_allow_" + always] = 1f;
        (tuning["jump_run_height"], tuning["jump_run_distance"]) = (1.5f, 6f);
        (tuning["has_dive_fall"], tuning["always_apply_subdue"]) = (0f, 1f);
        return tuning;
    }

    private static SoundTable Heard(GameAssets assets, byte[] entity, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        string[] pains = [.. Enumerable.Range(1, 8).Select(i => $"REA_01HR{i:00}_MT1_hit")], falls = [.. Enumerable.Range(1, 4).Select(i => $"REA_01KO{i:00}_MT1_ko")];
        foreach (string group in new[] { "exert_pain", "exert_hit", "pain", "biped_physics_start" }) sounds.Add(group, pains);
        sounds.Add("ko", falls);
        foreach (string silent in new[] { "taunt", "get_wet", "exert_a", "exert_b", "exert_big", "exert_long", "exert_jump", "exert_attack", "jump_launch" }) sounds.Add(silent);
        sounds.Add("whoosh", "misco007", "misco008", "misco009", "misco010");
        sounds.Add("punch_blocked", "punch_blocked");
        static string[] Lines(string chapter, int count, string act) => [.. Enumerable.Range(1, count).Select(i => $"CIT_{chapter}{i:00}_PM1_{act}")];
        sounds.Add("officer_radio", Lines("06PN", 11, "COPRADIO"));
        sounds.Add("officer_arrests", Lines("07PN", 10, "ARREST"));
        sounds.Add("officer_shoots", Lines("07PN", 10, "SHOOT"));
        sounds.Add("officer_quips", Lines("07PN", 10, "QUIP"));
        sounds.Add("officer_wins", Lines("07PN", 30, "POS"));
        sounds.Add("officer_chases", Lines("05PN", 10, "CHASE"));
        sounds.Add("officer_boom", "GUN_MERC_GRENLNCH_EXPLO_1");
        sounds.Add("officer_call", "AMB_Ambulance_Radio_1", "AMB_Ambulance_Radio_2", "AMB_Ambulance_Radio_3", "AMB_Ambulance_Radio_4");
        sounds.Preload(["whoosh", "impact", "punch_blocked", "officer_call", "officer_boom"]);
        return sounds;
    }
}
