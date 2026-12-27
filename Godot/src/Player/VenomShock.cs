using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

internal sealed class VenomShock
{
    internal const uint Hits = 32, Bursts = 33, Charges = 40;
    internal const string Crackle = "miles_crackle", Zap = "miles_zap", Boom = "miles_burst";
    internal static readonly string[] Limbs = ["BIP01 R HAND", "BIP01 L HAND", "BIP01 R FOOT", "BIP01 L FOOT"];
    private static readonly Color Yellow = new("ffc800"), Pale = new("fff3b0");
    private const float Stray = 0.18f;
    private static readonly (string Name, float Lasts)[] Spark = [("FX_SHOCKHIT_B", 0.3f), ("FX_ELECTROHIT_S_B", 0.34f)], Blast = [("FX_SHOCKHIT_B", 0.3f), ("FX_ELECTROHIT_B", 0.6f)], Glow = [("FX_ELECTROCHARGE_B", 0.4f)];
    private readonly Dictionary<string, GameEntry> _found = [];
    private readonly GameAssets _assets;

    private VenomShock(GameAssets assets)
    {
        _assets = assets;
        foreach (string home in new[] { "CITY_SHOCKER", "S02_SHOCKER_PACK", "ELECTRO_NOSUIT_PACK" })
        {
            if (!assets.TryGet($"game://packs/pc/{home}.PCPACK", out var pack)) continue;
            foreach (var (name, _) in Spark.Concat(Blast).Concat(Glow))
                if (!_found.ContainsKey(name) && pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash(name)) is { } entry && GameEffect.Create(assets, entry, quiet: true) is { } trial)
                {
                    _found[name] = entry;
                    trial.Free();
                }
        }
    }

    internal static VenomShock Create(GameAssets assets, SoundTable sounds)
    {
        sounds.Add(Zap, "SFX_Taserhit_1", "SFX_Taserhit_2", "SFX_Taserhit_3");
        sounds.Add(Crackle, "Electro_Static1", "Electro_Static2", "Electro_Static3", "Electro_Static4", "Electro_Static5");
        sounds.Add(Boom, "Electro_Discharge", "Electro_Burst_1");
        sounds.Preload([Zap, Crackle, Boom]);
        return new VenomShock(assets);
    }

    private static float Between(float low, float high) => (float)GD.RandRange(low, high);

    private static IEnumerable<(string Name, float Lasts)> Mix(bool burst)
    {
        var pool = burst ? Blast : Spark;
        int chosen = GD.RandRange(burst ? 1 : 0, pool.Length);
        return chosen == pool.Length ? pool : [pool[chosen]];
    }

    internal static bool Lucky(uint what) => GD.Randf() < (what >= Charges ? 0.35f : what == Bursts ? 0.85f : 0.45f);

    internal void Show(SpiderMan body, uint what, Vector3 at)
    {
        bool charge = what >= Charges && what < Charges + Limbs.Length;
        if (!charge && what is not (Hits or Bursts) || body.GetParent() is not { } world) return;
        int bone = charge ? body.Rig.FindBone(ClipSignal.BoneName(Limbs[what - Charges])) : -1;
        foreach (var (name, lasts) in charge ? Glow : Mix(what == Bursts))
        {
            if (!_found.TryGetValue(name, out var entry) || GameEffect.Create(_assets, entry, quiet: true) is not { } effect) continue;
            (effect.Wash, effect.Left) = (Yellow.Lerp(Pale, GD.Randf() * 0.5f), lasts * Between(0.6f, 1.35f));
            effect.Size *= what == Bursts ? Between(0.9f, 1.5f) : Between(0.55f, 1.3f);
            effect.Rotation = new Vector3(GD.Randf(), GD.Randf(), GD.Randf()) * MathF.Tau;
            if (bone >= 0)
            {
                var grip = new BoneAttachment3D { BoneIdx = bone };
                body.Rig.AddChild(grip);
                grip.AddChild(effect);
                effect.TreeExited += grip.QueueFree;
                continue;
            }
            world.AddChild(effect);
            effect.GlobalPosition = at + new Vector3(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f)) * Stray;
        }
    }
}
