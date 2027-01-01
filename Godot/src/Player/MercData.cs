using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal enum MercGun { Machine, Shotgun, Launcher, Rifle }

internal static class MercData
{
    internal const string Model = "GMU_SABLE_MERC", Idle = "gmu_smidl";
    internal static readonly (string Entity, string Owner, string Weapon, string Shoots)[] Arms =
    [
        ("GMU_SABLE_MERC_SAW", "sable_merc_saw", "SABLE_MERCSAW", "GMU_SMAimedGunAuto"), ("GMU_SABLE_MERC_SHOTGUN", "sable_merc_shotgun", "SABLE_MERCSHOTGUN", "GMU_SMAimedGunShoot"),
        ("GMU_SABLE_MERC_GRENADE", "sable_merc_grenade", "SABLE_MERCGRENADELAUNCHER", "GMU_SMAimedGunShoot"), ("GMU_SABLE_MERC", "SABLE_MERC", "SABLE_MERCENERGYRIFLE", "GMU_SMAimedGunShoot")
    ];
    private static readonly string[] Looks = ["gsm_saghhk2", "gsm_thck2", "gsm_tagkhk2", "gsm_shhkhk2"];
    private static readonly float[] Lives = [150f, 140f, 120f, 120f];

    private static readonly GunnerData.Own[] Clips =
    [
        new("idle", Idle, true, 0x80), new("Walk", "gmu_smwalk", true), new("RUN", "gmu_smrun", true), new("Fidget1", "gmu_smidlnm"), .. GunnerData.Sidesteps("gbs", "gmu_smwalk"),
        new("fall_subdued", "gmu_smknockdwfd", Kind: "fall_subdued"), new("lie_subdued", "gmu_smlieground", true, Kind: "lie_subdued")
    ];

    internal static Mercenary Create(GameAssets assets, HeroRole role)
    {
        int gun = Array.IndexOf(HeroRole.Mercs, role);
        var body = GunnerData.Create<Mercenary>(assets, new(role, Arms[gun].Entity, Idle, "gbs", Clips, [("Fidget1", 0.1f), ("idle", 0.9f)], Heard) { Hardy = Lives[gun], Look = Model, Wears = (from, pack) => Dressed(from, pack, role) }, merc => merc.Gun = (MercGun)gun);
        return body;
    }

    internal static Outfit? Dressed(GameAssets assets, GameEntry pack, HeroRole role)
    {
        string look = Looks[Math.Max(0, Array.IndexOf(HeroRole.Mercs, role))];
        foreach (var entity in pack.Children.Where(e => e.Type == 4 && e.Size > 15000))
            if (Wardrobe.Read(entity.ReadBytes(1 << 20), assets.Mount.HashNames)?.Outfits.FirstOrDefault(o => o.Name.Equals(look, StringComparison.OrdinalIgnoreCase)) is { } found) return found;
        return null;
    }

    internal static void Arm(GameAssets assets, GameEntry pack, HeroRole role, Skeleton3D rig)
    {
        var (_, owner, weapon, _) = Arms[Math.Max(0, Array.IndexOf(HeroRole.Mercs, role))];
        if (Gunner.Fetch(assets, pack, owner, weapon) is { } arm && Gunner.Hang(assets, rig, "Gun", arm) is { } held) held.Visible = true;
    }

    private static void Heard(SoundTable sounds)
    {
        sounds.Add("merc_launch", "GUN_MERC_GRENLNCH_SHOT_1");
        sounds.Add("merc_bounce", "GUN_MERC_GRENLNCH_BNCE_1");
        sounds.Add("merc_boom", "GUN_MERC_GRENLNCH_EXPLO_1");
        sounds.Preload(["merc_launch", "merc_bounce", "merc_boom"]);
    }
}
