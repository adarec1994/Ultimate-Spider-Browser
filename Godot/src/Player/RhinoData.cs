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

internal static class RhinoData
{
    internal const string Name = "RHINO", Idle = "rhinoidl";
    internal const string Charging = "Rhino_Charge", Skidding = "Rhino_Skid", Crashing = "Rhino_Crash", Leaping = "Rhino_Leap", Soaring = "Rhino_Soar", Touching = "Rhino_Touch", Diving = "Rhino_Dive", Slamming = "Rhino_Slam", Reeling = "Rhino_Reel",
        Grabbing = "Rhino_Grab", Holding = "Rhino_Hold", Smashing = "Rhino_Smash", Hurling = "Rhino_Hurl", Grinding = "Rhino_Grind", Hoisting = "Rhino_Hoist", Lifted = "Rhino_Lifted", TossingHigh = "Rhino_Toss_High", Tossing = "Rhino_Toss", TossingBack = "Rhino_Toss_Back", TossingLeft = "Rhino_Toss_Left", TossingRight = "Rhino_Toss_Right";
    private const string Owner = "RHINO_PHASE2", Elder = "VENOM";
    internal const string Foot = "Idle_Walk_Run", Landing = "JUMP_LAND", Aloft = "RHINO_ALOFT", Hurt = "RHINO_HURT";
    internal const uint Soft = 0x40, Hard = 0x20, Slow = 0x80;
    private const uint Drawn = 0x1F0;
    internal const float End = 99f;
    internal const string LeftHand = "BIP01 L HAND", RightHand = "BIP01 R HAND", RightFoot = "BIP01 R FOOT", Head = "BIP01 HEAD", Root = "FAKEROOT";

    internal readonly record struct Part(string Clip, float From = 0f, float To = End, float Speed = 1f);

    internal readonly record struct Piece(string State, string Kind, Part[] Parts, bool Round = false, bool Sway = false, uint Blend = Soft, float[]? Beats = null, (float At, string Type, string Actor, string Args)[]? Marks = null, bool Bare = false, bool Mute = false, float Reach = 1f, float Since = 0f, ClipHeight.Rule High = Keeps);
    internal const ClipHeight.Rule Keeps = ClipHeight.Rule.Keeps, Treads = ClipHeight.Rule.Treads, Rests = ClipHeight.Rule.Rests;

    private static readonly Piece[] Pieces =
    [
        new("idle", Foot, [new(Idle)], Round: true), new("Walk", Foot, [new("rhinowalk")], Round: true), new("RUN", Foot, [new("rhinorun")], Round: true, High: Treads), new("Fidget1", Foot, [new("rhinorunhitwall", 2.9f)], Blend: Slow, High: Treads),
        new(Charging, Charging, [new("rhinochgrun")], Round: true, High: Treads), new(Skidding, Landing, [new("rhinorncharge2idl")], High: Treads), new(Crashing, Crashing, [new("rhinorunhitwall", 0f, 1.25f, 1.2f)], Bare: true, High: Treads),
        new("JumpLaunch", Aloft, [new("rhinouppcut", 0.7f, 0.9f)], Bare: true, Mute: true, High: Rests), new("JumpToFly", Aloft, [new("rhinouppcut", 0.9f, 1.07f, 0.4f)], Sway: true, Bare: true, High: Rests), new("JumpFly", Aloft, [new("rhinouppcut", 0.9f, 1.07f, 0.4f)], Sway: true, Bare: true, High: Rests),
        new("SoftJmpLand", Landing, [new("rhinouppcut", 1.12f, 1.28f)], Bare: true, High: Rests), new("BigJmpLand", Landing, [new("rhinouppcut", 1.12f, 1.43f), new("rhinobighit_out", 0f, End, 0.75f)], Bare: true, High: Rests),
        new(Leaping, Aloft, [new("rhinodashpch", 0.28f, 0.46f)], Bare: true, Mute: true, High: Rests), new(Soaring, Aloft, [new("rhinodashpch", 0.45f, 0.52f, 0.2f)], Sway: true, Bare: true, Mute: true, High: Rests), new(Touching, Landing, [new("rhinodashpch", 0.57f)], Bare: true),
        new(Diving, Aloft, [new("rhinotwopcha", 0.43f, 0.57f, 0.35f)], Sway: true, Bare: true, Mute: true), new(Slamming, Landing, [new("rhinotwopchb", 0.17f), new("rhinotwopchc", 0.2f, End, 1.25f)], Blend: Hard, Bare: true),
        new(Reeling, Hurt, [new("rhinobighit_in", 0f, 0.6f)]), new("fall_subdued", "fall_subdued", [new("rhinorhinocombatbksmashflr", 0.62f, 1.25f)], Bare: true, High: Rests), new("lie_subdued", "lie_subdued", [new("rhinorhinocombatbksmashflr", 1.25f, 2.2f, 0.7f)], Sway: true, Bare: true, Mute: true),

        new(Backhand, Backhand, [new("rhinobackhand", 0.33f, 1.1f, 1.1f), new("rhinobackhand", 1.45f, End, 1.2f)], Beats: [0.4f, 0.5f, 0.6f, 0.7f, 0.85f]),
        new(BackhandLeft, BackhandLeft, [new("rhinobackhandl", 0.36f, 1.1f, 1.1f), new("rhinobackhandl", 1.3f, End, 1.2f)], Beats: [0.4f, 0.5f, 0.6f, 0.7f, 0.85f]),
        new(Pound, Pound, [new("rhinopchpound_new", 0.12f, 0.75f), new("rhinopchpound_new", 1.45f, End, 1.3f)], Beats: [0.65f, 0.8f, 0.95f], Marks: [(0.24f, "ATTACK", RightHand, "")]),
        new(Dash, Dash, [new("rhinodashpch", 0.1f)], Beats: [0.9f, 1f, 1.15f, 1.3f], Marks: [(0.5f, "ATTACK", RightHand, "")], Reach: 0.4f, Since: 0.5f),
        new(Headbutt, Headbutt, [new("rhinoheadbut", 0.1f)], Beats: [0.5f, 0.6f, 0.75f, 0.9f]),
        new(Stomp, Stomp, [new("rhinokckstomp", 0.98f, 1.75f), new("rhinokckstomp", 2.3f, End, 1.5f)], Beats: [0.8f, 0.95f, 1.1f]),
        new(Uppercut, Uppercut, [new("rhinouppcut", 0.32f, 1.43f), new("rhinobighit_out", 0f, End, 0.8f)], Beats: [1.1f, 1.25f, 1.4f]),
        new(Shockwave, Shockwave, [new("rhinotwopcha", 0.1f, End, 1.35f), new("rhinotwopchb"), new("rhinotwopchc", 0.2f, End, 1.3f)], Beats: [0.95f, 1.15f, 1.35f, 1.55f]),
        new(Roar, Roar, [new("rhinoroar", 0.3f, End, 1.1f)], Beats: [1.6f, 1.8f, 2f, 2.2f], Marks: [((0.73f - 0.3f) / 1.1f, "ATTACK", RightHand, "")]),
        new(Bash, Bash, [new("rhinorunbashrt", 0.36f, End, 1.1f)], Reach: 1.9f, High: Treads), new(Ram, Ram, [new("rhinoramrun")], Marks: [(0.3f, "ATTACK", Head, "")], Reach: 1.15f, High: Treads),

        new(Grabbing, Grabbing, [new("rhinosweepgrab", 0.2f, 1.3f, 1.1f)], Bare: true), new(Holding, Foot, [new("rhinosweepgrab", 1.8f, 2.4f, 0.5f)], Sway: true, Bare: true),
        new(Smashing, Smashing, [new("rhinosmash", 0.05f, 1.15f, 1.15f), new("rhinosmash", 2.05f, End, 1.2f)], Bare: true), new(Hurling, Hurling, [new("rhinothrow", 0.12f, 1.6f, 1.25f)], Bare: true),
        new(Grinding, Grinding, [new("rhinokckstompgrba", 0.2f, End, 1.1f)], Bare: true),

        new("Prep_Throw_Prop_State", Foot, [new("rhinograbcar")]), new(Hoisting, Foot, [new("rhinothrowcarfd", 0f, 0.5f)], Blend: Hard, Bare: true, Marks: [(0.5f, "ANIM_ACTION", RightHand, ""), (0.12f, "SOUND_GROUP", Root, "rhi_arm_stuck")], High: Treads), new(Lifted, Foot, [new("rhinothrowcarfd", 0.46f, 0.5f, 0.06f)], Sway: true, Blend: Hard, Bare: true, Mute: true, Marks: [(1.1f, "ANIM_ACTION", RightHand, "")], High: Treads),
        new(TossingHigh, Foot, [new("rhinothrowcarfd", 0.5f)], High: Treads),
        new(Tossing, Foot, [new("rhinothrowcarfd")], High: Treads), new(TossingBack, Foot, [new("rhinothrowcarbk")], High: Treads), new(TossingLeft, Foot, [new("rhinothrowcarlt")], High: Treads), new(TossingRight, Foot, [new("rhinothrowcarrt")], High: Treads)
    ];

    internal readonly record struct Strike(string Kind, uint Button, string[] After, float Near, float Far, float Damage, string Reaction, float Apart, float Radius, float Flings = 0f, Approach Approach = Approach.Step, bool Alone = true);

    private const uint AnyWay = 0x7FA00000;
    internal const uint Punch = 1, Kick = 2, Shot = 0x400;
    internal const uint Blasts = 0x20000;
    internal const string Backhand = "Rhino_Backhand", BackhandLeft = "Rhino_Backhand_Left", Pound = "Rhino_Pound", Dash = "Rhino_Dash", Headbutt = "Rhino_Headbutt", Stomp = "Rhino_Stomp", Uppercut = "Rhino_Uppercut",
        Shockwave = "Rhino_Shockwave", Roar = "Rhino_Roar", Bash = "Rhino_Bash", Ram = "Rhino_Ram";
    internal static readonly string[] Ends = [Pound, Dash, Stomp, Uppercut, Shockwave, Roar], Fresh = [Foot, Landing, .. Ends], Any = [.. Fresh, Backhand, BackhandLeft, Headbutt];
    internal const float Strong = 300f;
    private const float Reach = 5.6f;

    private static readonly Strike[] Strikes =
    [
        new(Backhand, Punch, [.. Fresh, Headbutt], 0f, Reach, 15f, "Wounded_Big_Left", 2.2f, 1.3f),
        new(BackhandLeft, Punch, [Backhand], 0f, Reach + 0.6f, 15f, "Wounded_Big_Right", 2.3f, 1.3f),
        new(Pound, Punch, [BackhandLeft], 0f, Reach + 1f, 25f, "Enter_Prop_Physics", 2.4f, 1.3f, 8f),
        new(Dash, Punch, Any, Reach, 17f, 22f, "Enter_Prop_Physics", 3.2f, 1.5f, 15f, Alone: false),
        new(Headbutt, Kick, [.. Fresh, Backhand, BackhandLeft], 0f, Reach - 0.8f, 18f, "Enter_Prop_Physics", 1.9f, 1.3f, 6f),
        new(Stomp, Kick, [Headbutt], 0f, 1000f, 22f, "Enter_Prop_Physics", 1.2f, 1.6f, 9f, Approach.None),
        new(Uppercut, Kick, Any, Reach - 0.8f, 13f, 22f, "Enter_Prop_Physics", 2f, 1.5f, 8f, Alone: false),
        new(Shockwave, Shot, Any, 0f, 45f, 20f, "Enter_Prop_Physics", 0f, 1.6f, 10f, Approach.Aim)
    ];

    internal static Attack Untimed(string kind, float damage, float radius, float flings) =>
        new(GameAssets.Hash(kind), kind, "Enter_Prop_Physics", "Dodge", damage, Style.Heavy, Approach.None, 0f, radius, 4f, false, new Cue(0u, 0u, MoveTree.Nobody, 0f, 1000f, 0f, 1000f, 0, [])) { Flings = flings };

    internal static readonly Attack Roaring = Untimed(Roar, 10f, 1.5f, 6f), Bashing = Untimed(Bash, 25f, 2f, 18f), Ramming = Untimed(Ram, 25f, 2.4f, 12f), Waving = Untimed(Shockwave, 20f, 1.6f, 10f);

    internal sealed record Cast(HeroRole Role, string Model, string Owner, string Idle, Piece[] Pieces, Strike[] Strikes, float Points, Dictionary<string, float> Rests, Func<GameAssets, byte[], SoundTable> Voice, Func<GameAssets, GameEntry, RhinoEffects> Effects, Action<Tuning>? Tunes = null);

    internal static Rhino Create(GameAssets assets) =>
        Create(assets, new Cast(HeroRole.Rhino, Name, Owner, Idle, Pieces, Strikes, Strong, new() { ["Fidget1"] = 0.12f, ["idle"] = 0.88f }, Voice, (files, pack) => new RhinoEffects(files, pack)));

    internal static Rhino Create(GameAssets assets, Cast cast)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(cast.Role.Pack), elder = Pack(Elder);

        var body = GD.Load<PackedScene>(cast.Role.Scene).Instantiate<Rhino>();
        try
        {
            var model = Resource(home, 21, cast.Model);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(cast.Idle)) throw new InvalidDataException($"{cast.Role.Title} has no clips.");
            rig.GetNodeOrNull("Geometry/Films")?.Free();
            visual.AddChild(rig);
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in home.Children.Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;

            var moves = new AnimationLibrary();
            if (library.HasAnimation("RESET")) moves.AddAnimation("RESET", library.GetAnimation("RESET"));
            var states = new Map();
            var signals = new Dictionary<string, ClipSignal[]>();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            var height = new ClipHeight(rig, RootPath.Of(library.GetAnimation(cast.Idle))?.Floor(0f) ?? visual.Position.Y);
            foreach (var piece in cast.Pieces)
            {
                var parts = Array.ConvertAll(piece.Parts, p => ClipWork.Cut(library.GetAnimation(p.Clip), p.From, p.To, piece.Round && piece.Parts.Length == 1, p.Speed));
                var clip = parts.Length == 1 ? parts[0] : ClipWork.Join(piece.Round, parts);
                height.Level(clip, piece.High);
                if (piece.Sway) clip = ClipWork.Sway(clip, 0f, (float)clip.Length);
                if (piece.Reach != 1f) RootPath.Reach(clip, piece.Reach, piece.Since);
                string made = $"{cast.Role.Name.ToLowerInvariant()}_{piece.State}";
                moves.AddAnimation(made, clip);
                ClipMarks.Keep(clip, signals[made] = [.. Marks(piece, parts, heard).OrderBy(m => m.Time)]);
                (states[piece.State], kinds[piece.State], flags[piece.State], ways[piece.State]) = (made, GameAssets.Hash(piece.Kind), piece.Blend, 0u);
            }
            foreach (var strike in cast.Strikes)
                if (strike.Approach is Approach.Step or Approach.Aim) ways[strike.Kind] = Drawn;

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (signals, flags);
            (body.States, body.Kinds, body.Ways) = (states, kinds, ways);
            body.Repertoire = Table(cast.Strikes);
            foreach (var move in body.Repertoire) body.Moves.TryAdd(move.Category, move);
            body.IdleWeights = cast.Rests;
            body.Tuning = Learned(Resource(elder, 56, Elder).ReadBytes(1 << 20), names);
            cast.Tunes?.Invoke(body.Tuning);

            byte[] entity = Resource(home, 4, cast.Owner).ReadBytes(16 << 20);
            body.Health.Refill(cast.Points);
            body.Impacts = new(Resource(home, 4, cast.Owner), entity);
            var sounds = cast.Voice(assets, entity);
            body.AddChild(new HeroSounds { Name = "Foley", Table = sounds });
            body.Effects = cast.Effects(assets, home);
            sounds.Preload(signals.Values.SelectMany(c => c).Where(e => e.Is("SOUND_GROUP")).Select(e => e.Arg(0)).Where(n => n != ""));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static IEnumerable<ClipSignal> Marks(Piece piece, Animation[] parts, Dictionary<string, ClipSignal[]> heard)
    {
        bool own = piece.Marks != null && Array.Exists(piece.Marks, m => m.Type == "ATTACK");
        float at = 0f;
        for (int i = 0; i < parts.Length && !piece.Mute; ++i)
        {
            var (clip, from, to, speed) = piece.Parts[i];
            foreach (var signal in heard.GetValueOrDefault(clip, []))
                if (signal.Time >= from - 0.001f && signal.Time <= to + 0.001f && !signal.Is("CMBT_CHAIN") && !(piece.Bare && Hits(signal)) && !(own && signal.Is("ATTACK")))
                    yield return signal with { Time = at + MathF.Max(0f, signal.Time - from) / speed };
            at += (float)parts[i].Length;
        }
        foreach (var (time, type, actor, args) in piece.Marks ?? []) yield return new ClipSignal(time, type, actor, args.Length > 0 ? args.Split(',') : []);
        foreach (float beat in piece.Beats ?? []) yield return new ClipSignal(beat, "CMBT_CHAIN", Root, []);
    }

    private static bool Hits(ClipSignal signal) => signal.Is("ATTACK") || signal.Is("ATTACK_BEGIN") || signal.Is("ATTACK_END") || signal.Is("GRAB_START") || signal.Is("GRAB_END") || signal.Is("FX_SMALL") || signal.Is("ANIM_ACTION");

    private static List<Attack> Table(Strike[] strikes)
    {
        var table = new List<Attack>();
        foreach (var strike in strikes)
        {
            Link[] after = Array.ConvertAll(strike.After, kind => new Link(GameAssets.Hash(kind), kind is not (Foot or Landing), -1f, 4f));
            var blow = new Attack(GameAssets.Hash(strike.Kind), strike.Kind, strike.Reaction, "Dodge", strike.Damage, Style.Heavy, strike.Approach, strike.Apart, strike.Radius, 4.5f, false, new Cue(AnyWay, strike.Button, 3, strike.Near, strike.Far, 0f, 4f, 0, after)) { Flings = strike.Flings };
            if (strike.Approach != Approach.None) table.Add(blow);
            if (strike.Alone) table.Add(blow with { Approach = Approach.None, Cue = blow.Cue with { Wants = MoveTree.Nobody, Near = 0f, Far = 1000f, Low = 0f, High = 1000f } });
        }
        return table;
    }

    private static Tuning Learned(byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var tuning = HeroData.ReadTuning(table, names);
        foreach (string never in new[] { "crawl", "wall_run", "web_tie", "web_yank", "swing" }) tuning["loco_allow_" + never] = 0f;
        foreach (string always in new[] { "super_jump", "web_splat", "web_zip" }) tuning["loco_allow_" + always] = 1f;
        (tuning["jump_run_height"], tuning["jump_run_distance"]) = (3.4f, 11f);
        return tuning;
    }

    private static SoundTable Voice(GameAssets assets, byte[] entity)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        string[] Lines(string group, int many) => [.. Enumerable.Range(1, many).Select(i => $"{group}_{i}")];
        string[] shouts = Lines("REA_01GP03_RHI_Attack", 3), smashes = Lines("REA_01GP03_RHI_Smash", 3), laughs = [.. Lines("REA_01GP01_RHI_HaHa", 3), "REA_01GP01_RHI_BooYa", "REA_01GP01_RHI_Yahtze"], clanks = Lines("IMP_Rhino_GetHit", 3);
        foreach (var (groups, samples) in new[]
        {
            ("exert_a exert_c exert_attack attack_slap attack_leap", shouts), ("exert_long attack_smash", smashes), ("laugh attack_success", laughs), ("hit pain clank", clanks), ("ko", ["S04_01GP14_RHI_AarrgghIAm"]), ("wall_hit", Lines("S03_Rhino_WallHit", 3))
        })
            foreach (string group in groups.Split(' ')) sounds.Add(group, samples);
        return sounds;
    }
}
