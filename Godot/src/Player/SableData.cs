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

internal static class SableData
{
    private const string Home = "PK_V04_VENOM_VS_SILVER_SABLE", Name = "sable", Teacher = "ULTIMATE_SPIDERMAN";
    internal const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "SABLE_ALOFT", Guard = "SABLE_GUARD", Parry = "SABLE_PARRY";
    private const uint Soft = 0x40, Hard = 0x20, Drawn = 0x1F0;

    private readonly record struct Piece(string State, string Clip, float From, float To, string Kind, bool Round = false, uint Blend = Soft);

    private static readonly Piece[] Pieces =
    [
        new("Walk", "ss_walk", 0f, 9f, Foot, true), new("RUN", "ss_run", 0f, 9f, Foot, true),
        new("JumpLaunch", "ss_jmplnch", 0.2f, 9f, Aloft), new("JumpToSwing", "ss_jmplnch", 0.2f, 0.5f, Aloft), new("JumpToFly", "ss_jmplnch", 0.93f, 0.93f, Aloft, true),
        new("Plunge", "ss_jmplndfd", 0.15f, 0.15f, Aloft, true, 0x80),
        new("StdJumpLandToIdl", "ss_jmplndfd", 0.27f, 9f, Landing), new("StdJumpLandToRun", "ss_jmplndfd", 0.27f, 0.6f, Landing),
        new(Sable.WallKick, "ss_bckflp_1lch", 0.3f, 9f, Aloft), new(Sable.Grabs, "ss_fly2swg", 0f, 9f, Aloft), new("SwingReelUp", "ss_fly2swg", 0.2f, 0.2f, Aloft, true),
        new(Sable.LetsGo, "ss_swg2fly", 0f, 9f, Aloft), new(Sable.Hauled, "ss_fly2swg", 0.3f, 0.3f, Aloft, true),
        new(Sable.Guards, "ss_block", 0.1f, 0.4f, Guard), new(Sable.GuardsOn, "ss_blockidl", 0f, 9f, Guard, true), new(Sable.Parried, "ss_block", 0.12f, 0.45f, Parry),
        new(Sable.Fidget, "ss_taunt", 0f, 9f, Foot),
        new("fall_subdued", "ss_knockdwfd", 0f, 9f, "fall_subdued"), new("lie_subdued", "ss_idluncon", 0f, 9f, "lie_subdued", true)
    ];

    private static readonly float[] Swinging = [0.27f, 0.27f, 0.28f, 0.31f, 0.37f, 0.45f, 0.53f, 0.6f, 0.666f, 0.666f, 0.666f, 0.6f];

    internal readonly record struct Strike(string Name, string Clip, float Lands, string Limb, string Reaction, float Damage, float Apart, uint Button, string[] After, float Near, float Far, float[] Beats,
        Approach Approach = Approach.Step, bool Joined = false, bool Heavy = false);

    private const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", LeftFoot = "BIP01 L FOOT", RightFoot = "BIP01 R FOOT";
    private const uint Punch = 1, Kick = 2, Grab = 0x10, Jump = 0x20;
    private const float Reach = 2.9f, Leap = 9f;
    private static readonly string[] Ends = ["Cartwheel", "SpinKick", "AxeKick", "Roundhouse", "PopKick", "LowSpin", "FlyingKick", "DropKick", "Throw", "CounterLeft", "CounterRight"];
    private static readonly string[] Fresh = [Foot, Landing, Guard, .. Ends];

    internal static readonly Strike[] Strikes =
    [
        new("Jab", "ss_multi_pch1", 0.1f, LeftHand, "Wounded_Right", 5f, 1.05f, Punch, Fresh, 0f, Reach, []),
        new("Cross", "ss_multi_pch2", 0.07f, RightHand, "Wounded_Left", 5f, 1.05f, Punch, ["Jab"], 0f, Reach, [], Joined: true),
        new("HighKick", "ss_multi_kck1", 0.3f, RightFoot, "Wounded_Big_Right", 5f, 1.25f, Punch, ["Cross"], 0f, Reach, [], Joined: true),
        new("Sweep", "ss_multi_kck2", 0.3f, LeftFoot, "Wounded_Big_Left", 5f, 1.2f, Punch, ["HighKick"], 0f, Reach, [], Joined: true),
        new("Cartwheel", "ss_multi_kck3", 0.23f, LeftFoot, "Knock_Down_Blow", 7f, 1.3f, Punch, ["Sweep"], 0f, Reach, [0.45f, 0.55f], Joined: true, Heavy: true),
        new("TurnKick", "ss_combokick1", 0.4f, LeftFoot, "Wounded_Big_Right", 5f, 1.4f, Kick, Fresh, 0f, 4.5f, [0.55f]),
        new("HandKick", "ss_combokick2", 0.33f, RightFoot, "Wounded_Big_Left", 5f, 1.4f, Kick, ["TurnKick", "LowSpin"], 0f, 4.5f, [0.55f]),
        new("SpinKick", "ss_combokick3", 0.53f, RightFoot, "Knock_Down_Blow", 7f, 1.4f, Kick, ["HandKick"], 0f, 4.5f, [0.75f, 0.9f], Heavy: true),
        new("Roundhouse", "ss_roundhouse", 0.3f, RightFoot, "Wounded_Big_Mid", 5f, 1.3f, Kick, ["Jab"], 0f, Reach, [0.5f, 0.65f, 0.8f]),
        new("AxeKick", "ss_countlt", 0.57f, LeftFoot, "Knock_Down_Blow", 7f, 1.2f, Kick, ["Cross"], 0f, Reach, [0.8f, 0.95f, 1.1f, 1.25f], Heavy: true),
        new("PopKick", "ss_kckpopupl_test", 0.2f, LeftFoot, "Blast_Up", 7f, 1.1f, Kick, ["HighKick", "Sweep"], 0f, Reach, [0.5f, 0.6f, 0.7f], Heavy: true),
        new("LowSpin", "ss_countrt", 0.5f, RightFoot, "Wounded_Big_Left", 6f, 1.3f, Punch, ["TurnKick", "HandKick"], 0f, Reach, [0.8f, 0.95f, 1.1f, 1.25f]),
        new("FlyingKick", "ss_knockbkkickleap", 0.43f, RightFoot, "Knock_Down_Blow", 6f, 1.2f, Punch, Fresh, Reach, Leap, [0.65f, 0.8f], Heavy: true),
        new("SpinKick", "ss_combokick3", 0.53f, RightFoot, "Knock_Down_Blow", 7f, 1.4f, Kick, Fresh, 4.5f, Leap, [0.75f, 0.9f], Heavy: true),
        new("DropKick", "ss_jmpflipkck", 0.2f, RightFoot, "Knock_Down_Blow", 6f, 1.2f, Punch, [Aloft], 0f, 14f, [0.6f, 0.8f], Approach.Leap, Heavy: true),
        new("DropKick", "ss_jmpflipkck", 0.2f, RightFoot, "Knock_Down_Blow", 6f, 1.2f, Kick, [Aloft], 0f, 14f, [0.6f, 0.8f], Approach.Leap, Heavy: true),
        new("Throw", "ss_defkckthrow", 0.33f, RightFoot, "Knock_Down_Blow", 8f, 0.85f, Grab, [.. Fresh, "Jab", "Cross", "HighKick", "TurnKick", "HandKick"], 0f, Reach, [1.05f, 1.15f], Heavy: true),
        new("CounterLeft", "ss_countlt", 0.57f, LeftFoot, "Knock_Down_Blow", 10f, 1.2f, Punch, [Parry], 0f, 5f, [0.8f, 0.95f, 1.1f, 1.25f], Heavy: true),
        new("CounterRight", "ss_countrt", 0.5f, RightFoot, "Knock_Down_Blow", 10f, 1.3f, Kick, [Parry], 0f, 5f, [0.8f, 0.95f, 1.1f, 1.25f], Heavy: true)
    ];

    private const uint Ahead = 0x60000000, Behind = 0x18000000 | MoveTree.Still, ToRight = 0x06000000, ToLeft = 0x01800000;
    internal static readonly (string Name, string Clip, uint Push, float Reach)[] Dodges =
        [(Sable.RollsLeft, "ss_dodgerolllt", ToLeft, 1f), (Sable.RollsRight, "ss_dodgerollrt", ToRight, 1f), (Sable.FlipsBack, "ss_dodgebkflip", Behind, 1f), (Sable.FlipsOver, "ss_jmpflipf", Ahead, 0.62f)];

    internal static Sable Create(GameAssets assets)
    {
        if (!assets.TryGet($"game://packs/pc/{Home}.PCPACK", out var pack)) throw new InvalidDataException("Missing " + Home);
        var names = assets.Mount.HashNames;
        GameEntry Resource(uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name))
            ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        var body = GD.Load<PackedScene>(HeroRole.Sable.Scene).Instantiate<Sable>();
        try
        {
            var model = Resource(21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null) throw new InvalidDataException("Silver Sable has no clips.");
            visual.AddChild(rig);
            var player = visual.GetNode<AnimationPlayer>("AnimationPlayer");
            var moves = new MoveSet(assets, pack, library, Name);
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var signals = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in pack.Children.Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) signals[clip] = found;

            var own = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) own.AddAnimation(clip, library.GetAnimation(clip));
            player.AddAnimationLibrary("", own);
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, Variant clip, uint kind, uint blend, uint way) =>
                (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in moves.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);

            foreach (var piece in Pieces)
            {
                string clip = "sable_" + piece.State;
                own.AddAnimation(clip, Cut(library.GetAnimation(piece.Clip), piece.From, piece.To, piece.Round));
                State(piece.State, clip, GameAssets.Hash(piece.Kind), piece.Blend, 0);
                if (signals.TryGetValue(piece.Clip, out var heard))
                    signals[clip] = [.. heard.Where(s => s.Time >= piece.From && s.Time <= piece.To && Heard(s) && !(piece.State == Sable.Fidget && s.Is("SAY_SOUND_GROUP"))).Select(s => s with { Time = s.Time - piece.From })];
            }
            var poses = new string[Swinging.Length];
            for (int i = 0; i < poses.Length; ++i) own.AddAnimation(poses[i] = $"sable_swing{i}", Cut(library.GetAnimation("ss_fly2swg"), Swinging[i], Swinging[i], true));
            State("Swing_Cycle_A", poses, GameAssets.Hash(Aloft), Soft, 0);

            var table = new List<Attack>();
            float stature = RootPath.Of(library.GetAnimation("ss_idl"))?.Floor(0f) ?? 1.06f;
            foreach (var strike in Strikes)
            {
                Learn(strike.Name, strike.Clip, strike.Lands, strike.Limb, strike.Beats, strike.Joined ? Hard : Soft);
                RootPath.Level(own.GetAnimation("sable_" + strike.Name), strike.Approach == Approach.Leap ? null : stature, stature);
                if (strike.Name == "FlyingKick") RootPath.Reach(own.GetAnimation("sable_" + strike.Name), 0.4f, strike.Lands);
                var after = Array.ConvertAll(strike.After, name => new Link(KindOf(name), Known(name), Known(name) ? Early(name) : 0f, 2f));
                bool aloft = strike.Approach == Approach.Leap;
                var blow = new Attack(KindOf(strike.Name), strike.Name, strike.Reaction, "Dodge", strike.Damage, strike.Heavy ? Style.Heavy : Style.Blow, strike.Approach, strike.Apart, 0.5f, 3f, false,
                    new Cue(AnyWay, strike.Button, 0, strike.Near, strike.Far, aloft ? -4f : 0f, aloft ? 14f : 3f, 0, after));
                table.Add(blow);
                if (!aloft && strike.Near == 0f && strike.Button != Grab && Array.IndexOf(strike.After, Parry) < 0)
                    table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Far = 1000f, High = 1000f } });
            }
            foreach (var (name, clip, push, reach) in Dodges)
            {
                Learn(name, clip, float.PositiveInfinity, "", name == Sable.FlipsOver ? [1f, 1.15f, 1.3f] : [0.6f, 0.75f], Soft);
                RootPath.Reach(own.GetAnimation("sable_" + name), reach);
                table.Add(new Attack(KindOf(name), name, "", "", 0f, Style.Pose, Approach.None, 0f, 0.3f, 2f, false,
                    new Cue(push, Jump, MoveTree.Anybody, 0f, 1000f, 0f, 1000f, 0, [.. Strikes.Select(s => s.Name).Distinct().Select(s => new Link(KindOf(s), false, 0f, 0f))])));
            }

            (body.States, body.Kinds, body.Ways, body.Repertoire) = (states, kinds, ways, table);
            foreach (var move in table) body.Moves.TryAdd(move.Category, move);
            byte[] logic = MoveSet.Named(assets, pack, 3, Name)!.ReadBytes(4 << 20);
            var falls = Fall.States(logic, names).ToDictionary(f => f.Key, f => f.Value);
            if (falls.TryGetValue(Sable.Flung, out var flung)) falls[Sable.Tumbles] = flung with { Force = 8f, Rise = 12f };
            (body.Logic, body.Limps) = (moves.Rules, falls);
            body.IdleWeights = new Dictionary<string, float> { [Sable.Fidget] = 0.08f, ["idle"] = 0.92f };
            body.SwingRules = Ropes();
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);

            body.Tuning = Learned(assets);
            byte[] entity = Resource(4, Name).ReadBytes(16 << 20);
            if (Health.Find(entity) is { } most) body.Health.Refill(most);
            body.Impacts = new(Resource(4, Name), entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = Heard(assets, entity) });
            body.Equip(assets, pack, rig, moves);
            GD.Print($"[Player] {model.Name}, {clips.Count} clips, {states.Count} animation states.");
            return body;

            void Learn(string name, string clip, float lands, string limb, float[] beats, uint blend)
            {
                string mine = "sable_" + name;
                if (own.HasAnimation(mine)) return;
                var copy = Cut(library!.GetAnimation(clip), 0f, 99f, false);
                var heard = signals.GetValueOrDefault(clip, []).Where(Heard).ToList();
                if (float.IsFinite(lands))
                {
                    copy.SetMeta("attack_times", new[] { lands });
                    heard.Add(new ClipSignal(lands, "ATTACK", limb, []));
                    heard.Add(new ClipSignal(MathF.Max(0f, lands - 0.1f), "MO_START", limb, []));
                    if (!heard.Exists(s => s.Is("ATTACK_IMPACT_SOUND"))) heard.Add(new ClipSignal(0f, "ATTACK_IMPACT_SOUND", "FAKEROOT", ["impact", "HIGH"]));
                }
                if (beats.Length > 0) copy.SetMeta("chain_times", beats);
                own.AddAnimation(mine, copy);
                signals[mine] = [.. heard.OrderBy(s => s.Time)];
                State(name, mine, KindOf(name), blend, float.IsFinite(lands) ? Drawn : 0u);
            }
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private const uint AnyWay = 0x7FA00000;
    private static uint KindOf(string name) => GameAssets.Hash(Known(name) || Dodges.Any(d => d.Name == name) ? "SABLE_" + name : name);
    private static bool Known(string name) => Strikes.Any(s => s.Name == name);
    private static float Early(string name) => Ends.Contains(name) ? 0f : -1f;

    private static bool Heard(ClipSignal signal) => signal.Is("SOUND_GROUP") || signal.Is("SAY_SOUND_GROUP") || signal.Is("FOOTSTEP_L") || signal.Is("FOOTSTEP_R") || signal.Is("ATTACK_IMPACT_SOUND");

    private static Map Ropes()
    {
        static Godot.Collections.Array Only(string state) => [new Map { ["previous"] = "", ["parameters"] = Array.Empty<int>(), ["bounds"] = Array.Empty<float>(), ["choices"] = new Map { [state] = 1f } }];
        return new Map { ["Swing_Launch"] = Only(Sable.Grabs), ["Jump_From_Swing"] = Only(Sable.LetsGo), ["lead_frames"] = new Map { ["Swing_Launch"] = 0f } };
    }

    private static Tuning Learned(GameAssets assets)
    {
        var tuning = new Tuning();
        if (assets.TryGet($"game://packs/pc/{Teacher}.PCPACK", out var teacher) && teacher.Children.FirstOrDefault(e => e.Type == 56 && e.Hash == GameAssets.Hash("Spidey")) is { } table)
            tuning = HeroData.ReadTuning(table.ReadBytes(1 << 20), assets.Mount.HashNames);
        foreach (string never in new[] { "crawl", "wall_run", "web_tie", "web_yank", "super_jump" }) tuning["loco_allow_" + never] = 0f;
        (tuning["jump_run_height"], tuning["jump_run_distance"]) = (2.7f, 9f);
        (tuning["jump_to_swing_height"], tuning["jump_to_swing_distance"]) = (2.8f, 12f);
        (tuning["jump_off_wall_height"], tuning["jump_off_wall_distance"]) = (3.4f, 9f);
        (tuning["jump_fast_swing_height"], tuning["has_dive_fall"]) = (2.5f, 0f);
        tuning["always_apply_subdue"] = 1f;
        return tuning;
    }

    private static SoundTable Heard(GameAssets assets, byte[] entity)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        if (assets.TryGet($"game://packs/pc/{Teacher}.PCPACK", out var teacher) && teacher.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(Teacher)) is { } other)
            sounds.Borrow(other.ReadBytes(16 << 20));
        sounds.Add("biped_physics_start", "SIL_Pain_2", "SIL_Pain_3", "SIL_Pain_5");
        sounds.Add("punch_blocked", "punch_blocked");
        sounds.Add("cable_shot", "GUN_Sable_dart");
        sounds.Add("cable_runs", "WebZip_1", "WebZip_2", "WebZip_3");
        sounds.Add("cable_bites", "BR_METALIC_SML_1");
        sounds.Add("blaster_gathers", "ELEC_ZapSpidey_Charge");
        sounds.Preload(["exert_a", "exert_jump", "pain", "ko", "kick", "leg", "arm", "impact", "jump_launch", "jump_land", "taunt", "cable_shot", "cable_runs", "cable_bites", "punch_blocked", "biped_physics_start"]);
        return sounds;
    }

    internal static Animation Cut(Animation from, float start, float end, bool round)
    {
        const float Frame = 1f / 30f;
        float whole = (float)from.Length;
        end = MathF.Min(end, whole);
        bool pose = end - start < 0.5f * Frame;
        var cut = new Animation { Length = pose ? 4f * Frame : end - start, Step = from.Step, LoopMode = round ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };
        for (int track = 0; track < from.GetTrackCount(); ++track)
        {
            var kind = from.TrackGetType(track);
            if (kind is not (Animation.TrackType.Position3D or Animation.TrackType.Rotation3D or Animation.TrackType.Scale3D)) continue;
            int made = cut.AddTrack(kind);
            cut.TrackSetPath(made, from.TrackGetPath(track));
            cut.TrackSetInterpolationType(made, from.TrackGetInterpolationType(track));
            Key(made, track, start, 0f);
            if (pose) continue;
            for (int key = 0; key < from.TrackGetKeyCount(track); ++key)
                if ((float)from.TrackGetKeyTime(track, key) is var time && time > start + 0.001f && time < end - 0.001f) Key(made, track, time, time - start);
            Key(made, track, end, end - start);
        }
        RootPath.Copy(from, cut, start, pose ? start : end);
        if (from.HasMeta("forward_distance") && start == 0f && end == whole) cut.SetMeta("forward_distance", from.GetMeta("forward_distance"));
        return cut;

        void Key(int to, int track, float time, float at)
        {
            switch (from.TrackGetType(track))
            {
                case Animation.TrackType.Position3D: cut.PositionTrackInsertKey(to, at, from.PositionTrackInterpolate(track, time)); break;
                case Animation.TrackType.Rotation3D: cut.RotationTrackInsertKey(to, at, from.RotationTrackInterpolate(track, time)); break;
                default: cut.ScaleTrackInsertKey(to, at, from.ScaleTrackInterpolate(track, time)); break;
            }
        }
    }
}
