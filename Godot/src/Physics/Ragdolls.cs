using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Physics;

internal static class Ragdolls
{
    private const string FileName = "user://display.cfg";
    private static readonly uint Thrown = GameAssets.Hash("Enter_Prop_Physics");
    private static readonly HashSet<uint> Topples = [Thrown, GameAssets.Hash("Knock_Down_Blow"), GameAssets.Hash("Blast_Up")];
    private static bool? s_on;

    internal static readonly Fall Topple = new("", Thrown, "", 14f, 9f, 1f, 0f, true, [Stops("idle", 0.6f), Over("idle", 2.2f)]);
    internal static readonly Fall Drop = new("", Thrown, "", 9f, 4f, 1f, 0f, true, [Stops("idle", 0.6f), Over("idle", 4f)]);

    private static Fall.Exit Stops(string to, float least) => new(to, [(0x81, 0.9f, 1.1f), (0x5B, least, float.MaxValue)]);
    private static Fall.Exit Over(string to, float most) => new(to, [(0x5B, most, float.MaxValue)]);

    internal static bool On
    {
        get
        {
            if (s_on is { } known) return known;
            using var config = new ConfigFile();
            config.Load(FileName);
            s_on = config.GetValue("display", "ragdolls", false).AsBool();
            return s_on.Value;
        }
        set => s_on = value;
    }

    internal static void Toggle()
    {
        On = !On;
        using var config = new ConfigFile();
        config.Load(FileName);
        config.SetValue("display", "ragdolls", On);
        if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save display preferences.");
    }

    internal static bool Floors(uint reaction) => Topples.Contains(reaction);

    internal static bool Takes(Skeleton3D? rig) => On && rig != null && Array.TrueForAll(RagdollParts.Man, p => rig.FindBone(p.First) >= 0 && rig.FindBone(p.Last) >= 0);
}
