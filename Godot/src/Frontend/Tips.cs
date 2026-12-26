using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

internal static class Tips
{
    private const string FileName = "user://display.cfg";
    private enum Level { All, Objectives, Off }
    private static readonly string[] Names = ["SHOW ALL", "OBJECTIVES ONLY", "OFF"];
    private static Level s_level = Read();

    internal static string Value => Names[(int)s_level];

    internal static string Hint => s_level switch
    {
        Level.All => "LEFT / RIGHT TO ADJUST",
        Level.Objectives => "NO TUTORIALS OR INFO BOXES. THE MESSAGE LOG KEEPS THEM",
        _ => "ONLY QUESTIONS AND RESULTS ARE SHOWN"
    };

    private static Level Read()
    {
        using var config = new ConfigFile();
        config.Load(FileName);
        return (Level)Math.Clamp(config.GetValue("display", "tips", 0).AsInt32(), 0, Names.Length - 1);
    }

    internal static void Cycle(int by)
    {
        s_level = (Level)Mathf.PosMod((int)s_level + by, Names.Length);
        using var config = new ConfigFile();
        config.Load(FileName);
        config.SetValue("display", "tips", (int)s_level);
        if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save display preferences.");
    }

    internal static bool Boxes => s_level == Level.All;

    internal static bool Lets(string text) => s_level switch
    {
        Level.All => true,
        Level.Objectives => !Binds.Teaches(text) || text.StartsWith("RAPIDLY", StringComparison.OrdinalIgnoreCase) || text.Contains("TO START", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
