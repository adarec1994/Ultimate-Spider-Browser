using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SpiderBrowser.Archive;

public enum GameKind { Directory, File, Pack, Resource }

public sealed class GameEntry
{
    private readonly List<GameEntry> _children = new();

    internal GameEntry(string name, string path, string source, GameKind kind, long size = 0,
        long offset = 0, uint hash = 0, uint type = 0)
    {
        Name = name;
        Path = path;
        Source = source;
        Kind = kind;
        Size = size;
        Offset = offset;
        Hash = hash;
        Type = type;
    }

    public string Name { get; }
    public string Path { get; }
    public string Source { get; }
    public GameKind Kind { get; }
    public bool IsFolder => Kind is GameKind.Directory or GameKind.Pack;
    public string? PackError { get; internal set; }
    public long Size { get; }
    public long Offset { get; }
    public uint Hash { get; }
    public uint Type { get; }
    public IReadOnlyList<GameEntry> Children => _children;
    internal void Add(GameEntry child) => _children.Add(child);

    // A virtual path is never translated back into an arbitrary OS path.
    public byte[] ReadBytes(int maxBytes)
    {
        if (Size > maxBytes)
            throw new InvalidOperationException("Cannot read this entry within the requested limit.");

        return ReadPrefix(maxBytes);
    }

    public byte[] ReadPrefix(int maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (Kind == GameKind.Directory)
            throw new InvalidOperationException("Cannot read a directory.");

        using var stream = File.OpenRead(Source);
        if (Offset + Size > stream.Length)
            throw new EndOfStreamException("The file changed. Rescan the game directory.");
        stream.Position = Offset;
        byte[] bytes = new byte[(int)Math.Min(Size, maxBytes)];
        stream.ReadExactly(bytes);
        return bytes;
    }
}

public sealed class GameMount
{
    public const string RootPath = "game://";
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, GameEntry> _entries = new(Names);
    private readonly List<string> _warnings = new();

    public GameEntry Root { get; }
    internal IEnumerable<GameEntry> Resources => _entries.Values.Where(e => e.Kind == GameKind.Resource);
    public IReadOnlyList<string> Warnings => _warnings;
    public int PackCount { get; private set; }
    public int ResourceCount { get; private set; }

    private GameMount(string directory)
    {
        Root = new GameEntry(RootPath, RootPath, directory, GameKind.Directory);
        _entries.Add(RootPath, Root);
    }

    public bool TryGet(string path, out GameEntry entry) => _entries.TryGetValue(path, out entry!);

    public static GameMount Scan(string directory, CancellationToken token = default)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Game directory not found: {directory}");

        // Existing settings and the USM.exe picker may point to the install root.
        // Resolve Data before enumeration so siblings never enter the index.
        var data = new DirectoryInfo(directory);
        if (!Names.Equals(data.Name, "Data"))
            data = new DirectoryInfo(Path.Combine(data.FullName, "Data"));
        if (!data.Exists)
            throw new DirectoryNotFoundException($"Data folder not found: {data.FullName}");

        var mount = new GameMount(Path.TrimEndingDirectorySeparator(data.FullName));
        mount.ScanFolder(mount.Root, token);
        var packs = mount._entries.Values.Where(e => e.Kind == GameKind.Pack).ToArray();
        if (packs.Length == 0)
            throw new InvalidDataException("No .PCPACK files found in Data. Select the Ultimate Spider-Man installation or its Data folder.");

        var names = ResourceNames.Load(mount._entries.Values, mount._warnings, token);
        foreach (GameEntry pack in packs)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach (GameEntry entry in PackDirectory.Read(pack, names))
                {
                    mount.Add(pack, entry);
                    mount.ResourceCount++;
                }
                mount.PackCount++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                pack.PackError = e.Message;
                mount._warnings.Add($"{pack.Path}: {e.Message}");
            }
        }

        if (mount.PackCount == 0)
            throw new InvalidDataException("No readable PC packs. " + mount._warnings.LastOrDefault());
        return mount;
    }

    private void Add(GameEntry parent, GameEntry entry)
    {
        if (!_entries.TryAdd(entry.Path, entry))
            throw new InvalidDataException($"Duplicate game path: {entry.Path}");
        parent.Add(entry);
    }

    private static GameKind KindOf(FileSystemInfo item) =>
        item is DirectoryInfo ? GameKind.Directory :
        Names.Equals(item.Extension, ".pcpack") ? GameKind.Pack : GameKind.File;

    private void ScanFolder(GameEntry folder, CancellationToken token)
    {
        FileSystemInfo[] children;
        try
        {
            children = new DirectoryInfo(folder.Source).GetFileSystemInfos();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _warnings.Add($"{folder.Path}: {e.Message}");
            return;
        }

        foreach (FileSystemInfo item in children.OrderBy(i => KindOf(i) == GameKind.File).ThenBy(i => i.Name, Names))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Skip symlinks and junctions, but allow ordinary OneDrive placeholders.
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) && item.LinkTarget != null)
                    continue;

                string path = (folder == Root ? RootPath : folder.Path + "/") + item.Name;
                var kind = KindOf(item);
                var entry = new GameEntry(item.Name, path, item.FullName, kind, (item as FileInfo)?.Length ?? 0);
                Add(folder, entry);
                if (kind == GameKind.Directory)
                    ScanFolder(entry, token);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _warnings.Add($"{item.FullName}: {e.Message}");
            }
        }
    }
}
