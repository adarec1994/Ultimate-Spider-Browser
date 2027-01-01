using Godot;

namespace SpiderBrowser.Frontend;

internal static class GameOptions
{
    private const string FileName = "user://display.cfg";
    private static bool? s_sketches;

    internal static bool Sketches => s_sketches ??= Read("sketch_covers", false);

    private static bool Read(string key, bool usual)
    {
        using var config = new ConfigFile();
        config.Load(FileName);
        return config.GetValue("display", key, usual).AsBool();
    }

    internal static void TurnSketches()
    {
        s_sketches = !Sketches;
        using var config = new ConfigFile();
        config.Load(FileName);
        config.SetValue("display", "sketch_covers", s_sketches.Value);
        if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save display preferences.");
    }
}
