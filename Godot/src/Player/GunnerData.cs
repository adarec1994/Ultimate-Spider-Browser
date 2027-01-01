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

internal static class GunnerData
{
    internal sealed record Kit(HeroRole Role, string Name, string Idle, string Prefix, Own[] Clips, (string Name, float Weight)[] Idles, Action<SoundTable> Sounds)
    {
        internal float Hardy { get; init; } = GunnerData.Hardy;
        internal string Extras { get; init; } = "";
        internal string Entity { get; init; } = "";
        internal string Look { get; init; } = "";
        internal Fight Fight { get; init; } = Plain;
        internal Func<GameAssets, GameEntry, Outfit?>? Wears { get; init; }
        internal int Cut { get; init; } = OfficerData.Badge;
    }

    internal readonly record struct Own(string State, string Clip, bool Round = false, uint Blend = Soft, string Kind = Foot, ClipHeight.Rule High = ClipHeight.Rule.Treads);

    internal const string Gang = "CITY_FTB_GANG";
    private const string Acrobat = "CH_VWR_SABLE", Roller = "CH_VWR_SHOCKER", Teacher = "ULTIMATE_SPIDERMAN";
    internal const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "OFFICER_ALOFT", Guard = "OFFICER_GUARD", Parry = "OFFICER_PARRY";
    private const uint Soft = 0x40, Hard = 0x20, Slow = 0x80, Drawn = 0x1F0;
    internal const float End = 99f;
    internal const float Hardy = 120f;

    internal const string Guards = "Officer_Guard", Parries = "Officer_Parry", Arrests = "Officer_Arrests", Drives = "Officer_Drives", GetsIn = "Officer_Gets_In", GetsOut = "Officer_Gets_Out",
        RollsLeft = "Officer_Roll_Left", RollsRight = "Officer_Roll_Right", Strafes = "Officer_Strafe_";
    internal static readonly string[] Ways = ["Ahead", "AheadRight", "Right", "BackRight", "Back", "BackLeft", "Left", "AheadLeft"];
    private const string Strike1 = "Officer_Strike_1", Strike2 = "Officer_Strike_2", Strike3 = "Officer_Strike_3", Chop = "Officer_Spin_Chop", Kick1 = "Officer_Kick_1", Kick2 = "Officer_Kick_2",
        Smash = "Officer_Smash", Sweep = "Officer_Sweep", Lunge = "Officer_Lunge", Tosses = "Officer_Toss";

    internal enum School { Own, Fists, Boss, Blades, Acrobat, Roller }
    internal readonly record struct Piece(string State, string Kind, School From, string Clip, float Start = 0f, float Stop = End, float Speed = 1f, bool Round = false, uint Blend = Soft, float Lands = -1f, string Limb = "", float[]? Beats = null, float Reach = 1f, ClipHeight.Rule High = ClipHeight.Rule.Treads);
    internal const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", LeftFoot = "BIP01 L FOOT", RightFoot = "BIP01 R FOOT", Root = "FAKEROOT";
    internal const ClipHeight.Rule Rests = ClipHeight.Rule.Rests;

    private static readonly Piece[] Pieces =
    [
        new("JumpLaunch", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, High: ClipHeight.Rule.Keeps), new("JumpToSwing", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, 0.5f, High: ClipHeight.Rule.Keeps), new("JumpToFly", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Slow, High: Rests),
        new("JumpToFlyNoBlend", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Hard, High: Rests), new("CombatFall", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, High: Rests),
        new("StdJumpLandToIdl", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, High: Rests), new("StdJumpLandToRun", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, 0.55f, High: Rests),
        new(Guards, Guard, School.Fists, "gftbb_block", 0.1f, End, Round: true), new(Parries, Parry, School.Fists, "gftbb_block", 0f, 0.4f),

        new(RollsLeft, RollsLeft, School.Roller, "sh_rolldodgelt", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f), new(RollsRight, RollsRight, School.Roller, "sh_rolldodgert", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f)
    ];

    private static readonly Piece[] Blows =
    [
        new(Strike1, Strike1, School.Fists, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.2f, Lands: 0.21f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f]), new(Strike2, Strike2, School.Blades, "gftbl_sweep", 0.55f, 1.6f, 1.35f, Lands: 0.28f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f, 0.55f]),
        new(Strike3, Strike3, School.Fists, "gftbb_tonfuattack2", 0.4f, 1.35f, 1.1f, Lands: 0.24f, Limb: RightHand, Beats: [0.38f, 0.45f, 0.53f]), new(Chop, Chop, School.Boss, "gftboss_spinchop", 0.38f, End, 1.15f, Lands: 0.37f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]),
        new(Kick1, Kick1, School.Acrobat, "ss_kick1", 0.08f, Lands: 0.25f, Limb: RightFoot, Beats: [0.4f, 0.47f, 0.55f]), new(Kick2, Kick2, School.Acrobat, "ss_kcksider", 0.47f, 1.4f, 1.1f, Lands: 0.23f, Limb: RightFoot, Beats: [0.4f, 0.5f, 0.6f]),
        new(Smash, Smash, School.Boss, "gftboss_punrstab", 0.4f, End, 1.15f, Lands: 0.32f, Limb: RightHand, Beats: [0.55f, 0.65f, 0.75f]),
        new(Sweep, Sweep, School.Blades, "gftbl_sweep", 0.55f, 1.75f, 1.15f, Lands: 0.33f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]), new(Lunge, Lunge, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f, Lands: 0.36f, Limb: RightHand, Beats: [0.6f, 0.7f]),
        new(Tosses, Tosses, School.Acrobat, "ss_defkckthrow", Lands: 0.33f, Limb: RightFoot, Beats: [1.05f, 1.15f])
    ];

    internal static Own[] Sidesteps(string prefix, string walk) =>
    [
        .. Ways.Select(way => way == "Ahead" ? new Own(Strafes + way, walk, true) : new Own(Strafes + way, $"{prefix}_strafe{way.Replace("Ahead", "fd").Replace("Back", "bk").Replace("Left", "lt").Replace("Right", "rt")}", true))
    ];

    internal readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius = 0.5f, Style Style = Style.Blow, Approach Approach = Approach.Step, float Away = 0f, float Up = 0f);
    internal const uint AnyWay = 0x7FA00000, Ahead = 0x60000000, ToRight = 0x06000000, ToLeft = 0x01800000, Backward = 0x18000000 | MoveTree.Still;
    internal const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    internal const float Near = 3.2f, Far = 9f;
    private static readonly string[] Dodged = [RollsLeft, RollsRight], Ends = [Chop, Smash, Sweep, Lunge, Tosses];
    internal static readonly string[] Still = [Foot, Landing, Guard];
    private static readonly string[] Fresh = [.. Still, .. Ends, .. Dodged], Links = [Strike1, Strike2, Strike3, Kick1, Kick2];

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

    internal sealed record Fight(Piece[] Pieces, Strike[] Strikes, (string Kind, uint Push)[] Dodges)
    {
        internal string[] Kinds { get; } = [.. Strikes.Select(s => s.Kind).Concat(Dodges.Select(d => d.Kind)).Distinct()];
        internal Vector2? Force(string kind) => Array.Find(Strikes, s => s.Kind == kind) is { Up: > 0f } strike ? new Vector2(strike.Away, strike.Up) : null;
    }

    private static readonly Fight Plain = new(Blows, Strikes, [(RollsLeft, ToLeft), (RollsRight, ToRight)]);

    internal static T Create<T>(GameAssets assets, Kit kit, Action<T>? first = null) where T : Gunner
    {
        var names = assets.Mount.HashNames;
        string look = kit.Look == "" ? kit.Name : kit.Look, prefix = kit.Name.ToLowerInvariant() + "_own_";
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(kit.Role.Pack), school = Pack(Teacher);
        Piece[] taught = [.. Pieces, .. kit.Fight.Pieces];

        var body = GD.Load<PackedScene>(kit.Role.Scene).Instantiate<T>();
        try
        {
            var model = Resource(home, 21, look);
            var visual = body.GetNode<Node3D>("Visual");
            var cap = kit.Wears?.Invoke(assets, home);
            if (assets.Build(model, out _, out var built, extraClips: kit.Extras, parts: cap?.Parts) is not Skeleton3D rig || built == null || !built.HasAnimation(kit.Idle)) throw new InvalidDataException(kit.Name + " has no clips.");
            visual.AddChild(rig);
            var library = new AnimationLibrary();
            foreach (var clip in built.GetAnimationList()) library.AddAnimation(clip, (Animation)built.GetAnimation(clip).Duplicate());
            if (cap != null) Wardrobe.Dress(rig.GetNode<MeshInstance3D>("Geometry"), Wardrobe.AllPictures(assets, home, model), cap, kit.Cut);

            float stature = RootPath.Of(library.GetAnimation(kit.Idle))?.Floor(0f) ?? visual.Position.Y;
            var height = new ClipHeight(rig, stature);
            var schools = new Dictionary<School, (AnimationLibrary Clips, Dictionary<string, ClipSignal[]> Heard)> { [School.Own] = (library, Signals(home, library, names)) };
            foreach (var clip in library.GetAnimationList()) if (clip != "RESET" && !clip.ToString().Contains("_cara_")) height.Level(library.GetAnimation(clip), ClipHeight.Rule.Treads);
            foreach (var (which, pack, whose) in new[] { (School.Fists, Gang, "GANG_FTB_BASE"), (School.Boss, Gang, "Gang_FTB_boss"), (School.Blades, Gang, "Gang_FTB_LT"), (School.Acrobat, Acrobat, "sable"), (School.Roller, Roller, "SHOCKER") })
                schools[which] = Learn(assets, Pack(pack), whose, rig, taught.Where(p => p.From == which).Select(p => p.Clip).Distinct().ToArray());
            var own = new MoveSet(assets, home, library, kit.Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var signals = new Dictionary<string, ClipSignal[]>(schools[School.Own].Heard);
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var (clip, until, speed) in kit.Prefix.Split(' ').SelectMany(own => new[] { (own + "_hitfd", 0.5f, 1.2f), (own + "_hitfd1", 0.55f, 1.2f), (own + "_hitfd2", 0.55f, 1.2f), (own + "_hitfd3", 0.5f, 1.2f), (own + "_tired", 0.15f, 1f) }))
            {
                if (!library.HasAnimation(clip)) continue;
                string made = prefix + "brief_" + clip;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(clip), 0f, until, false, speed));
                foreach (var state in kinds.Keys.Where(s => string.Equals(states[s].AsString(), clip, StringComparison.OrdinalIgnoreCase)).ToArray()) states[state] = made;
            }
            foreach (var piece in kit.Clips.Select(o => new Piece(o.State, o.Kind, School.Own, o.Clip, Round: o.Round, Blend: o.Blend, High: o.High)).Concat(taught))
            {
                var (clips, heard) = schools[piece.From];
                var clip = ClipWork.Cut(clips.GetAnimation(piece.Clip), piece.Start, piece.Stop, piece.Round, piece.Speed);
                if (piece.From != School.Own) height.Level(clip, piece.High);
                if (piece.High == ClipHeight.Rule.Keeps && !piece.Clip.Contains("_cara_")) RootPath.Level(clip, null, stature);
                if (piece.Reach != 1f) RootPath.Reach(clip, piece.Reach);
                string made = prefix + piece.State;
                moves.AddAnimation(made, clip);
                ClipMarks.Keep(clip, signals[made] = Marked(piece, heard.GetValueOrDefault(piece.Clip, [])));
                State(piece.State, made, GameAssets.Hash(piece.Kind), piece.Blend, piece.Lands >= 0f ? Drawn : 0u);
            }

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);
            (body.States, body.Kinds, body.Ways) = (states, kinds, ways);
            body.Fight = kit.Fight;
            body.Repertoire = Table(kit.Fight);
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            (body.Logic, body.Limps) = (own.Rules, Falls(Fall.States(MoveSet.Named(assets, home, 3, kit.Name)!.ReadBytes(4 << 20), names).ToDictionary(f => f.Key, f => f.Value)));
            body.IdleWeights = kit.Idles.ToDictionary(i => i.Name, i => i.Weight);
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, kit.Entity == "" ? kit.Name : kit.Entity).ReadBytes(16 << 20);
            body.Health.Refill(kit.Hardy);
            body.Impacts = new(Resource(home, 4, kit.Entity == "" ? kit.Name : kit.Entity), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, kit, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20)) });
            (body.Stature, body.Hips) = (stature, $"{rig.Name}:{rig.GetBoneName(0)}");
            first?.Invoke(body);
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
        if (assets.School(model) is not (var theirs, var frame)) throw new InvalidDataException($"Nobody of {whose} teaches the gunner.");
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
        if (!falls.TryGetValue(Gunner.Flung, out var flung)) flung = falls.Values.FirstOrDefault();
        if (flung == null) return falls;
        falls[Gunner.Flung] = flung;
        falls[Gunner.Tumbles] = flung with { Force = 8f, Rise = 12f };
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

    private static List<Attack> Table(Fight fight)
    {
        var table = new List<Attack>();
        Link[] After(string[] kinds) => Array.ConvertAll(kinds, kind => new Link(GameAssets.Hash(kind), fight.Kinds.Contains(kind), -1f, 3f));
        foreach (var strike in fight.Strikes)
        {
            bool aloft = strike.Approach == Approach.Leap;
            var blow = new Attack(GameAssets.Hash(strike.Kind), strike.Kind, strike.Reaction, "Dodge", strike.Damage, strike.Style, strike.Approach, strike.Apart, strike.Radius, 3.5f, false,
                new Cue(AnyWay, strike.Button, aloft ? 0 : 3, strike.Near, strike.Far, aloft ? -4f : 0f, aloft ? 14f : 3f, 0, After(strike.After)));
            table.Add(blow);
            if (!aloft && strike.Near == 0f && strike.Button != Grab && !strike.After.Contains(Parry)) table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Far = 1000f, High = 1000f } });
        }
        foreach (var (kind, push) in fight.Dodges)
            table.Add(new Attack(GameAssets.Hash(kind), kind, "", "", 0f, Style.Pose, Approach.None, 0f, 0.3f, 2f, false, new Cue(push, Jump, MoveTree.Anybody, 0f, 1000f, 0f, 1000f, 0, After(fight.Kinds))));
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

    private static SoundTable Heard(GameAssets assets, Kit kit, byte[] entity, byte[] teacher)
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
        kit.Sounds(sounds);
        sounds.Preload(["whoosh", "impact", "punch_blocked"]);
        return sounds;
    }
}
