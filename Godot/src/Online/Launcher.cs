using System;
using System.IO;
using System.Security;
using Godot;
using Microsoft.Win32;

namespace SpiderBrowser.Online;

internal static class Launcher
{
    public static void Register(string application)
    {
        if (!OperatingSystem.IsWindows()) return;
        string program = OS.GetExecutablePath().Replace('/', '\\'), start = $"\"{program}\"";
        if (OS.HasFeature("editor")) start += $" --path \"{ProjectSettings.GlobalizePath("res://").TrimEnd('/')}\"";
        try
        {
            using var address = Registry.CurrentUser.CreateSubKey($@"Software\Classes\discord-{application}");
            using var command = address.CreateSubKey(@"shell\open\command");
            if (start.Equals(command.GetValue(null))) return;
            address.SetValue(null, "URL:Ultimate Spider-Man");
            address.SetValue("URL Protocol", "");
            using var icon = address.CreateSubKey("DefaultIcon");
            icon.SetValue(null, program);
            command.SetValue(null, start);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException) { GD.PushWarning($"Discord can't start the game: {e.Message}"); }
    }
}
