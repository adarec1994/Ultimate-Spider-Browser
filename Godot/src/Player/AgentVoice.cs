using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class AgentVoice
{
    private static readonly string[] Short = Takes("EX", 2, 3, 11, 12, 13, 14), Long = Takes("EX", 1, 4, 6, 7, 8, 9), Hurt = Takes("HR", [.. Enumerable.Range(1, 12)]),
        Badly = Takes("HR", 13, 14), Out = Takes("KO", [.. Enumerable.Range(1, 12)]);

    private static readonly string[] Others = ["SPI_", "VEN_Exert", "VEN_Kill", "VEN_Exhale", "VEN_Inhale"];

    private static string[] Takes(string kind, params int[] numbers) =>
        Array.ConvertAll(numbers, n => $"REA_01{kind}{n:00}_FL1_{kind switch { "EX" => "exert", "HR" => "hit", _ => "ko" }}");

    private static string[] Part(string group) => group switch
    {
        "exert_a" or "exert_jump" or "exert_land" or "exert_quick" or "exert_b" => Short,
        "exert_c" or "exert_d" or "exert_feed" or "roar" => Long,
        "exert_pain" or "exert_hit" or "hit" or "pain" => Hurt,
        "exert_pain_big" => Badly,
        "ko" or "grunt" or "biped_physics_start" or "death" => Out,
        _ => []
    };

    internal static void Teach(GameAssets assets, SoundTable sounds)
    {
        var banks = SoundBanks.Of(assets);
        if (assets.TryGet("game://packs/pc/ULTIMATE_SPIDERMAN.PCPACK", out var spider) &&
            spider.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash("ULTIMATE_SPIDERMAN")) is { } entity)
            sounds.Adopt(entity.ReadBytes(16 << 20));
        var names = assets.Mount.HashNames;
        bool Speaks(SoundTable.Choice choice) => banks.About(choice.Sample).Kind != "SFX" ||
            names.TryGetValue(choice.Sample, out var name) && Array.Exists(Others, other => name.StartsWith(other, StringComparison.OrdinalIgnoreCase));
        sounds.Recast((group, choices) =>
        {
            var own = Part(group);
            var rest = Array.FindAll(choices, c => !Speaks(c));
            if (own.Length == 0) return rest.Length == choices.Length ? choices : rest;
            return [.. own.Select(take => new SoundTable.Choice(GameAssets.Hash(take), 1f, 0.04f)), .. rest];
        });
        foreach (string group in new[] { "ko", "hit", "grunt", "exert_a", "exert_c", "exert_pain" })
            if (sounds.Find(group) == null) sounds.Add(group, Part(group));
        sounds.Add("agent_rifle", "GUN_POL_PSTL_SHOT_1", "GUN_POL_PSTL_SHOT_2");
        sounds.Add("agent_launcher", "GUN_MERC_GRENLNCH_SHOT_1");
        sounds.Add("agent_sniper", "GUN_MERC_SHOTGUN_SHOT_1");
        sounds.Add("agent_pulse", "BEE_LaserGun_Shot_1");
        sounds.Add("agent_charge", "BEE_LASER_SWEEP_LP_1");
        sounds.Add("agent_boom", "BEE_GREN_EXPLO_1", "GUN_MERC_GRENLNCH_EXPLO_1");
        foreach (string side in new[] { "L", "R" })
            foreach (string step in new[] { "footstep_", "wallcrawlstep_" })
                sounds.Add(step + side.ToLowerInvariant(), $"FS_SM_{side}_1_Asphalt", $"FS_SM_{side}_2_Asphalt", $"FS_SM_{side}_3_Asphalt");
    }
}
