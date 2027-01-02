using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class ClassicData
{
    private const string Home = "res://characters/electro/", Mark = "elx_", Lent = "ELX_";
    internal const string Figure = Home + "classic.res", State = "Classic_";

    private static readonly Dictionary<string, (string[] Waves, float Gain)> Noises = new()
    {
        ["elx_swing"] = (["char_electro_swing_a", "char_electro_swing_b"], 0.9f), ["elx_dash"] = (["char_electro_chibitama_a", "char_electro_chibitama_b"], 0.9f),
        ["elx_crackle"] = (["cmn_efe_biribiri_loop"], 0.7f), ["elx_hum"] = (["char_electro_taiden_loop"], 0.6f), ["elx_gather"] = (["cmn_efe_tame_0"], 0.9f), ["elx_wind"] = (["cmn_efe_kazekiri_1"], 0.8f),
        ["elx_ground"] = (["cmn_jimen_tataki", "cmn_impact_1"], 1f), ["elx_deep"] = (["cmn_impact_low"], 0.9f), ["elx_thunder"] = (["cmn_map_kaminari_a", "cmn_map_kaminari_b", "cmn_map_kaminari_c", "cmn_map_kaminari_d"], 1f),
        ["elx_hit"] = (["hit_energy_a", "hit_energy_b"], 0.8f), ["elx_spark"] = (["cmn_element_thunder_a"], 0.7f), ["elx_blast"] = (["cmn_ikioi"], 1f), ["elx_slide"] = (["cmn_suberikomi"], 0.8f),
        ["elx_dodge"] = (["cmn_kaiten", "cmn_jump_0_roll"], 0.7f), ["elx_jump"] = (["cmn_jump_0_a", "cmn_jump_0_b"], 0.7f), ["elx_step"] = (["ft_Ground_run_normal_1", "ft_Ground_run_normal_2", "ft_Ground_run_normal_3", "ft_Ground_run_normal"], 0.55f),
        ["elx_land"] = (["ft_Ground_land_normal", "ft_Ground_land_normal_1"], 0.8f)
    };

    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["elx_light"] = ["001_d", "003_a", "003_b", "003_c", "003_d"], ["elx_strong"] = ["004_a", "004_b", "004_d", "005_a", "005_c"], ["elx_mighty"] = ["007_a", "007_b", "008_a", "009_a"], ["elx_leaps"] = ["045_a", "045_b", "045_c", "045_d", "045_e"],
        ["elx_rolls"] = ["053_a", "053_b", "054_b", "054_c"], ["elx_charges"] = ["012"], ["elx_bursts"] = ["013"], ["elx_lances"] = ["014"], ["elx_dashes"] = ["015"], ["elx_boasts"] = ["066", "072_a", "072_b", "072_c", "072_d", "072_e", "072_f", "072_g", "072_h", "072_i"],
        ["exert_pain"] = ["049_a", "049_b", "049_c"], ["exert_hit"] = ["049_a", "049_b", "049_c", "050_a", "050_b"], ["pain"] = ["050_a", "050_b", "050_c", "050_d", "050_e"], ["hit"] = ["049_a", "049_b", "049_c"], ["ko"] = ["034_a", "034_b", "034_c"],
        ["exert_attack"] = ["004_a", "004_b", "005_a"], ["exert_big"] = ["007_a", "007_b"], ["exert_a"] = ["001_d", "003_a", "003_b"], ["electro_laughs"] = ["072_d", "072_e", "072_f"], ["electro_feeds"] = ["012", "013"],
        ["general_taunt"] = ["072_a", "072_b", "072_c", "066"], ["attack_taunt"] = ["072_a", "072_b", "072_g", "072_i"], ["electro_wild"] = ["072_d", "072_e", "072_h"]
    };

    internal static bool Ready => ResourceLoader.Exists(Home + "moves.res") && ResourceLoader.Exists(Figure) && StormFx.Ready;

    internal static Animation? Clip(string name) => Ready ? GD.Load<AnimationLibrary>(Home + "moves.res").GetAnimation(Mark + name) : null;

    internal static void Teach(Action<string, Animation> keep)
    {
        if (!Ready) return;
        var library = GD.Load<AnimationLibrary>(Home + "moves.res");
        foreach (var clip in library.GetAnimationList()) keep(State + clip.ToString()[Mark.Length..], library.GetAnimation(clip));
    }

    internal static Dictionary<string, SoundTable.Choice[]> Voices(GameAssets assets)
    {
        var found = new Dictionary<string, SoundTable.Choice[]>();
        if (!ResourceLoader.Exists(Home + "sounds.res")) return found;
        var store = GD.Load<Resource>(Home + "sounds.res");
        var banks = SoundBanks.Of(assets);
        Tone blow = banks.About("Electro_Burst_1"), voice = banks.About("ELE_Hit_1");
        SoundTable.Choice[] Lends(string group, IEnumerable<string> waves, Tone tone) =>
            [.. waves.Where(w => store.HasMeta(w)).Select(w => new SoundTable.Choice(banks.Lend(Lent + group + "_" + w, store.GetMeta(w).As<AudioStreamWav>(), tone), 1f, 0.04f))];
        foreach (var (group, (waves, gain)) in Noises) found[group] = Lends(group, waves, blow with { Volume = gain });
        foreach (var (group, lines) in Words) found[group] = Lends(group, lines.Select(l => "AV_0204_" + l), voice with { Volume = 1f });
        return found.Where(f => f.Value.Length > 0).ToDictionary(f => f.Key, f => f.Value);
    }
}
