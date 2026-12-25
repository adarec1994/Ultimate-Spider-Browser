using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Online;

internal static class Bencode
{
    private const int Deepest = 16;

    public static byte[] Write(Dictionary<string, object> dictionary)
    {
        var to = new MemoryStream();
        Write(to, dictionary);
        return to.ToArray();
    }

    private static void Write(Stream to, object value)
    {
        void Plain(string text) => to.Write(Encoding.Latin1.GetBytes(text));
        switch (value)
        {
            case byte[] bytes:
                Plain($"{bytes.Length}:");
                to.Write(bytes);
                break;
            case string text: Write(to, Encoding.Latin1.GetBytes(text)); break;
            case int number: Plain($"i{number}e"); break;
            case Dictionary<string, object> dictionary:
                Plain("d");
                foreach (var (key, member) in dictionary.OrderBy(m => m.Key, StringComparer.Ordinal))
                {
                    Write(to, key);
                    Write(to, member);
                }
                Plain("e");
                break;
            default: throw new ArgumentException(value.GetType().Name);
        }
    }

    public static Dictionary<string, object>? Read(byte[] data)
    {
        int at = 0;
        try { return Read(data, ref at, 0) as Dictionary<string, object>; }
        catch (InvalidDataException) { return null; }
    }

    private static object Read(byte[] data, ref int at, int depth)
    {
        if (at >= data.Length || depth > Deepest) throw new InvalidDataException();
        switch (data[at])
        {
            case (byte)'i':
                at++;
                return Number(data, ref at, 'e');
            case (byte)'l':
                List<object> list = [];
                for (at++; Peek(data, at) != 'e';) list.Add(Read(data, ref at, depth + 1));
                at++;
                return list;
            case (byte)'d':
                Dictionary<string, object> dictionary = new(StringComparer.Ordinal);
                for (at++; Peek(data, at) != 'e';)
                {
                    if (Read(data, ref at, depth + 1) is not byte[] key) throw new InvalidDataException();
                    dictionary[Encoding.Latin1.GetString(key)] = Read(data, ref at, depth + 1);
                }
                at++;
                return dictionary;
            default:
                long length = Number(data, ref at, ':');
                if (length < 0 || length > data.Length - at) throw new InvalidDataException();
                at += (int)length;
                return data[(at - (int)length)..at];
        }
    }

    private static char Peek(byte[] data, int at) => at < data.Length ? (char)data[at] : throw new InvalidDataException();

    private static long Number(byte[] data, ref int at, char end)
    {
        int start = at;
        while (Peek(data, at) != end) at++;
        return long.TryParse(Encoding.Latin1.GetString(data, start, at++ - start), out long number) ? number : throw new InvalidDataException();
    }
}
