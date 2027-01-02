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

internal static class ElectroData
{
    internal const string Name = "ELECTRO_SUIT", Bare = "ELECTRO_NOSUIT", BarePack = "ELECTRO_NOSUIT_PACK", Table = "electro", Idle = "elcst_idl";
    private const string Hurts = "elcst_hitfd", Teacher = "ULTIMATE_SPIDERMAN", Prefix = "electro_", Foot = "Idle_Walk_Run", Aloft = "ELECTRO_ALOFT", Works = "ELECTRO_WORKS";
    private const uint Hard = 0x20, Soft = 0x40, Slow = 0x80;
    private const float End = 99f;
    internal const float Hardy = 200f;

    internal const string Hovers = "Electro_Hover", Ahead = "Electro_Ahead", Back = "Electro_Back", Left = "Electro_Left", Right = "Electro_Right",
        BareHovers = "Electro_Bare_Hover", BareAhead = "Electro_Bare_Ahead", BareBack = "Electro_Bare_Back", BareLeft = "Electro_Bare_Left", BareRight = "Electro_Bare_Right",
        BoltRight = "Electro_Bolt_Right", BoltLeft = "Electro_Bolt_Left", EndsRight = "Electro_Bolt_Right_End", EndsLeft = "Electro_Bolt_Left_End", RapidRight = "Electro_Rapid_Right", RapidLeft = "Electro_Rapid_Left",
        Lunges = "Electro_Lunge", Jolts = "Electro_Jolt", Gathers = "Electro_Gather", Holds = "Electro_Hold", Bursts = "Electro_Burst", Vanishes = "Electro_Vanish", Appears = "Electro_Appear",
        DrainsIn = "Electro_Drain_In", Drains = "Electro_Drain", DrainsOut = "Electro_Drain_Out", Changes = "Electro_Change", DodgesLeft = "Electro_Dodge_Left", DodgesRight = "Electro_Dodge_Right", Reeling = "Big_Hit_State";

    private readonly record struct Piece(string State, string Clip, float From = 0f, float To = End, float Speed = 1f, bool Round = false, uint Blend = Soft, string Kind = Works);

    private static readonly Piece[] Pieces =
    [
        new("idle", Idle, Round: true, Blend: Slow, Kind: Foot), new("JumpToFly", "elcst_flyidl", Round: true, Blend: Slow, Kind: Aloft),
        new(Hovers, "elcst_flyidl", Round: true, Blend: Slow, Kind: Aloft), new(Ahead, "elcst_flyfd", Round: true, Blend: Slow, Kind: Aloft), new(Back, "elcst_flybk", Round: true, Blend: Slow, Kind: Aloft), new(Left, "elcst_flylt", Round: true, Blend: Slow, Kind: Aloft), new(Right, "elcst_flyrt", Round: true, Blend: Slow, Kind: Aloft),
        new(BareHovers, "elcnst_flyidl", Round: true, Blend: Slow, Kind: Aloft), new(BareAhead, "elcnst_flyfwd", Round: true, Blend: Slow, Kind: Aloft), new(BareBack, "elcnst_flybk", Round: true, Blend: Slow, Kind: Aloft), new(BareLeft, "elcnst_flylt", Round: true, Blend: Slow, Kind: Aloft), new(BareRight, "elcnst_flyrt", Round: true, Blend: Slow, Kind: Aloft),
        new(BoltRight, "elcst_flyrtbolt_fire", 0.05f), new(BoltLeft, "elcst_flyltbolt_fire", 0.05f), new(EndsRight, "elcst_flyrtbolt_fire2idl", Blend: Hard), new(EndsLeft, "elcst_flyltbolt_fire2idl", Blend: Hard),
        new(RapidRight, "elcnst_rapidfirert", 0.12f, 0.5f, 1.4f), new(RapidLeft, "elcnst_rapidfirelt", 0.12f, 0.5f, 1.4f),
        new(Lunges, "elcnst_flyshkcharge2shock", 0.04f), new(Jolts, "elcnst_flyshkshock", Round: true, Blend: Hard),
        new(Gathers, "elcnst_flybursts1", 1.1f, End, 1.8f), new(Holds, "elcnst_flybursts2", Round: true, Blend: Hard), new(Bursts, "elcnst_flybursts3", 0f, End, 1.35f, Blend: Hard),
        new(Vanishes, "elcnst_teleportin", 0.06f, End, 1.5f), new(Appears, "elcnst_teleportoutattack", 0.12f, End, 1.2f, Blend: Hard),
        new(DrainsIn, "elcnst_drainpower_in", 0f, End, 1.6f), new(Drains, "elcnst_drainpower", Round: true, Blend: Hard), new(DrainsOut, "elcnst_drainpower_out", 0f, 1.3f, 1.7f),
        new(Changes, "elcnst_rapidfirechargeup", 0.1f, End, 1.25f), new(DodgesLeft, "elcnst_dodgelt", 0f, End, 1.25f), new(DodgesRight, "elcnst_dodgert", 0f, End, 1.25f)
    ];

    private static readonly string[] Taught = ["fall_subdued", "lie_subdued"];

    internal static Electro Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Electro.Pack), other = Pack(BarePack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Electro.Scene).Instantiate<Electro>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(Idle)) throw new InvalidDataException("Electro has no clips.");
            visual.AddChild(rig);
            if (assets.Build(Resource(other, 21, Bare), out _, out var more) is not Skeleton3D second || more == null) throw new InvalidDataException("Electro has no other shape.");
            var shape = second.GetNode<MeshInstance3D>("Geometry");
            body.Shapes = [Look(rig.GetNode<MeshInstance3D>("Geometry")), Look(shape)];
            second.Free();
            foreach (var clip in more.GetAnimationList()) if (!library.HasAnimation(clip)) library.AddAnimation(clip, more.GetAnimation(clip));
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in home.Children.Concat(other.Children).Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;
            var own = new MoveSet(assets, home, library, Name);

            var moves = new AnimationLibrary();
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, library.GetAnimation(clip));
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            foreach (var move in own.All) State(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            foreach (var (clip, until, speed) in new[] { (Hurts, 0.55f, 1.25f), ("elcst_kicked2", 0.8f, 1.25f) })
            {
                string made = Prefix + "brief_" + clip;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(clip), 0f, until, false, speed));
                foreach (var state in kinds.Keys.Where(s => string.Equals(states[s].AsString(), clip, StringComparison.OrdinalIgnoreCase)).ToArray()) states[state] = made;
            }
            var stands = ClipWork.Cut(library.GetAnimation(Idle), 0f, 0.12f, false);
            moves.AddAnimation(Prefix + "regains", stands);
            foreach (var state in kinds.Keys.Where(s => s.StartsWith("ReactionRecover")).ToArray()) states[state] = Prefix + "regains";
            foreach (var piece in Pieces)
            {
                string made = Prefix + piece.State;
                moves.AddAnimation(made, ClipWork.Cut(library.GetAnimation(piece.Clip), piece.From, piece.To, piece.Round, piece.Speed));
                State(piece.State, made, GameAssets.Hash(piece.Kind), piece.Blend, 0u);
            }
            ClassicData.Teach((state, clip) =>
            {
                string made = Prefix + state;
                moves.AddAnimation(made, clip);
                State(state, made, GameAssets.Hash(Works), Soft, 0u);
            });
            Learn(assets, school, rig, (state, clip, kind) =>
            {
                string made = Prefix + state;
                moves.AddAnimation(made, clip);
                State(state, made, kind, Soft, 0u);
            });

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
            body.Equip(rig, new ElectroEffects(assets, home, other));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    internal static void Learn(GameAssets assets, GameEntry school, Skeleton3D rig, Action<string, Animation, uint> keep)
    {
        GameEntry Resource(uint type) => school.Children.First(e => e.Type == type && e.Hash == GameAssets.Hash(Teacher));
        if (assets.School(Resource(21)) is not (var theirs, var frame)) throw new InvalidDataException("Nobody teaches Electro to fall.");
        try
        {
            var lesson = new ClipWork.Lesson(frame, rig);
            var known = theirs.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            foreach (var state in CarnageData.Read(Resource(3).ReadBytes(4 << 20), assets.Mount.HashNames))
                if (Taught.Contains(state.State) && known.TryGetValue(state.Clip, out var clip)) keep(state.State, lesson.Learn(theirs.GetAnimation(clip)), state.Kind);
        }
        finally { frame.Free(); }
    }

    internal static Tuning Learned(byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var tuning = HeroData.ReadTuning(table, names);
        foreach (string never in new[] { "crawl", "wallrun", "wall_run", "web_tie", "web_yank", "super_jump", "swing", "dodge", "dodge_web" }) tuning["loco_allow_" + never] = 0f;
        foreach (string always in new[] { "web_splat", "web_zip", "aerial_hit_react" }) tuning["loco_allow_" + always] = 1f;
        (tuning["has_dive_fall"], tuning["always_apply_subdue"]) = (0f, 1f);
        return tuning;
    }

    private static (Mesh Mesh, Skin? Skin, Material? Paint) Look(MeshInstance3D part) => (part.Mesh, part.Skin, part.MaterialOverride);

    internal static SoundTable Heard(GameAssets assets, byte[] entity, byte[] teacher)
    {
        var sounds = new SoundTable(assets, ["STREAMS_SFX", "STREAMS_VOICE_EN", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        string[] growls = ["V08_03GP42_ELE_AngryExert", "V08_03GP43_ELE_AngryExert", "V08_03GP44_ELE_AngryExert", "V08_03GP45_ELE_AngryExert", "V08_03GP46_ELE_AngryExert"], hits = ["ELE_Hit_1", "ELE_Hit_2", "ELE_Hit_3", "ELE_Hit_4", "ELE_Hit_5"];
        foreach (string group in new[] { "exert_a", "exert_big", "exert_long", "exert_jump", "exert_attack" }) sounds.Add(group, growls);
        foreach (string group in new[] { "exert_pain", "exert_hit", "pain" }) sounds.Add(group, hits);
        foreach (string silent in new[] { "taunt", "get_wet", "biped_physics_start" }) sounds.Add(silent);
        foreach (var (group, samples) in new (string, string[])[]
        {
            ("electro_bolt", ["Electro_Burst_1", "Electro_Burst_2"]), ("electro_zap", ["SFX_Taserhit_1", "SFX_Taserhit_2", "SFX_Taserhit_3"]), ("electro_hum", ["SFX_Electrical_loop"]), ("electro_hit", ["Electro_Elec_Impact"]), ("electro_discharge", ["Electro_Discharge"]),
            ("electro_disk", ["Electro_Disk_Suited"]), ("electro_disk_bare", ["Electro_Disk_NoSuit"]), ("electro_hover", ["Electro_Disk_Hover"]), ("electro_wild", ["V08_02EB01_ELE_Die", "V08_02EB02_ELE_Fry", "V08_02EB03_ELE_BurnFrk", "V08_03GP39_ELE_WHYWONTYOU", "V08_03GP40_ELE_DIEFREAKDI", "V08_03GP47_ELE_LETSTRYSOM", "V08_03GP48_ELE_YOUREGONNA", "V08_03GP49_ELE_IMGONNATEA"]),
            ("electro_laughs", ["V08_03GP22_ELE_ManiacalLa", "V08_03GP24_ELE_ManiacalLa", "V08_03GP26_ELE_ManiacalLa", "V08_03GP28_ELE_ManiacalLa", "V08_02ET01_ELE_YouIAm", "V08_02ET02_ELE_ICanBe"]), ("electro_feeds", ["V08_02EP01_ELE_ImGonna", "V08_02EP02_ELE_AwwYeah", "V08_02EP03_ELE_YouGot", "V08_03GP56_ELE_AlrightThe"])
        }) sounds.Add(group, samples);
        sounds.Preload(["BURST", "BRAKE", "electro_bolt", "electro_zap", "electro_hum", "electro_hit", "electro_discharge", "electro_disk", "electro_disk_bare", "electro_hover", "bubble_charge", "bubble_explo", "electro_static", "zap_spidey_charge", "zap_spidey_fire", "impact"]);
        return sounds;
    }
}
