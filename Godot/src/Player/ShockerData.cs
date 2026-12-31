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

internal static class ShockerData
{
    internal const string Name = "SHOCKER", Idle = "sh_idl", Story = "S02_SHOCKER_PACK";
    private const string Skins = "CH_VWR_GANG_SKIN_LT", Mercs = "CH_VWR_GANG_MERCS_BASE", Gang = "CITY_FTB_GANG", Acrobat = "CH_VWR_SABLE", Teacher = "ULTIMATE_SPIDERMAN", Prefix = "shocker_";
    private const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "SHOCKER_ALOFT", Guard = "SHOCKER_GUARD", Parry = "SHOCKER_PARRY";
    private const uint Soft = 0x40, Hard = 0x20, Slow = 0x80, Drawn = 0x1F0;
    private const float End = 99f;
    internal const float Hardy = 160f;

    internal const string Soars = "Shocker_Soar", Guards = "Shocker_Guard", Parries = "Shocker_Parry", Fires = "Shocker_Fire", Overloads = "Shocker_Overload", Gathers = "Shocker_Gather", Bursts = "Shocker_Burst",
        RollsLeft = "Shocker_Roll_Left", RollsRight = "Shocker_Roll_Right", FlipsBack = "Shocker_Flip_Back", FlipsOver = "Shocker_Flip_Over", Vibrates = "Shocker_Vibro_Punch", Uppercut = "Shocker_Uppercut", Smash = "Shocker_Smash", Drops = "Shocker_Drop_Punch", Shoves = "Shocker_Push";
    private const string Punch1 = "Shocker_Punch_1", Punch2 = "Shocker_Punch_2", Punch3 = "Shocker_Punch_3", Hook = "Shocker_Hook", Lunge = "Shocker_Lunge";
    private const string Straight = "straight";
    internal static readonly string[] Corners = ["UpLt", "UpRt", "DnLt", "DnRt"];

    private enum School { Own, Skins, Mercs, Fists, Boss, Spidey, Acrobat }
    private readonly record struct Piece(string State, string Kind, School From, string Clip, float Start = 0f, float Stop = End, float Speed = 1f, bool Round = false, uint Blend = Soft, float Lands = -1f, string Limb = "", float[]? Beats = null, float Reach = 1f, ClipHeight.Rule High = ClipHeight.Rule.Treads);
    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", Root = "FAKEROOT";
    private const ClipHeight.Rule Rests = ClipHeight.Rule.Rests;

    private static readonly string[] Shared =
    [
        "GBS_run", "GBS_walk", "GBS_Block", "GBS_Charge", "GBS_Boast1", "GBS_LetsFight1", "GBS_Scold", "GBS_HeyComeHere", "GBS_idlthreat1", "GBS_idlthreat2", "GBS_KnifeAttack1", "GBS_HitFd", "GBS_HitFd1", "GBS_HitFd2", "GBS_HitFd3",
        "GBS_Kicked1", "GBS_Kicked2", "GBS_KnockDwFd", "GBS_KnockDwPch1", "GBS_KnockDwPch2", "GBS_KnockDwPch3", "GBS_KnockDwKck1", "GBS_KnockDwKck2", "GBS_KnockDwKck5", "GBS_BigHitFd20m", "GBS_LieGround", "GBS_Fall", "GBS_FallGround", "GBS_GetUpB",
        "GBS_GrdStun", "GBS_Tired", "GBS_IdlNm", "GBS_WebBlindHit", "GBS_WebBlindLoop", "GBS_WebBlindBreak"
    ];

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, School.Own, Idle, Round: true, Blend: Slow), new("Walk", Foot, School.Own, "gbs_walk", Round: true), new("RUN", Foot, School.Own, "gbs_run", Round: true),
        new("Fidget1", Foot, School.Own, "gbs_boast1"), new("Fidget2", Foot, School.Own, "gbs_letsfight1"), new("Fidget3", Foot, School.Own, "gbs_scold"), new("Fidget4", Foot, School.Own, "gbs_idlthreat2"), new("Fidget5", Foot, School.Own, "gbs_heycomehere"),
        new("JumpLaunch", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, High: ClipHeight.Rule.Keeps), new("JumpToSwing", Aloft, School.Acrobat, "ss_jmplnch", 0.2f, 0.5f, High: ClipHeight.Rule.Keeps), new("JumpToFly", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Slow, High: Rests),
        new("JumpToFlyNoBlend", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, Blend: Hard, High: Rests), new("CombatFall", Aloft, School.Acrobat, "ss_jmplnch", 0.93f, 0.93f, Round: true, High: Rests),
        new(Soars, Aloft, School.Acrobat, "ss_jmplchfd", 0.27f, 0.27f, Round: true, Blend: Soft, High: Rests),
        new("StdJumpLandToIdl", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, High: Rests), new("StdJumpLandToRun", Landing, School.Acrobat, "ss_jmplndfd", 0.27f, 0.55f, High: Rests),
        new(Guards, Guard, School.Own, "gbs_block", 0.1f, End, Round: true), new(Parries, Parry, School.Own, "gbs_block", 0f, 0.4f),
        new(Fires + "UpLt", Foot, School.Own, "sh_gunfireuplt", 0f, 0.6f), new(Fires + "UpRt", Foot, School.Own, "sh_gunfireuprt", 0f, 0.6f), new(Fires + "DnLt", Foot, School.Own, "sh_gunfirednlt", 0f, 0.6f), new(Fires + "DnRt", Foot, School.Own, "sh_gunfirednrt", 0f, 0.6f),
        new(Overloads + "UpLt", Foot, School.Own, "sh_aimgunfireuplt", 0.58f, 1.6f), new(Overloads + "UpRt", Foot, School.Own, "sh_aimgunfireuprt", 0.58f, 1.6f), new(Overloads + "DnLt", Foot, School.Own, "sh_aimgunfirednlt", 0.58f, 1.6f), new(Overloads + "DnRt", Foot, School.Own, "sh_aimgunfirednrt", 0.58f, 1.6f),
        new(Gathers, Foot, School.Own, "sh_webgunbreak", 0.3f, 0.8f, Round: true), new(Bursts, Foot, School.Own, "sh_webgunbreak", 0.8f, End, 1.1f),
        new("fall_subdued", "fall_subdued", School.Own, "gbs_knockdwfd"), new("lie_subdued", "lie_subdued", School.Own, "gbs_lieground", Round: true),

        new(Punch1, Punch1, School.Skins, "gbs_gunattack2", 0.42f, 1.35f, 1.2f, Lands: 0.26f, Limb: RightHand, Beats: [0.36f, 0.44f, 0.52f]), new(Punch2, Punch2, School.Own, "gbs_knifeattack1", 0.48f, 1.3f, 1.2f, Lands: 0.24f, Limb: RightHand, Beats: [0.35f, 0.43f, 0.52f]),
        new(Punch3, Punch3, School.Spidey, "usmpch_1", 0.04f, 0.9f, Lands: 0.23f, Limb: RightHand, Beats: [0.38f, 0.48f, 0.58f]), new(Vibrates, Vibrates, School.Spidey, "usmpch_3", 0.04f, End, Lands: 0.23f, Limb: LeftHand, Beats: [0.5f, 0.6f, 0.7f]),
        new(Hook, Hook, School.Spidey, "usmpch_2", 0.04f, 0.9f, Lands: 0.23f, Limb: LeftHand, Beats: [0.4f, 0.5f, 0.6f]), new(Smash, Smash, School.Boss, "gftboss_punrstab", 0.4f, End, 1.15f, Lands: 0.32f, Limb: RightHand, Beats: [0.55f, 0.65f, 0.75f]),
        new(Uppercut, Uppercut, School.Spidey, "usmsuperpch", 0.04f, End, Lands: 0.23f, Limb: RightHand, Beats: [0.75f, 0.85f], High: ClipHeight.Rule.Keeps),
        new(Lunge, Lunge, School.Fists, "gftbb_tonfuattack1", 0.2f, 1.5f, 1.15f, Lands: 0.43f, Limb: RightHand, Beats: [0.6f, 0.7f, 0.8f]),
        new(Drops, Drops, School.Spidey, "usmairthrustpchhit", 0f, Lands: 0.2f, Limb: RightHand, Beats: [0.6f, 0.75f], High: ClipHeight.Rule.Keeps),
        new(Shoves, Shoves, School.Own, Straight, 0f, 0.75f, 1.1f, Lands: 0.1f, Limb: RightHand, Beats: [0.45f, 0.55f]),
        new(RollsLeft, RollsLeft, School.Own, "sh_rolldodgelt", 0.06f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f]), new(RollsRight, RollsRight, School.Own, "sh_rolldodgert", 0.06f, 0.95f, 1.15f, Beats: [0.5f, 0.6f, 0.7f]),
        new(FlipsBack, FlipsBack, School.Acrobat, "ss_jmpflipb", 0.15f, 1.3f, 1.2f, Beats: [0.75f, 0.85f, 0.95f]), new(FlipsOver, FlipsOver, School.Acrobat, "ss_jmpflipftwist", 0.15f, 1.35f, 1.2f, Beats: [0.8f, 0.9f, 1f], Reach: 0.95f)
    ];

    private readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius = 0.5f, Style Style = Style.Blow, Approach Approach = Approach.Step, float Away = 0f, float Up = 0f);
    private const uint AnyWay = 0x7FA00000, Ahead = 0x60000000, ToRight = 0x06000000, ToLeft = 0x01800000, Behind = 0x18000000 | MoveTree.Still;
    private const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    private const float Near = 3.2f, Far = 9f;
    private static readonly string[] Dodged = [RollsLeft, RollsRight, FlipsBack, FlipsOver], Ends = [Vibrates, Uppercut, Smash, Lunge, Drops, Shoves], Still = [Foot, Landing, Guard], Fresh = [.. Still, .. Ends, .. Dodged], Links = [Punch1, Punch2, Punch3, Hook];

    private static readonly Strike[] Strikes =
    [
        new(Punch1, Punch, Fresh, 0f, Near, 6f, "Wounded_Left", 1.15f), new(Punch2, Punch, [Punch1], 0f, Near, 6f, "Wounded_Right", 1.2f), new(Punch3, Punch, [Punch2], 0f, Near, 8f, "Wounded_Big_Left", 1.15f),
        new(Vibrates, Punch, [Punch3], 0f, Near, 15f, "Knock_Down_Blow", 1.25f, 0.9f, Style.Heavy, Away: 14f, Up: 4f),
        new(Hook, Kick, Fresh, 0f, Near, 8f, "Wounded_Big_Right", 1.15f), new(Smash, Kick, [Hook], 0f, Near, 12f, "Knock_Down_Blow", 1.2f, 0.8f, Style.Heavy, Away: 5f, Up: 5f), new(Uppercut, Kick, [Smash, Punch1, Punch2, Punch3], 0f, Near, 14f, "Blast_Up", 1.1f, 0.7f, Style.Heavy, Away: 2f, Up: 12f),
        new(Vibrates, Punch, [Hook, Smash], 0f, Near, 15f, "Knock_Down_Blow", 1.25f, 0.9f, Style.Heavy, Away: 14f, Up: 4f),
        new(Lunge, Punch, Fresh, Near, Far, 10f, "Knock_Down_Blow", 1.3f, 0.6f, Style.Heavy, Away: 8f, Up: 3f), new(Lunge, Kick, Fresh, Near, Far, 10f, "Knock_Down_Blow", 1.3f, 0.6f, Style.Heavy, Away: 8f, Up: 3f),
        new(Drops, Punch, [Aloft], 0f, 14f, 10f, "Knock_Down_Blow", 1.2f, 0.7f, Style.Heavy, Approach.Leap), new(Drops, Kick, [Aloft], 0f, 14f, 10f, "Knock_Down_Blow", 1.2f, 0.7f, Style.Heavy, Approach.Leap),
        new(Shoves, Grab, [.. Fresh, .. Links], 0f, Near + 0.8f, 9f, "Knock_Down_Blow", 1.4f, 1.1f, Style.Heavy, Away: 17f, Up: 5f),
        new(Vibrates, Punch, [Parry], 0f, 5f, 17f, "Knock_Down_Blow", 1.25f, 1f, Style.Heavy, Away: 15f, Up: 4f), new(Uppercut, Kick, [Parry], 0f, 5f, 16f, "Blast_Up", 1.1f, 0.8f, Style.Heavy, Away: 2f, Up: 13f)
    ];

    private static readonly (string Kind, uint Push)[] Dodges = [(RollsLeft, ToLeft), (RollsRight, ToRight), (FlipsBack, Behind), (FlipsOver, Ahead)];

    internal static string Clip(string state) => Prefix + state;

    internal static Vector2? Force(string kind) => Array.Find(Strikes, s => s.Kind == kind) is { Up: > 0f } strike ? new Vector2(strike.Away, strike.Up) : null;

    internal static Shocker Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Shocker.Pack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Shocker.Scene).Instantiate<Shocker>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var built) is not Skeleton3D rig || built == null || !built.HasAnimation(Idle)) throw new InvalidDataException("Shocker has no clips.");
            visual.AddChild(rig);
            var library = new AnimationLibrary();
            foreach (var clip in built.GetAnimationList()) library.AddAnimation(clip, (Animation)built.GetAnimation(clip).Duplicate());
            foreach (string clip in Shared)
                if (assets.Borrow(model, GameAssets.Hash(clip)) is var (found, moved, _) && !library.HasAnimation(found)) library.AddAnimation(found, (Animation)moved.Duplicate());

            float stature = RootPath.Of(library.GetAnimation(Idle))?.Floor(0f) ?? visual.Position.Y;
            var height = new ClipHeight(rig, stature);
            var schools = new Dictionary<School, (AnimationLibrary Clips, Dictionary<string, ClipSignal[]> Heard)> { [School.Own] = (library, Signals(home, library, names)) };
            foreach (var clip in library.GetAnimationList()) if (clip != "RESET") height.Level(library.GetAnimation(clip), ClipHeight.Rule.Treads);
            foreach (var (which, pack, whose) in new[] { (School.Skins, Skins, "GANG_SKIN_LT"), (School.Mercs, Mercs, "GANG_MERCS_BASE"), (School.Fists, Gang, "GANG_FTB_BASE"), (School.Boss, Gang, "Gang_FTB_boss"), (School.Spidey, Teacher, Teacher), (School.Acrobat, Acrobat, "sable") })
                schools[which] = Learn(assets, Pack(pack), whose, rig, Pieces.Where(p => p.From == which).Select(p => p.Clip).Distinct().ToArray());
            var own = new MoveSet(assets, home, library, Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var signals = new Dictionary<string, ClipSignal[]>(schools[School.Own].Heard);
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var (clip, until, speed) in new[] { ("gbs_hitfd", 0.5f, 1.2f), ("gbs_hitfd1", 0.55f, 1.2f), ("gbs_hitfd2", 0.55f, 1.2f), ("gbs_hitfd3", 0.5f, 1.2f), ("gbs_tired", 0.15f, 1f) })
            {
                if (!library.HasAnimation(clip)) continue;
                string made = Prefix + "brief_" + clip;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(clip), 0f, until, false, speed));
                foreach (var state in kinds.Keys.Where(s => string.Equals(states[s].AsString(), clip, StringComparison.OrdinalIgnoreCase)).ToArray()) states[state] = made;
            }
            string straight = own.All.Select(m => m.Clip).FirstOrDefault(c => own.Aimed(c)?.HighRight.Contains("sh_gunfire", StringComparison.OrdinalIgnoreCase) == true) ?? "sh_gunfireuprt";
            foreach (var piece in Pieces)
            {
                var (clips, heard) = schools[piece.From];
                var clip = ClipWork.Cut(clips.GetAnimation(piece.Clip == Straight ? straight : piece.Clip), piece.Start, piece.Stop, piece.Round, piece.Speed);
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
            body.IdleWeights = new Dictionary<string, float> { ["Fidget1"] = 0.06f, ["Fidget2"] = 0.05f, ["Fidget3"] = 0.04f, ["Fidget4"] = 0.06f, ["Fidget5"] = 0.05f, ["idle"] = 0.74f };
            body.Tuning = Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, Name), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20)) });
            body.Equip(rig, new ShockerEffects(assets), Aims(own));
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
        if (assets.School(model) is not (var theirs, var frame)) throw new InvalidDataException($"Nobody of {whose} teaches Shocker.");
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
        if (!falls.TryGetValue(Shocker.Flung, out var flung)) flung = falls.Values.FirstOrDefault();
        if (flung == null) return falls;
        falls[Shocker.Flung] = flung;
        falls[Shocker.Tumbles] = flung with { Force = 8f, Rise = 12f };
        return falls;
    }

    private static ClipSignal[] Marked(Piece piece, ClipSignal[] heard)
    {
        var marks = new List<ClipSignal>();
        foreach (var signal in heard)
            if (signal.Time >= piece.Start - 0.001f && signal.Time <= piece.Stop + 0.001f && (signal.Is("FOOTSTEP_L") || signal.Is("FOOTSTEP_R") || signal.Is("SOUND_GROUP") && signal.Arg(0).ToLowerInvariant() is "kick" or "leg" or "arm" or "jump_launch" or "jump_land" or "bodyfall" or "shocker_flip_1" or "shocker_flip_exert"))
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

    private static (AimedClip Fires, AimedClip Overloads) Aims(MoveSet own)
    {
        AimedClip Of(string clip, string state)
        {
            var known = own.All.Select(m => own.Aimed(m.Clip)).FirstOrDefault(a => a != null && a.HighRight.Contains(clip, StringComparison.OrdinalIgnoreCase));
            string[] parts = Array.ConvertAll(Corners, corner => Clip(state + corner));
            return new AimedClip(parts[0], parts[1], parts[2], parts[3], known?.Lowest ?? -0.5f, known?.Rise ?? 1f, known?.Leftmost ?? -0.5f, known?.Sweep ?? 1f);
        }
        return (Of("sh_gunfire", Fires), Of("sh_aimgunfire", Overloads));
    }

    private static SoundTable Heard(GameAssets assets, byte[] entity, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["S02_WORKOUT", "S02_WORKOUT_EN", "STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        string[] exerts = ["Shocker_Roll_Exert1", "Shocker_Roll_Exert2", "Shocker_Roll_Exert3"], pains = [.. Enumerable.Range(1, 8).Select(i => $"REA_01HR{i:00}_MTB_hit")], falls = [.. Enumerable.Range(1, 3).Select(i => $"REA_01KO{i:00}_MTB_ko")];
        foreach (string group in new[] { "exert_pain", "exert_hit", "pain", "biped_physics_start" }) sounds.Add(group, pains);
        sounds.Add("ko", falls);
        foreach (string group in new[] { "exert_a", "exert_b", "exert_big", "exert_long", "exert_jump", "exert_attack", "shocker_exerts", "Shocker_Flip_Exert" }) sounds.Add(group, exerts);
        foreach (string silent in new[] { "taunt", "get_wet", "jump_launch" }) sounds.Add(silent);
        foreach (var (group, samples) in new (string, string[])[]
        {
            ("Shocker_Flip_1", ["misco007", "misco008", "misco009", "misco010"]), ("shocker_blast", ["GUN_SHOCKER_BLAST"]), ("shocker_boom", ["BEE_SHOCKWAVE_EXPLO"]), ("shocker_quake", ["RHI_StompShock_1"]), ("shocker_charge", ["ElectroBubbleCharge"]),
            ("shocker_hum", ["SFX_Electrical_loop"]), ("shocker_threat", ["S02_04CN06_SHO_IllKillYou"]), ("punch_blocked", ["punch_blocked"])
        }) sounds.Add(group, samples);
        sounds.Preload(["whoosh", "impact", "Shocker_Flip_1", "shocker_blast", "shocker_boom", "shocker_quake", "shocker_charge", "shocker_hum", "shocker_exerts", "punch_blocked"]);
        return sounds;
    }
}
