using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal static class MilesVoice
{
    private const string Hurt = "hurt1 hurt2 hurt3 hurt4 hurt5 hurt6 hurt7", Blown = "blown1 blown2 blown3 blown4 blown5 blown6 down1", Dodged = "heads_up nope nah suck yikes young",
        Stung = Blown + " not_expected less_fun dont_like tingling", Winning = "win_column something amazing wrong_spidey wanted foot_sore again ultimate", Taunts = "suck complaint impressive hypno wanted resume raft wrong_spidey",
        Impatient = "quick sightseeing time when_fight", Beware = "yikes dont_like hang_on", Opening = "show_them break_baddies favorite move_in venom_strike time", Late = "ganke quick sightseeing time";

    internal static readonly Dictionary<string, (string Lines, float Gain)> Cast = new()
    {
        ["ko"] = (Blown, 1f), ["hit"] = (Hurt, 0.9f), ["grunt"] = (Blown, 0.9f), ["biped_physics_start"] = (Blown, 0.9f),
        ["breath"] = ("light1 light2 light3 light4 light5 light6 light7 light8", 0.5f), ["kick_s"] = ("light1 light2 light3 light4 light5 light6 light7 light8", 0.6f),
        ["exert_s"] = ("light1 light2 light3 light4 light5 light6 light7 light8", 0.45f), ["exert_m"] = ("mid1 mid2 mid3 mid4 mid5 mid6", 0.5f), ["exert_w"] = ("mid1 mid2 mid3 mid4 mid5 mid6", 0.5f),
        ["exert_big"] = ("big1 big2 big3 big4 big5 big6", 0.8f), ["kick_big"] = ("big1 big2 big3 big4 big5 big6", 0.8f), ["kick_m"] = ("mid1 mid2 mid3 mid4 mid5 mid6", 0.7f), ["pound"] = ("mid2 mid4 big1 big2 big4 venom_strike", 0.8f),
        ["jump_launch"] = ("hop1 hop2 hop3 hop4 hop5 hop6", 0.7f), ["jump_double"] = ("flip1 flip2 flip3 flip4", 0.7f),
        ["hit_remark"] = ("not_expected less_fun tingling dont_like pull_together", 1f), ["dodge_remark"] = (Dodged, 1f), ["dodge_car"] = ("heads_up yikes nope did_not_mean", 1f),
        ["get_school"] = (Late, 1f), ["get_home"] = (Late, 1f), ["get_bugle"] = (Late, 1f), ["get_wet"] = ("not_expected good_webs less_fun dont_like", 1f), ["purse_travel"] = ("love_gig just_another amazing", 1f),
        ["prompt"] = (Impatient, 1f), ["wrong_position"] = (Beware, 1f), ["hint_phase1"] = ("this_way time", 1f), ["hint_phase2"] = ("this_way again", 1f), ["hint_sparkingoff"] = (Opening, 1f), ["hint_sparkingon"] = (Beware, 1f),
        ["s05_beetle_far"] = (Impatient, 1f), ["s05_beetle_lasernet"] = (Beware, 1f), ["s05_beetle_energybarrier"] = (Beware, 1f), ["s05_hit_energybarrier"] = (Stung, 1f), ["s05_lasernet_cut"] = (Stung, 1f), ["s05_lasernet_damage"] = (Stung, 1f),
        ["s05_laser_hit"] = (Stung, 1f), ["s05_grenade_hit"] = (Stung, 1f), ["s05_shockwave_hit"] = (Stung, 1f), ["s05_laser_dodge"] = (Dodged, 1f), ["s05_grenade_dodge"] = (Dodged, 1f), ["s05_shockwave_dodge"] = (Dodged, 1f),
        ["s06_got_hit"] = (Stung, 1f), ["s06_battle_taunt"] = (Taunts, 1f), ["s07_fireball_hit"] = (Stung, 1f), ["s07_fireball_dodged"] = (Dodged, 1f), ["s07_goblin_damaged"] = (Winning, 1f), ["s07_goblin_tires"] = (Impatient + " less_fun suck", 1f),
        ["s07_the_hero"] = ("big1 big2 big3 big4", 1f), ["s13_fire_damage"] = (Stung, 1f), ["s13_tentacle_hit"] = (Stung, 1f)
    };
}
