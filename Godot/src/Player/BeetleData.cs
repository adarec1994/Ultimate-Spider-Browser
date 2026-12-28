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

internal static class BeetleData
{
    internal const string Name = "beetle", Idle = "btl_hoveridl";
    private const string Hurts = "btl_hitfd", Flips = "btl_hitfdflip", Teacher = "ULTIMATE_SPIDERMAN", Prefix = "beetle_", Foot = "Idle_Walk_Run", Aloft = "BEETLE_ALOFT", Works = "BEETLE_WORKS";
    private const uint Hard = 0x20, Soft = 0x40, Slow = 0x80;
    private const float End = 99f;
    internal const float Hardy = 160f;

    internal const string Hovers = "Beetle_Hover", Flies = "Beetle_Fly", Charges = "Beetle_Fly_Charge", BanksLeft = "Beetle_Bank_Left", BanksRight = "Beetle_Bank_Right", Climbs = "Beetle_Climb", Soars = "Beetle_Soar", Drops = "Beetle_Drop", Dives = "Beetle_Dive",
        Tips = "Beetle_Tips", Leans = "Beetle_Leans", Rears = "Beetle_Rears", Settles = "Beetle_Settles", TakesOff = "Beetle_Takes_Off", Tinkers = "Beetle_Tinkers",
        Fist1 = "Beetle_Fist_1", Fist2 = "Beetle_Fist_2", Fist3 = "Beetle_Fist_3", DodgesLeft = "Beetle_Dodge_Left", DodgesRight = "Beetle_Dodge_Right", Tosses = "Beetle_Toss", Lobs = "Beetle_Lob", Releases = "Beetle_Release",
        Draws = "Beetle_Sweep_Draw", SweepsLeft = "Beetle_Sweep_Left", SweepsRight = "Beetle_Sweep_Right", Holsters = "Beetle_Sweep_Holster", Gathers = "Beetle_Shock_In", Holds = "Beetle_Shock_Hold", Bursts = "Beetle_Shock_Out", Reeling = "Big_Hit_State";

    private readonly record struct Piece(string State, string Clip, float From = 0f, float To = End, float Speed = 1f, bool Round = false, uint Blend = Soft, string Kind = Works);

    private static readonly Piece[] Pieces =
    [
        new("idle", "btl_idl", Round: true, Blend: Slow, Kind: Foot), new("JumpToFly", Idle, Round: true, Blend: Slow, Kind: Aloft), new(Hovers, Idle, Round: true, Blend: Slow, Kind: Aloft),
        new(Flies, "btl_fly", Round: true, Blend: Slow, Kind: Aloft), new(Charges, "btl_flycharge", Round: true, Kind: Aloft), new(BanksLeft, "btl_bankltidl", Round: true, Blend: Slow, Kind: Aloft), new(BanksRight, "btl_bankrtidl", Round: true, Blend: Slow, Kind: Aloft),
        new(Climbs, "btl_bankupa", Round: true, Blend: Slow, Kind: Aloft), new(Soars, "btl_bankupb", Round: true, Blend: Slow, Kind: Aloft), new(Drops, "btl_bankdna", Round: true, Blend: Slow, Kind: Aloft), new(Dives, "btl_bankdnb", Round: true, Blend: Slow, Kind: Aloft),
        new(Tips, "btl_hover2flyfd1", Kind: Aloft), new(Leans, "btl_hover2flyfd2", 0f, 0.6f, 1.2f, Blend: Hard, Kind: Aloft), new(Rears, "btl_fly2hoverfd1", 0f, End, 1.3f, Kind: Aloft), new(Settles, "btl_fly2hoverfd2", 0f, 0.7f, 1.2f, Blend: Hard, Kind: Aloft),
        new(TakesOff, "btl_hoverupfast", 0f, 0.6f, 1.2f, Kind: Aloft), new(Tinkers, "btl_hoveridl_variant", Blend: Slow, Kind: Aloft),
        new(Fist1, "btl_bumrushhit1", 0.13f), new(Fist2, "btl_bumrushhit2"), new(Fist3, "btl_bumrushhit3"),
        new(DodgesLeft, "btl_hoverdodgelt", 0f, 0.95f, 1.35f), new(DodgesRight, "btl_hoverdodgert", 0f, 0.95f, 1.35f),
        new(Tosses, "btl_hovertossgrenade", 0.6f, End, 1.3f), new(Lobs, "btl_hoverthrowgrenade", 0.3f, End, 1.3f), new(Releases, "btl_smokebomb2"),
        new(Draws, "btl_lsrsweepdraw", 0.35f, End, 1.6f), new(SweepsLeft, "btl_lsrsweeplt", Blend: Hard), new(SweepsRight, "btl_lsrsweeprt", Blend: Hard), new(Holsters, "btl_lsrsweeprtholster", 0.1f, End, 2.2f),
        new(Gathers, "btl_airshockwave1"), new(Holds, "btl_airshockwaveidl", Round: true, Blend: Hard), new(Bursts, "btl_airshockwave2", Blend: Hard)
    ];

    private static readonly string[] Taught = ["fall_subdued", "lie_subdued"];

    internal static Beetle Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Beetle.Pack), school = Pack(Teacher);

        var body = GD.Load<PackedScene>(HeroRole.Beetle.Scene).Instantiate<Beetle>();
        try
        {
            var model = Resource(home, 21, Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(Idle)) throw new InvalidDataException("The Beetle has no clips.");
            visual.AddChild(rig);
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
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
            foreach (var (clip, until, speed) in new[] { (Hurts, 0.62f, 1.25f), (Flips, 1.3f, 1.25f) })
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
            body.Equip(assets, home, rig, own, new BeetleEffects(assets, home));
            GD.Print($"[Player] {model.Name}, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static void Learn(GameAssets assets, GameEntry school, Skeleton3D rig, Action<string, Animation, uint> keep)
    {
        GameEntry Resource(uint type) => school.Children.First(e => e.Type == type && e.Hash == GameAssets.Hash(Teacher));
        if (assets.School(Resource(21)) is not (var theirs, var frame)) throw new InvalidDataException("Nobody teaches the Beetle to fall.");
        try
        {
            var lesson = new ClipWork.Lesson(frame, rig);
            var known = theirs.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            foreach (var state in CarnageData.Read(Resource(3).ReadBytes(4 << 20), assets.Mount.HashNames))
                if (Taught.Contains(state.State) && known.TryGetValue(state.Clip, out var clip)) keep(state.State, lesson.Learn(theirs.GetAnimation(clip)), state.Kind);
        }
        finally { frame.Free(); }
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
        var sounds = new SoundTable(assets, ["V10_BEETLE_BATTLE", "STREAMS_SFX", "STREAMS_MISC_EN"]);
        sounds.Read(entity);
        sounds.Borrow(teacher);
        foreach (string silent in new[] { "exert_a", "exert_big", "exert_long", "exert_jump", "exert_pain", "exert_hit", "hit", "pain", "ko", "taunt", "get_wet", "biped_physics_start" }) sounds.Add(silent);
        foreach (var (group, samples) in new (string, string[])[]
        {
            ("HOVER", ["Beetle_Hover_1"]), ("BRAKE", ["Beetle_Brake_1"]), ("BURST", ["Beetle_Burst_1", "Beetle_Burst_2"]), ("beetle_laser", ["BEE_LaserGun_Shot_1"]), ("beetle_missile", ["BEE_MISSILE_FIRE"]), ("beetle_boom", ["BEE_MISSILE_EXPLODE"]),
            ("beetle_mine", ["BEE_GREN_EXPLO_1"]), ("beetle_smoke", ["BEE_SMOKE_GRENADE_1"]), ("beetle_shock", ["BEE_SHOCKWAVE_EXPLO"]), ("beetle_gathers", ["BEE_ENERGY_BARRIER_START"]), ("beetle_sweeps", ["BEE_LASER_SWEEP_START"]), ("beetle_beam", ["BEE_LASER_SWEEP_LP_1"])
        }) sounds.Add(group, samples);
        sounds.Preload(["HOVER", "FLIGHT", "BRAKE", "BURST", "beetle_laser", "beetle_missile", "beetle_boom", "beetle_mine", "beetle_smoke", "beetle_shock", "beetle_gathers", "beetle_sweeps", "beetle_beam", "impact"]);
        return sounds;
    }
}
