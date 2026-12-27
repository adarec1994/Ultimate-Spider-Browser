using Godot;
using System;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Archive;

internal static class OldSaves
{
    private const string Before = "Ultimate Spider-Browser", Saves = "saves";
    private static bool _done;

    internal static void Bring()
    {
        if (_done || Engine.IsEditorHint()) return;
        _done = true;
        string now = OS.GetUserDataDir(), old = Path.Combine(Path.GetDirectoryName(now) ?? "", Before);
        if (Path.GetFileName(now) == Before || !Directory.Exists(old) || Settled(now)) return;
        try
        {
            Copy(Path.Combine(old, Saves), Path.Combine(now, Saves));
            Copy(old, now);
            GD.Print($"[Saves] Brought over from {old}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[Saves] Could not bring over {old}: {e.Message}");
        }
    }

    private static bool Settled(string folder) => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.cfg").Any();

    private static void Copy(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from, "*.cfg"))
        {
            string made = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(made)) File.Copy(file, made);
        }
    }
}
