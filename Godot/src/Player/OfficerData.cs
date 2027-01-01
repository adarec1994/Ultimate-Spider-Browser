using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal static class OfficerData
{
    internal const string Name = "GMU_COP_THIN", Stout = "GMU_COP_FAT", Pack = "CITY_THIN_COP", StoutPack = "CITY_FAT_COP", Idle = "gmu_ctidl", StoutIdle = "gmu_cfidl", Shoots = "GMU_CTAimedGunShoot";
    private const ClipHeight.Rule Keeps = ClipHeight.Rule.Keeps;
    internal const int Badge = 1;

    internal static Outfit? Cap(GameAssets assets, GameEntry pack)
    {
        foreach (var entity in pack.Children.Where(e => e.Type == 4 && e.Size > 15000))
            if (Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames) is { } clothes && clothes.Outfits.FirstOrDefault(o => o.Name.StartsWith("cop", StringComparison.OrdinalIgnoreCase)) is { } found) return found;
        return null;
    }

    private static readonly GunnerData.Kit Kit = new(HeroRole.Officer, Name, Idle, "gss",
    [
        new("idle", Idle, true, 0x80), new("Walk", "gmu_ctwalk", true), new("RUN", "gmu_ctrun", true), new("Fidget1", "gmu_ctlost"), new("Fidget2", "gmu_ctidlnm"),
        new(GunnerData.Arrests, "gmu_ctarrestbk", Kind: GunnerData.Arrests), new("Officer_Cheers", "gmu_ctcheer"), .. GunnerData.Sidesteps("gss", "gmu_ctwalk"),
        new(GunnerData.Drives, "gss_cara_idl_df", true, Kind: GunnerData.Drives, High: Keeps), new(GunnerData.GetsIn, "gss_cara_getin_df", Kind: GunnerData.GetsIn, High: Keeps), new(GunnerData.GetsOut, "gss_cara_getout_df", Kind: GunnerData.GetsOut, High: Keeps),
        new("fall_subdued", "gss_knockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gss_lieground", true, Kind: "lie_subdued")
    ], [("Fidget1", 0.08f), ("Fidget2", 0.08f), ("idle", 0.84f)], Heard) { Extras = "CITY_CARA_COP_ANIM_PACK;CITY_COVER_COP_PACK", Wears = Cap };

    internal static Officer Create(GameAssets assets) => GunnerData.Create<Officer>(assets, Kit);

    private static void Heard(SoundTable sounds)
    {
        static string[] Lines(string chapter, int count, string act) => [.. Enumerable.Range(1, count).Select(i => $"CIT_{chapter}{i:00}_PM1_{act}")];
        sounds.Add("officer_radio", Lines("06PN", 11, "COPRADIO"));
        sounds.Add("officer_arrests", Lines("07PN", 10, "ARREST"));
        sounds.Add("officer_shoots", Lines("07PN", 10, "SHOOT"));
        sounds.Add("officer_quips", Lines("07PN", 10, "QUIP"));
        sounds.Add("officer_wins", Lines("07PN", 30, "POS"));
        sounds.Add("officer_chases", Lines("05PN", 10, "CHASE"));
        sounds.Add("officer_boom", "GUN_MERC_GRENLNCH_EXPLO_1");
        sounds.Add("officer_call", "AMB_Ambulance_Radio_1", "AMB_Ambulance_Radio_2", "AMB_Ambulance_Radio_3", "AMB_Ambulance_Radio_4");
        sounds.Preload(["officer_call", "officer_boom"]);
    }
}
