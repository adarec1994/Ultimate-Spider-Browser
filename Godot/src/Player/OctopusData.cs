using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

internal static class OctopusData
{
    private const string Home = "res://characters/doctor_octopus/", Mark = "ock_", Lent = "OCK_", Teacher = "ULTIMATE_SPIDERMAN", Works = "OCTOPUS_WORKS";
    internal const string Figure = Home + "doctor_octopus.res", Effects = Home + "effects.res", State = "Octopus_", Reeling = "Big_Hit_State";
    internal const float Hardy = 220f;
    private const uint Soft = 0x40, Slow = 0x80;

    private static readonly Dictionary<string, (string[] Waves, float Gain)> Noises = new()
    {
        ["ock_step"] = (["char_octopus_ft_a", "char_octopus_ft_b", "char_octopus_ft_c"], 0.5f), ["ock_stomp"] = (["char_octopus_ft_a", "char_octopus_ft_b", "char_octopus_ft_c"], 0.95f), ["ock_hum"] = (["mov_octopus_a", "mov_octopus_b", "mov_octopus_c"], 0.4f),
        ["ock_iron"] = (["mov_iron_end_a", "mov_iron_end_b"], 0.6f), ["ock_arm"] = (["char_octopus_arm1", "char_octopus_arm2", "char_octopus_arm3", "char_octopus_arm4", "char_octopus_arm5"], 0.85f), ["ock_hit"] = (["char_octopus_hit1", "char_octopus_hit2"], 1f),
        ["ock_jump"] = (["char_octopus_jump"], 0.9f), ["ock_land"] = (["char_octopus_land"], 0.9f), ["ock_rise"] = (["char_octopus_fall"], 0.9f), ["ock_laser"] = (["char_octopus_laser"], 0.8f), ["ock_beam"] = (["cmn_laser_tonkachi_loop"], 0.6f), ["ock_gather"] = (["cmn_efe_tame_3", "cmn_efe_tame_1"], 0.7f),
        ["ock_swing"] = (["cmn_efe_kazekiri_1", "cmn_efe_kazekiri_2"], 0.8f), ["ock_rush"] = (["cmn_tukkomi"], 0.7f), ["ock_ground"] = (["cmn_jimen_break", "cmn_impact_2"], 1f), ["ock_guard"] = (["cmn_gard_energy"], 0.8f), ["ock_roll"] = (["cmn_jump_0_a", "cmn_jump_0_b"], 0.7f)
    };

    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["ock_light"] = ["001_a", "001_d", "002_a", "002_b", "003_a"], ["ock_strong"] = ["004_b", "005_a", "005_b", "006_a", "006_b"], ["ock_mighty"] = ["007_a", "008_a", "008_b", "009_a", "009_b"], ["ock_leaps"] = ["045_a", "045_b", "045_c", "045_d"], ["ock_rolls"] = ["053_a", "053_b", "054_a", "054_b"],
        ["ock_aims"] = ["010_a", "010_b", "011_a", "011_b"], ["ock_reaches"] = ["012", "013", "014"], ["ock_spins"] = ["015", "016"], ["ock_boasts"] = ["066", "067", "072_a", "072_b", "072_c", "072_d", "072_e", "072_f", "072_g", "072_h", "072_i", "072_j"],
        ["exert_pain"] = ["050_a", "050_b", "050_d"], ["exert_hit"] = ["050_a", "050_b", "050_e"], ["pain"] = ["050_a", "050_b", "050_d", "050_e", "050_f"], ["hit"] = ["050_a", "050_b", "050_d"], ["ko"] = ["034_a", "034_b"],
        ["exert_attack"] = ["004_b", "005_a", "005_b"], ["exert_big"] = ["007_a", "008_a"], ["exert_a"] = ["001_a", "001_d", "002_a"], ["exert_long"] = ["009_a", "009_b"], ["exert_jump"] = ["045_a", "045_b"], ["electro_laughs"] = ["072_d", "072_e"],
        ["general_taunt"] = ["072_a", "072_b", "072_c", "066"], ["attack_taunt"] = ["072_f", "072_g", "072_h", "072_i"]
    };

    internal static bool Ready => ResourceLoader.Exists(Home + "moves.res") && ResourceLoader.Exists(Figure) && ResourceLoader.Exists(Effects);
    internal static Animation? Clip(string name) => Ready ? GD.Load<AnimationLibrary>(Home + "moves.res").GetAnimation(Mark + name) : null;

    internal static Octopus Create(GameAssets assets)
    {
        var names = assets.Mount.HashNames;
        GameEntry Pack(string name) => assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) ? pack : throw new InvalidDataException("Missing " + name);
        GameEntry Resource(GameEntry pack, uint type, string name) => pack.Children.FirstOrDefault(e => e.Type == type && e.Hash == GameAssets.Hash(name)) ?? throw new InvalidDataException($"Missing {name} (type {type}).");
        GameEntry home = Pack(HeroRole.Octopus.Pack), school = Pack(Teacher);
        var body = GD.Load<PackedScene>(HeroRole.Octopus.Scene).Instantiate<Octopus>();
        try
        {
            var model = Resource(home, 21, ElectroData.Name);
            var visual = body.GetNode<Node3D>("Visual");
            if (assets.Build(model, out _, out var library) is not Skeleton3D rig || library == null || !library.HasAnimation(ElectroData.Idle)) throw new InvalidDataException("Nobody lends Doctor Octopus his bones.");
            visual.AddChild(rig);
            rig.GetNode<MeshInstance3D>("Geometry").MaterialOverride = null;
            GuestFigure.Dress(assets, rig, Figure, "DOCTOR_OCTOPUS");
            var clips = library.GetAnimationList().Where(n => n != "RESET").ToDictionary(n => GameAssets.Hash(n.ToString()), n => n.ToString());
            var heard = new Dictionary<string, ClipSignal[]>();
            foreach (var pages in home.Children.Where(e => e.Type == 1))
                foreach (var (clip, found) in HeroData.ReadMotion(pages.ReadBytes(16 << 20), library, clips, names)) heard[clip] = found;
            var own = new MoveSet(assets, home, library, ElectroData.Name);

            var moves = new AnimationLibrary();
            var folded = Clip("fall")!;
            var states = new Map();
            var (kinds, flags, ways) = (new Dictionary<string, uint>(), new Dictionary<string, uint>(), new Dictionary<string, uint>());
            void State_(string state, string clip, uint kind, uint blend, uint way) => (states[state], kinds[state], flags[state], ways[state]) = (clip, kind, blend, way);
            void Keep(string state, string clip, uint kind, uint blend = Soft)
            {
                string made = Mark + state;
                if (!moves.HasAnimation(made)) moves.AddAnimation(made, Clip(clip));
                State_(state, made, kind, blend, 0u);
            }
            foreach (var clip in library.GetAnimationList()) moves.AddAnimation(clip, clip == "RESET" ? library.GetAnimation(clip) : Folds(library.GetAnimation(clip), folded));
            foreach (var move in own.All) State_(move.State, move.Clip, move.Kind, move.Flags, move.Way);
            ElectroData.Learn(assets, school, rig, (state, clip, kind) =>
            {
                string made = Mark + state;
                moves.AddAnimation(made, Folds(clip, folded));
                State_(state, made, kind, Soft, 0u);
            });
            uint foot = GameAssets.Hash("Idle_Walk_Run");
            Keep("idle", "idle", foot, Slow);
            Keep("JumpToFly", "fall", GameAssets.Hash(Works), Slow);
            foreach (string downed in new[] { "fall_subdued", "lie_subdued" }) if (kinds.TryGetValue(downed, out uint kind))
            {
                moves.RemoveAnimation(Mark + downed);
                Keep(downed, downed == "fall_subdued" ? "down_in" : "down", kind);
            }
            foreach (var state in kinds.Keys.Where(s => s.StartsWith("ReactionRecover")).ToArray()) Keep(state, "land", kinds[state]);
            foreach (var clip in GD.Load<AnimationLibrary>(Home + "moves.res").GetAnimationList()) Keep(State + clip.ToString()[Mark.Length..], clip.ToString()[Mark.Length..], GameAssets.Hash(Works));

            visual.GetNode<AnimationPlayer>("AnimationPlayer").AddAnimationLibrary("", moves);
            var motion = visual.GetNode<HeroMotion>("AnimationTree");
            (motion.ClipSignals, motion.Flags) = (heard, flags);
            (body.States, body.Kinds, body.Ways) = (states, kinds, ways);
            body.Logic = own.Rules;
            body.IdleWeights = new Dictionary<string, float> { ["idle"] = 1f };
            body.Tuning = ElectroData.Learned(Resource(school, 56, "Spidey").ReadBytes(1 << 20), names);

            byte[] entity = Resource(home, 4, ElectroData.Name).ReadBytes(16 << 20);
            body.Health.Refill(Hardy);
            body.Impacts = new(Resource(home, 4, ElectroData.Name), entity);
            var table = ElectroData.Heard(assets, entity, Resource(school, 4, Teacher).ReadBytes(16 << 20));
            table.Lends(Voices(assets));
            body.AddChild(new HeroSounds { Name = "Foley", Table = table });
            body.Equip(rig);
            GD.Print($"[Player] DOCTOR_OCTOPUS, {moves.GetAnimationList().Count} clips, {states.Count} animation states.");
            return body;
        }
        catch
        {
            body.Free();
            throw;
        }
    }

    private static Animation Folds(Animation clip, Animation from)
    {
        var made = (Animation)clip.Duplicate();
        for (int i = 0; i < from.GetTrackCount(); ++i)
        {
            var path = from.TrackGetPath(i);
            if (!path.GetConcatenatedSubNames().ToString().StartsWith(Mark) || made.FindTrack(path, from.TrackGetType(i)) >= 0) continue;
            int track = made.AddTrack(from.TrackGetType(i));
            made.TrackSetPath(track, path);
            if (from.TrackGetType(i) == Animation.TrackType.Position3D) made.PositionTrackInsertKey(track, 0.0, from.PositionTrackInterpolate(i, 0.0));
            else made.RotationTrackInsertKey(track, 0.0, from.RotationTrackInterpolate(i, 0.0));
        }
        return made;
    }

    private static Dictionary<string, SoundTable.Choice[]> Voices(GameAssets assets)
    {
        var found = new Dictionary<string, SoundTable.Choice[]>();
        if (!ResourceLoader.Exists(Home + "sounds.res")) return found;
        var store = GD.Load<Resource>(Home + "sounds.res");
        var banks = SoundBanks.Of(assets);
        Tone blow = banks.About("Electro_Burst_1"), voice = banks.About("ELE_Hit_1");
        SoundTable.Choice[] Lends(string group, IEnumerable<string> waves, Tone tone) =>
            [.. waves.Where(w => store.HasMeta(w)).Select(w => new SoundTable.Choice(banks.Lend(Lent + group + "_" + w, store.GetMeta(w).As<AudioStreamWav>(), tone), 1f, 0.04f))];
        foreach (var (group, (waves, gain)) in Noises) found[group] = Lends(group, waves, blow with { Volume = gain });
        foreach (var (group, lines) in Words) found[group] = Lends(group, lines.Select(l => "AV_0203_" + l), voice with { Volume = 1f });
        return found.Where(f => f.Value.Length > 0).ToDictionary(f => f.Key, f => f.Value);
    }
}
