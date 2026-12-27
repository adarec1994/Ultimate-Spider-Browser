using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SpiderBrowser.Archive;

public enum GameKind { Directory, File, Pack, Resource }

public sealed class GameEntry
{
    internal sealed class PackReader(GameEntry pack)
    {
        private FileStream? _stream;
        private byte[]? _contents;
        private readonly Dictionary<(uint Type, uint Hash), GameEntry> _local = [];
        private int _users, _loading;

        private FileStream Stream => _stream ??= new FileStream(pack.Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        internal long Size => pack.Size;
        internal void Index(GameEntry entry) => _local.TryAdd((entry.Type, entry.Hash), entry);
        internal GameEntry? Find(uint type, uint hash) => _local.GetValueOrDefault((type, hash));

        internal void Load()
        {
            lock (this)
            {
                if (_loading == 0 || _contents != null) return;
                _contents = pack.ReadAt(Stream, checked((int)Size));
            }
        }

        internal void Begin(bool loading)
        {
            lock (this)
            {
                ++_users;
                if (loading) ++_loading;
            }
        }

        internal void End(bool loading)
        {
            lock (this)
            {
                if (loading && --_loading == 0) _contents = null;
                if (--_users > 0) return;
                _stream?.Dispose();
                _stream = null;
            }
        }

        internal ReadOnlyMemory<byte>? View(GameEntry entry)
        {
            lock (this)
            {
                if (_contents == null || entry.Offset + entry.Size > _contents.Length) return null;
                return _contents.AsMemory((int)entry.Offset, (int)entry.Size);
            }
        }

        internal byte[]? Read(GameEntry entry, int count)
        {
            lock (this)
            {
                if (_users == 0) return null;
                if (_contents != null && entry.Offset + count <= _contents.Length)
                    return _contents.AsSpan((int)entry.Offset, count).ToArray();
                return entry.ReadAt(Stream, count);
            }
        }
    }

    internal PackReader? Reader { get; private set; }
    private readonly List<GameEntry> _children = new();
    private volatile WeakReference<byte[]>? _buffer;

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
    internal void Add(GameEntry child)
    {
        if (Kind == GameKind.Pack)
        {
            child.Reader = Reader ??= new PackReader(this);
            Reader.Index(child);
        }
        _children.Add(child);
    }

    internal byte[]? Prefetch(int maxBytes)
    {
        if (Kind != GameKind.Pack || Size > maxBytes) return null;
        var data = ReadBytes(maxBytes);
        var buffer = new WeakReference<byte[]>(data);
        foreach (var entry in _children) entry._buffer = buffer;
        return data;
    }

    internal ReadOnlyMemory<byte> ReadMemory(int maxBytes)
    {
        if (Size <= maxBytes && Reader?.View(this) is { } view) return view;
        return ReadBytes(maxBytes);
    }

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

        int count = (int)Math.Min(Size, maxBytes);
        if (_buffer is { } cached && cached.TryGetTarget(out var data) && Offset + Size <= data.Length)
            return data.AsSpan((int)Offset, count).ToArray();
        if (Reader?.Read(this, count) is { } result) return result;
        using var stream = File.OpenRead(Source);
        return ReadAt(stream, count);
    }

    private byte[] ReadAt(FileStream stream, int count)
    {
        if (Offset + Size > stream.Length)
            throw new EndOfStreamException("The file changed. Rescan the game directory.");
        stream.Position = Offset;
        byte[] bytes = GC.AllocateUninitializedArray<byte>(count);
        stream.ReadExactly(bytes);
        return bytes;
    }
}

public sealed class GameMount
{
    private sealed class ReadSession : IDisposable
    {
        private GameEntry.PackReader[] _readers;

        private readonly bool _loading;

        internal ReadSession(GameEntry.PackReader[] readers, bool loading)
        {
            _readers = readers;
            _loading = loading;
            foreach (var reader in readers) reader.Begin(loading);
        }

        public void Dispose()
        {
            foreach (var reader in Interlocked.Exchange(ref _readers, [])) reader.End(_loading);
        }
    }

    private GameEntry.PackReader[] _readers = [];
    internal IDisposable OpenPacks(bool loading = true) => new ReadSession(_readers, loading);

    public const string RootPath = "game://";
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, GameEntry> _entries = new(Names);
    private readonly Dictionary<(uint Type, uint Hash), GameEntry> _resources = [];
    private readonly List<string> _warnings = new();

    public GameEntry Root { get; }
    internal IReadOnlyDictionary<uint, string> HashNames { get; private set; } = new Dictionary<uint, string>();
    internal GameEntry? Resource(uint type, uint hash) => _resources.GetValueOrDefault((type, hash));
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
        mount.HashNames = names;
        var contents = new List<GameEntry>?[packs.Length];
        var workers = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4) };
        Parallel.For(0, packs.Length, workers, i =>
        {
            try { contents[i] = PackDirectory.Read(packs[i], names); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                packs[i].PackError = e.Message;
            }
        });
        for (int i = 0; i < packs.Length; ++i)
        {
            token.ThrowIfCancellationRequested();
            var pack = packs[i];
            if (contents[i] is not { } entries)
            {
                mount._warnings.Add($"{pack.Path}: {pack.PackError}");
                continue;
            }
            foreach (var entry in entries) mount.Add(pack, entry);
            mount.ResourceCount += entries.Count;
            mount.PackCount++;
        }

        if (mount.PackCount == 0)
            throw new InvalidDataException("No readable PC packs. " + mount._warnings.LastOrDefault());
        mount._readers = [.. packs.Select(pack => pack.Reader).OfType<GameEntry.PackReader>()];
        return mount;
    }

    private void Add(GameEntry parent, GameEntry entry)
    {
        if (!_entries.TryAdd(entry.Path, entry))
            throw new InvalidDataException($"Duplicate game path: {entry.Path}");
        if (entry.Kind == GameKind.Resource) _resources.TryAdd((entry.Type, entry.Hash), entry);
        parent.Add(entry);
    }

    private static GameKind KindOf(FileSystemInfo item) =>
        item is DirectoryInfo ? GameKind.Directory :
        Names.Equals(item.Extension, ".pcpack") || Names.Equals(item.Extension, ".pak") ? GameKind.Pack : GameKind.File;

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
