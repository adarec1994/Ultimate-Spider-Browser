using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Archive;

// The parent vector and the main resource table from source/core/PackDirectory.h.
// The later TL vectors describe subobjects, not additional standalone files.
internal static class PackDirectory
{
    private const int ImageSize = 0x2BC;

    public static List<GameEntry> Read(GameEntry pack, IReadOnlyDictionary<uint, string> names)
    {
        using var stream = File.OpenRead(pack.Source);
        using var reader = new BinaryReader(stream);
        stream.Position = 0x18;
        long directory = reader.ReadUInt32();
        long dataBase = reader.ReadUInt32();
        long image = directory + 0x10;
        if (directory < 0x20 || image + ImageSize > dataBase || dataBase > stream.Length)
            throw new InvalidDataException("Invalid pack directory bounds.");

        stream.Position = directory;
        uint key = reader.ReadUInt32();
        uint flags = reader.ReadUInt32();
        int sharedOffset = reader.ReadInt32();
        ushort classId = reader.ReadUInt16();
        ushort fieldE = reader.ReadUInt16();
        uint expected = (uint)((sharedOffset + 0x7BADBA5DL - flags + classId + fieldE) & 0x0FFFFFFF) | 0x70000000;
        if (key != expected)
            throw new InvalidDataException("Invalid pack directory header.");

        long main = Align(image + ImageSize, 8);
        long shared = directory + sharedOffset;
        stream.Position = image + 4;
        int parents = reader.ReadUInt16();
        if (reader.ReadByte() == 0)
            main += parents * 4;
        else
            shared = Align(shared, 4) + parents * 4;

        stream.Position = image + 12;
        int count = reader.ReadUInt16();
        bool sharedTable = reader.ReadByte() != 0;
        // A shared counted vector starts with a 16-byte duplication descriptor.
        long table = sharedTable ? Align(shared, 8) + 16 : Align(main, 8);
        if (table < image + ImageSize || table + count * 16 > dataBase)
            throw new InvalidDataException("Resource table extends outside the directory.");

        stream.Position = table;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<GameEntry>(count);
        for (int i = 0; i < count; i++)
        {
            uint hash = reader.ReadUInt32();
            uint type = reader.ReadUInt32();
            long offset = dataBase + reader.ReadUInt32();
            long size = reader.ReadUInt32();
            if (offset + size > stream.Length)
                throw new InvalidDataException($"Resource {i} extends past the end of the pack.");

            string stem = names.TryGetValue(hash, out string? value)
                ? value.Replace('/', '_').Replace('\\', '_') : $"0x{hash:X8}";
            string ext = Extension(type);
            string name = stem + ext;
            for (int suffix = 2; !used.Add(name); suffix++)
                name = $"{stem}_{suffix}{ext}";

            entries.Add(new GameEntry(name, pack.Path + "/" + name, pack.Source, GameKind.Resource,
                size, offset, hash, type));
        }
        entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return entries;
    }

    private static long Align(long value, int n) => (value + n - 1) & -n;

    private static string Extension(uint type) => type switch
    {
        1 => ".pcanim", 2 => ".pcskel", 3 => ".als", 4 or 5 => ".ent",
        6 => ".dds", 8 => ".ifl", 10 => ".scn", 15 => ".script", 21 => ".pcm",
        50 => ".viseme", _ => ".dat"
    };
}
