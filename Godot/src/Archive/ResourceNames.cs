using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SpiderBrowser.Archive;

internal static class ResourceNames
{
    // Prefer the same text format as the C++ browser. No embedded dictionary.
    public static Dictionary<uint, string> Load(IEnumerable<GameEntry> entries,
        List<string> warnings, CancellationToken token)
    {
        foreach (string extension in new[] { ".txt", ".bin" })
        {
            foreach (GameEntry entry in entries.Where(e => e.Kind == GameKind.File &&
                e.Name.Equals("string_hash_dictionary" + extension, StringComparison.OrdinalIgnoreCase)))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var names = new Dictionary<uint, string>();
                    if (extension == ".txt")
                        ReadText(entry.Source, names, token);
                    else
                        ReadBinary(entry.ReadBytes(64 * 1024 * 1024), names, token);
                    if (names.Count != 0)
                        return names;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    warnings.Add($"{entry.Path}: {e.Message}");
                }
            }
        }
        return new();
    }

    private static void ReadText(string file, Dictionary<uint, string> names, CancellationToken token)
    {
        foreach (string line in File.ReadLines(file))
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<char> text = line.AsSpan().Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                text = text[2..];
            int separator = text.IndexOfAny(' ', '\t');
            if (separator > 0 && uint.TryParse(text[..separator], NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out uint hash))
                names[hash] = text[separator..].TrimStart().ToString();
        }
    }

    private static void ReadBinary(ReadOnlySpan<byte> bytes, Dictionary<uint, string> names,
        CancellationToken token)
    {
        if (!bytes.StartsWith("shd\0"u8))
            return;

        for (int pos = 16; pos <= bytes.Length - 8; pos++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[pos..]) != 0x15BADBAD)
                continue;
            token.ThrowIfCancellationRequested();
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(pos - 4)..]);
            if (length is 0 or > 255 || length > bytes.Length - pos - 8)
                continue;
            uint hash = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(pos - 12)..]);
            var text = bytes.Slice(pos + 8, (int)length);
            int end = text.IndexOf((byte)0);
            if (end != 0)
                names[hash] = Encoding.UTF8.GetString(end < 0 ? text : text[..end]);
        }
    }
}
