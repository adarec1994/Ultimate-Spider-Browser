using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class GwenVoice
{
    private const string Bank = "res://characters/spider_gwen/voice.res";
    private const string Hurt = "hurt1 hurt2 hurt3 hurt4 hurt5 hurt6 hurt7", Blown = "blown1 blown2 blown3 blown4 down1", Dodged = "heads_up see_me sorry_fellas oh_no talent cute",
        Stung = Blown + " come_on not_sign_up not_cool", Winning = "take_that beats repeat drummer guts redo universe", Taunts = "villain mom know_you loser universe redo audition",
        Impatient = "geezers forever anytime wait", Beware = "oh_no easy wait", Opening = "ready were_on finish_him count_in take_that", Late = "practice father forever anytime";

    private static readonly Dictionary<string, (string Lines, float Gain)> Cast = new()
    {
        ["ko"] = (Blown, 1f), ["hit"] = (Hurt, 0.9f), ["grunt"] = (Blown, 0.9f), ["biped_physics_start"] = (Blown, 0.9f),
        ["breath"] = ("light1 light2 light3 light4 light5 light6", 0.5f), ["kick_s"] = ("light1 light2 light3 light4 light5 light6", 0.6f),
        ["exert_s"] = ("light1 light2 light3 light4 light5 light6", 0.45f), ["exert_m"] = ("mid1 mid2 mid3 mid4 mid5 mid6 mid7 mid8", 0.5f), ["exert_w"] = ("mid1 mid2 mid3 mid4 mid5 mid6 mid7 mid8", 0.5f),
        ["exert_big"] = ("big1 big2 big3 big4 big5", 0.8f), ["kick_big"] = ("big1 big2 big3 big4 big5", 0.8f), ["kick_m"] = ("mid1 mid2 mid3 mid4 mid5 mid6 mid7 mid8", 0.7f), ["pound"] = ("mid2 mid4 big1 big2 big4", 0.8f),
        ["jump_launch"] = ("hop1 hop2 hop3 hop4 hop5 hop6", 0.7f), ["jump_double"] = ("flip1 flip2 flip3 flip4 flip5", 0.7f),
        ["hit_remark"] = ("come_on not_sign_up not_right woozy not_cool", 1f), ["dodge_remark"] = (Dodged, 1f), ["dodge_car"] = ("heads_up oh_no come_on easy", 1f),
        ["get_school"] = (Late, 1f), ["get_home"] = (Late, 1f), ["get_bugle"] = (Late, 1f), ["get_wet"] = ("come_on not_sign_up not_cool whatever", 1f), ["purse_travel"] = ("happy whatever cute", 1f),
        ["prompt"] = (Impatient, 1f), ["wrong_position"] = (Beware, 1f), ["hint_phase1"] = ("this_way anytime", 1f), ["hint_phase2"] = ("this_way repeat", 1f), ["hint_sparkingoff"] = (Opening, 1f), ["hint_sparkingon"] = (Beware, 1f),
        ["s05_beetle_far"] = (Impatient, 1f), ["s05_beetle_lasernet"] = (Beware, 1f), ["s05_beetle_energybarrier"] = (Beware, 1f), ["s05_hit_energybarrier"] = (Stung, 1f), ["s05_lasernet_cut"] = (Stung, 1f), ["s05_lasernet_damage"] = (Stung, 1f),
        ["s05_laser_hit"] = (Stung, 1f), ["s05_grenade_hit"] = (Stung, 1f), ["s05_shockwave_hit"] = (Stung, 1f), ["s05_laser_dodge"] = (Dodged, 1f), ["s05_grenade_dodge"] = (Dodged, 1f), ["s05_shockwave_dodge"] = (Dodged, 1f),
        ["s06_got_hit"] = (Stung, 1f), ["s06_battle_taunt"] = (Taunts, 1f), ["s07_fireball_hit"] = (Stung, 1f), ["s07_fireball_dodged"] = (Dodged, 1f), ["s07_goblin_damaged"] = (Winning, 1f), ["s07_goblin_tires"] = (Impatient + " cute redo", 1f),
        ["s07_the_hero"] = ("big1 big2 big3 big4", 1f), ["s13_fire_damage"] = (Stung, 1f), ["s13_tentacle_hit"] = (Stung, 1f)
    };

    internal static void Teach(GameAssets assets, SoundTable sounds)
    {
        if (!ResourceLoader.Exists(Bank)) return;
        var lines = GD.Load<Resource>(Bank);
        var banks = SoundBanks.Of(assets);
        var names = assets.Mount.HashNames;

        bool His(SoundTable.Choice choice) => names.TryGetValue(choice.Sample, out var name) && banks.About(choice.Sample).Kind != "SFX" &&
            (name.StartsWith("SPI_", StringComparison.OrdinalIgnoreCase) || name.Contains("_SPI_", StringComparison.OrdinalIgnoreCase));

        sounds.Recast((group, choices) =>
        {
            var his = choices.Where(His).ToArray();
            if (his.Length == 0) return choices;
            var rest = choices.Except(his);
            if (!Cast.TryGetValue(group, out var part)) return [.. rest];
            var hers = part.Lines.Split(' ').Where(l => lines.HasMeta(l)).Distinct().ToArray();
            if (hers.Length == 0) return choices;
            var tone = banks.About(his[0].Sample);
            float weight = his.Sum(c => c.Weight) / hers.Length;
            return [.. hers.Select(line => new SoundTable.Choice(banks.Lend($"GWEN_{group}_{line}", lines.GetMeta(line).As<AudioStreamWav>(), tone with { Volume = tone.Volume * part.Gain }), weight, 0.03f)), .. rest];
        });
    }
}
