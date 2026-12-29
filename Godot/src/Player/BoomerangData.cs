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

internal static class BoomerangData
{
    internal const string Name = "boomerang", Idle = "boom_idl", Item = "boomerang_weapon", Gang = "CITY_FTB_GANG", Jets = "PK_V09_GREAT_ESCAPE";
    private const string Acrobat = "CH_VWR_SABLE", Roller = "CH_VWR_SHOCKER", Teacher = "ULTIMATE_SPIDERMAN", Prefix = "boomerang_";
    private const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "BOOMERANG_ALOFT", Guard = "BOOMERANG_GUARD", Parry = "BOOMERANG_PARRY";
    private const uint Soft = 0x40, Hard = 0x20, Slow = 0x80, Drawn = 0x1F0;
    private const float End = 99f;
    internal const float Hardy = 150f;

    internal const string Soars = "Boomerang_Soar", Hovers = "Boomerang_Hover", Guards = "Boomerang_Guard", Parries = "Boomerang_Parry", Throws = "Boomerang_Throw", Hurls = "Boomerang_Hurl", Circles = "Boomerang_Circle", Shields = "Boomerang_Shield",
        RollsLeft = "Boomerang_Roll_Left", RollsRight = "Boomerang_Roll_Right", FlipsBack = "Boomerang_Flip_Back", FlipsOver = "Boomerang_Flip_Over";
    private const string Slash1 = "Boomerang_Slash_1", Slash2 = "Boomerang_Slash_2", Slash3 = "Boomerang_Slash_3", Chop = "Boomerang_Spin_Chop", Kick1 = "Boomerang_Kick_1", Kick2 = "Boomerang_Kick_2", FlashKick = "Boomerang_Flash_Kick",
        Smash = "Boomerang_Smash", Sweep = "Boomerang_Sweep", Lunge = "Boomerang_Lunge", LeapKick = "Boomerang_Leap_Kick", DropKick = "Boomerang_Drop_Kick", Tosses = "Boomerang_Toss";

    private enum School { Own, Fists, Boss, Blades, Acrobat, Roller }
    private readonly record struct Piece(string State, string Kind, School From, string Clip, float Start = 0f, float Stop = End, float Speed = 1f, bool Round = false, uint Blend = Soft, float Lands = -1f, string Limb = "", float[]? Beats = null, float Reach = 1f, ClipHeight.Rule High = ClipHeight.Rule.Treads);
    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", LeftFoot = "BIP01 L FOOT", RightFoot = "BIP01 R FOOT", Root = "FAKEROOT";
    private const ClipHeight.Rule Rests = ClipHeight.Rule.Rests;

    private static readonly string[] Shared =
    [
        "GSS_run", "GSS_walk", "GSS_Block", "GSS_Charge", "GSS_Boast1", "GSS_LetsFight1", "GSS_Scold", "GSS_HeyComeHere", "GSS_idlthreat1", "GSS_idlthreat2", "GSS_KnifeBounce", "GSS_KnifeAttack1", "GSS_HitFd", "GSS_HitFd1", "GSS_HitFd2", "GSS_HitFd3",
        "GSS_Kicked1", "GSS_Kicked2", "GSS_KnockDwFd", "GSS_KnockDwPch1", "GSS_KnockDwPch2", "GSS_KnockDwPch3", "GSS_KnockDwKck1", "GSS_KnockDwKck2", "GSS_KnockDwKck5", "GSS_BigHitFd20m", "GSS_LieGround", "GSS_Fall", "GSS_FallGround", "GSS_GetUpB",
        "GSS_GrdStun", "GSS_Tired", "GSS_IdlNm", "GSS_WebBlindHit", "GSS_WebBlindLoop", "GSS_WebBlindBreak", "GSS_WebTrap", "GSS_WebTrap2", "GSS_WebTrapBreak"
    ];

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, School.Own, Idle, Round: true, Blend: Slow), new("Walk", Foot, School.Own, "gss_walk", Round: true), new("RUN", Foot, School.Own, "gss_run", Round: true),
        new("Fidget1", Foot, School.Own, "gss_boast1"), new("Fidget2", Foot, School.Own, "gss_letsfight1"), new("Fidget3", Foot, School.Own, "gss_scold"), new("Fidget4", Foot, School.Own, "gss_idlthreat2"), new("Fidget5", Foot, School.Own, "gss_heycomehere"), new("Fidget6", Foot, School.Own, "gss_knifebounce"),
        new("JumpLaunch", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, High: ClipHeight.Rule.Keeps), new("JumpToSwing", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, 0.5f, High: ClipHeight.Rule.Keeps), new("JumpToFly", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Slow, High: Rests),
        new("JumpToFlyNoBlend", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Hard, High: Rests), new("CombatFall", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, High: Rests),
        new(Soars, Aloft, School.Acrobat, "ss_jmplchfd", 0.27f, 0.27f, Round: true, Blend: Slow, High: Rests), new(Hovers, Aloft, School.Acrobat, "ss_jmplchfd", 0.5f, 0.5f, Round: true, Blend: Slow, High: Rests),
        new("StdJumpLandToIdl", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, High: Rests), new("StdJumpLandToRun", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, 0.55f, High: Rests),
        new(Guards, Guard, School.Fists, "gftbb_block", 0.1f, End, Round: true), new(Parries, Parry, School.Fists, "gftbb_block", 0f, 0.4f),
        new(Throws, Foot, School.Own, "boom_boomthrow", 0.2f, 0.85f, 1.25f), new(Hurls, Foot, School.Boss, "gftboss_throw", 0.27f, 0.95f, 1.1f), new(Circles, Foot, School.Fists, "gftbb_hatchetthrow", 0.3f, 1.1f, 1.2f), new(Shields, Foot, School.Own, "gss_charge", 0.55f, 0.9f),
        new("fall_subdued", "fall_subdued", School.Own, "gss_knockdwfd"), new("lie_subdued", "lie_subdued", School.Own, "gss_lieground", Round: true),

        new(Slash1, Slash1, School.Own, "gss_knifeattack1", 0.5f, 1.35f, 1.1f, Lands: 0.24f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f]), new(Slash2, Slash2, School.Fists, "gftbb_tonfuattack1", 0.45f, 1.5f, 1.15f, Lands: 0.22f, Limb: RightHand, Beats: [0.33f, 0.4f, 0.47f, 0.55f]),
        new(Slash3, Slash3, School.Fists, "gftbb_tonfuattack2", 0.4f, 1.35f, 1.1f, Lands: 0.24f, Limb: RightHand, Beats: [0.38f, 0.45f, 0.53f]), new(Chop, Chop, School.Boss, "gftboss_spinchop", 0.38f, End, 1.15f, Lands: 0.37f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]),
        new(Kick1, Kick1, School.Acrobat, "ss_kick1", 0.08f, Lands: 0.25f, Limb: RightFoot, Beats: [0.4f, 0.47f, 0.55f]), new(Kick2, Kick2, School.Acrobat, "ss_kcksider", 0.47f, 1.4f, 1.1f, Lands: 0.23f, Limb: RightFoot, Beats: [0.4f, 0.5f, 0.6f]),
        new(FlashKick, FlashKick, School.Acrobat, "ss_bckflipkck", 0.5f, 1.9f, 1.15f, Lands: 0.24f, Limb: RightFoot, Beats: [0.85f, 0.95f, 1.05f], Reach: 0.5f), new(Smash, Smash, School.Boss, "gftboss_punrstab", 0.4f, End, 1.15f, Lands: 0.32f, Limb: RightHand, Beats: [0.55f, 0.65f, 0.75f]),
        new(Sweep, Sweep, School.Blades, "gftbl_sweep", 0.55f, 1.75f, 1.15f, Lands: 0.33f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]), new(Lunge, Lunge, School.Blades, "gftbl_stab", 0.25f, 1.35f, 1.1f, Lands: 0.36f, Limb: RightHand, Beats: [0.6f, 0.7f]),
        new(LeapKick, LeapKick, School.Acrobat, "ss_knockbkkickleap", 0.05f, Lands: 0.38f, Limb: RightFoot, Beats: [0.65f, 0.8f], Reach: 0.4f), new(DropKick, DropKick, School.Acrobat, "ss_jmpflipkck", 0f, Lands: 0.2f, Limb: RightFoot, Beats: [0.6f, 0.8f], High: ClipHeight.Rule.Keeps),
        new(Tosses, Tosses, School.Acrobat, "ss_defkckthrow", Lands: 0.33f, Limb: RightFoot, Beats: [1.05f, 1.15f]),
        new(RollsLeft, RollsLeft, School.Roller, "sh_rolldodgelt", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f), new(RollsRight, RollsRight, School.Roller, "sh_rolldodgert", 0.12f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f], Reach: 0.8f),
        new(FlipsBack, FlipsBack, School.Acrobat, "ss_jmpflipb", 0.15f, 1.3f, 1.2f, Beats: [0.75f, 0.85f, 0.95f]), new(FlipsOver, FlipsOver, School.Acrobat, "ss_jmpflipftwist", 0.15f, 1.35f, 1.2f, Beats: [0.8f, 0.9f, 1f], Reach: 0.95f)
    ];

    private readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius = 0.5f, Style Style = Style.Blow, Approach Approach = Approach.Step, float Away = 0f, float Up = 0f);
    private const uint AnyWay = 0x7FA00000, Ahead = 0x60000000, ToRight = 0x06000000, ToLeft = 0x01800000, Behind = 0x18000000 | MoveTree.Still;
    private const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    private const float Near = 3.2f, Far = 9f;
    private static readonly string[] Dodged = [RollsLeft, RollsRight, FlipsBack, FlipsOver], Ends = [Chop, FlashKick, Smash, Sweep, Lunge, LeapKick, DropKick, Tosses], Still = [Foot, Landing, Guard], Fresh = [.. Still, .. Ends, .. Dodged], Links = [Slash1, Slash2, Slash3, Kick1, Kick2];

    private static readonly Strike[] Strikes =
    [
        new(Slash1, Punch, Fresh, 0f, Near, 6f, "Wounded_Left", 1.15f), new(Slash2, Punch, [Slash1], 0f, Near, 6f, "Wounded_Right", 1.15f), new(Slash3, Punch, [Slash2], 0f, Near, 7f, "Wounded_Big_Left", 1.15f),
        new(Chop, Punch, [Slash3], 0f, Near, 12f, "Knock_Down_Blow", 1.2f, 0.8f, Style.Heavy, Away: 7f, Up: 4f),
        new(Kick1, Kick, Fresh, 0f, Near + 0.6f, 6f, "Wounded_Big_Right", 1.25f), new(Kick2, Kick, [Kick1], 0f, Near + 0.6f, 7f, "Wounded_Big_Left", 1.3f), new(FlashKick, Kick, [Kick2], 0f, Near + 0.6f, 12f, "Blast_Up", 1.1f, 0.6f, Style.Heavy, Away: 2f, Up: 9f),
        new(Smash, Kick, [Slash1, Slash2], 0f, Near, 11f, "Knock_Down_Blow", 1.2f, 0.7f, Style.Heavy, Away: 3f, Up: 5f), new(FlashKick, Kick, [Slash3], 0f, Near, 12f, "Blast_Up", 1.1f, 0.6f, Style.Heavy, Away: 2f, Up: 9f), new(Sweep, Punch, [Kick1, Kick2], 0f, Near + 0.6f, 11f, "Knock_Down_Blow", 1.3f, 1f, Style.Heavy, Away: 7f, Up: 3f),
        new(Lunge, Punch, Fresh, Near, Far, 9f, "Knock_Down_Blow", 1.3f, 0.6f, Style.Heavy, Away: 6f, Up: 3f), new(LeapKick, Kick, Fresh, Near + 0.6f, Far + 1f, 9f, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Away: 9f, Up: 3.5f),
        new(DropKick, Punch, [Aloft], 0f, 14f, 9f, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Approach.Leap), new(DropKick, Kick, [Aloft], 0f, 14f, 9f, "Knock_Down_Blow", 1.2f, 0.6f, Style.Heavy, Approach.Leap),
        new(Tosses, Grab, [.. Fresh, .. Links], 0f, Near, 10f, "Knock_Down_Blow", 0.85f, 0.5f, Style.Heavy, Away: -5.5f, Up: 6f),
        new(Chop, Punch, [Parry], 0f, 5f, 14f, "Knock_Down_Blow", 1.2f, 0.9f, Style.Heavy, Away: 8f, Up: 4f), new(FlashKick, Kick, [Parry], 0f, 5f, 14f, "Blast_Up", 1.1f, 0.7f, Style.Heavy, Away: 2f, Up: 10f)
    ];

    private static readonly (string Kind, uint Push)[] Dodges = [(RollsLeft, ToLeft), (RollsRight, ToRight), (FlipsBack, Behind), (FlipsOver, Ahead)];

    internal static string Clip(string state) => Prefix + state;

    internal static Vector2? Force(string kind) => Array.Find(Strikes, s => s.Kind == kind) is { Up: > 0f } strike ? new Vector2(strike.Away, strike.Up) : null;

    internal static Boomerang Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Boomerang.Pack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Boomerang.Scene).Instantiate<Boomerang>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var built) is not Skeleton3D rig || built == null || !built.HasAnimation(Idle)) throw new InvalidDataException("Boomerang has no clips.");
            visual.AddChild(rig);
            var library = new AnimationLibrary();
            foreach (var clip in built.GetAnimationList()) library.AddAnimation(clip, (Animation)built.GetAnimation(clip).Duplicate());
            foreach (string clip in Shared)
                if (assets.Borrow(model, GameAssets.Hash(clip)) is var (found, moved, _) && !library.HasAnimation(found)) library.AddAnimation(found, (Animation)moved.Duplicate());

            float stature = RootPath.Of(library.GetAnimation(Idle))?.Floor(0f) ?? visual.Position.Y;
            var height = new ClipHeight(rig, stature);
            var schools = new Dictionary<School, (AnimationLibrary Clips, Dictionary<string, ClipSignal[]> Heard)> { [School.Own] = (library, Signals(home, library, names)) };
            foreach (var clip in library.GetAnimationList()) if (clip != "RESET") height.Level(library.GetAnimation(clip), ClipHeight.Rule.Treads);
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
                if (piece.High == ClipHeight.Rule.Keeps) RootPath.Level(clip, null, stature);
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
            body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.06f, ["Fidget2"] = 0.05f, ["Fidget3"] = 0.04f, ["Fidget4"] = 0.06f, ["Fidget5"] = 0.05f, ["Fidget6"] = 0.06f, ["idle"] = 0.68f };
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, Name), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, entity, Resource(home, 4, Item).ReadBytes(1 << 20), Resource(school, 4, Teacher).ReadBytes(16 << 20)) });
            body.Equip(rig, new BoomerangEffects(assets, home));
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
        if (assets.School(model) is not (var theirs, var frame)) throw new InvalidDataException($"Nobody of {whose} teaches Boomerang.");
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
        if (!falls.TryGetValue(Boomerang.Flung, out var flung)) flung = falls.Values.FirstOrDefault();
        if (flung == null) return falls;
        falls[Boomerang.Flung] = flung;
        falls[Boomerang.Tumbles] = flung with { Force = 8f, Rise = 12f };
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
        (tuning["jump_run_height"], tuning["jump_run_distance"]) = (2.7f, 9f);
        (tuning["has_dive_fall"], tuning["always_apply_subdue"]) = (0f, 1f);
        return tuning;
    }

    private static SoundTable Heard(GameAssets assets, byte[] entity, byte[] item, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(item);
        sounds.Borrow(teacher);
        static string[] Lines(string kind, params string[] lines) => Array.ConvertAll(lines, line => $"CIT_{line}_STB_{kind}");
        string[] pains = [.. Enumerable.Range(1, 16).Select(i => $"REA_01HR{i:00}_STB_hit")], falls = [.. Enumerable.Range(1, 4).Select(i => $"REA_01KO{i:00}_STB_ko")];
        string[] boasts = [.. Lines("ATKN", "ATKN01", "ATKN03", "ATKN04", "CHHI10", "ATKS01", "ATKS04"), .. Lines("atkn", "SEES18", "SEES19", "ATKO01", "ATKO06")], cheers = [.. Lines("ATKN", "AMBS19", "AMBS27", "CHHI04"), .. Lines("atkn", "WATK12")];
        foreach (string group in new[] { "exert_pain", "exert_hit", "pain", "biped_physics_start" }) sounds.Add(group, pains);
        sounds.Add("ko", falls);
        foreach (string silent in new[] { "taunt", "get_wet", "exert_a", "exert_b", "exert_big", "exert_long", "exert_jump", "exert_attack", "jump_launch" }) sounds.Add(silent);
        foreach (var (group, samples) in new (string, string[])[]
        {
            ("boomerang_boasts", boasts), ("boomerang_cheers", cheers), ("boomerang_throw", ["misco007", "misco008", "misco009", "misco010"]), ("boomerang_hit", ["SPI_FlyingItem_Hit_Spidey"]), ("boomerang_wall", ["BR_METALIC_SML_1"]), ("boomerang_catch", ["punch_blocked"]),
            ("boomerang_boom", ["GUN_MERC_GRENLNCH_EXPLO_1"]), ("boomerang_jets", ["GUN_GANG_RCKT_LP"]), ("boomerang_boost", ["Beetle_Burst_1"]), ("punch_blocked", ["punch_blocked"])
        }) sounds.Add(group, samples);
        sounds.Preload(["whoosh", "impact", "boomerang_throw", "boomerang_hit", "boomerang_wall", "boomerang_catch", "boomerang_boom", "boomerang_jets", "boomerang_boost", "punch_blocked"]);
        return sounds;
    }
}
