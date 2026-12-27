using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Archive;

internal static class GameFolder
{
    private const string Kept = "user://game.cfg", Section = "usm_mount", Key = "game_directory";
    private static GameMount? _opened;

    internal static string Problem { get; set; } = "";

    internal static string Find()
    {
        OldSaves.Bring();
        string[] args = OS.GetCmdlineUserArgs();
        int option = Array.IndexOf(args, "--usm-dir");
        if (option >= 0 && option + 1 < args.Length) return args[option + 1];
        string beside = Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        return new[] { Read("res://.godot/editor/project_metadata.cfg"), Read(Kept), beside }.FirstOrDefault(Holds) ?? "";
    }

    internal static GameMount Open(string path)
    {
        var mount = _opened ?? GameMount.Scan(path);
        _opened = null;
        return mount;
    }

    internal static void Keep(string path, GameMount mount)
    {
        _opened = mount;
        using var cfg = new ConfigFile();
        cfg.SetValue(Section, Key, path);
        cfg.Save(Kept);
    }

    internal static string Locate(string program, Action<int, int> counted)
    {
        string root = Path.GetDirectoryName(program) ?? "";
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"{root} is not there.");
        var found = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var left = new Stack<(string Folder, string Data)>([(root, NameOf(root) ? root : "")]);
        int files = 0, packs = 0;
        while (left.TryPop(out var at))
        {
            try
            {
                foreach (var item in new DirectoryInfo(at.Folder).EnumerateFileSystemInfos())
                {
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) && item.LinkTarget != null) continue;
                    if (item is DirectoryInfo)
                    {
                        left.Push((item.FullName, NameOf(item.FullName) ? item.FullName : at.Data));
                        continue;
                    }
                    ++files;
                    if (!item.Extension.Equals(".pcpack", StringComparison.OrdinalIgnoreCase)) continue;
                    ++packs;
                    if (at.Data.Length != 0) found[at.Data] = found.GetValueOrDefault(at.Data) + 1;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            counted(files, packs);
        }
        if (found.Count == 0) throw new InvalidDataException($"No Ultimate Spider-Man game files were found in {root}. Choose the USM.exe that has the Data folder next to it.");
        return found.MaxBy(f => f.Value).Key;
    }

    private static string Read(string file)
    {
        using var cfg = new ConfigFile();
        return cfg.Load(file) == Error.Ok ? cfg.GetValue(Section, Key, "").AsString() : "";
    }

    private static bool NameOf(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)).Equals("Data", StringComparison.OrdinalIgnoreCase);

    private static bool Holds(string path) => path.Length != 0 && (NameOf(path) ? Directory.Exists(path) : Directory.Exists(Path.Combine(path, "Data", "packs")));
}
