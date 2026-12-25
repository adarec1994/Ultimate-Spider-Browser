using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SpiderBrowser.Online;

internal sealed record ChatLine(string Name, string Plays, string Text, bool Own)
{
    public string Writer => Plays.Length == 0 ? Name : $"{Name} ({Plays})";
}

internal sealed class ChatLog
{
    public const int LongestLine = 200, MostLines = 100, LongestCharacter = 48;
    private const double AtOnce = 6, OneEvery = 1;

    private sealed class Allowance(double most)
    {
        private double _left = most, _at;

        public bool Spend(double now)
        {
            _left = Math.Min(most, _left + (now - _at) / OneEvery);
            _at = now;
            if (_left < 1) return false;
            _left--;
            return true;
        }
    }

    private readonly List<ChatLine> _lines = [];
    private Allowance _mine = new(AtOnce), _theirs = new(AtOnce * 2);

    public IReadOnlyList<ChatLine> Lines => _lines;
    public int Count { get; private set; }

    public void Clear()
    {
        _lines.Clear();
        Count = 0;
        (_mine, _theirs) = (new(AtOnce), new(AtOnce * 2));
    }

    public byte[]? Write(byte kind, string name, string plays, string text, double now)
    {
        text = Clean(text);
        if (text.Length == 0 || !_mine.Spend(now)) return null;
        Add(new(name, plays, text, true));
        var to = new MemoryStream();
        using var writer = new BinaryWriter(to, Encoding.UTF8);
        writer.Write(kind);
        writer.Write(plays);
        writer.Write(text);
        writer.Flush();
        return to.ToArray();
    }

    public void Hear(string name, byte[] message, double now)
    {
        try
        {
            using var body = new BinaryReader(new MemoryStream(message, 1, message.Length - 1), Encoding.UTF8);
            string plays = Packets.Clean(body.ReadString(), LongestCharacter), text = Clean(body.ReadString());
            if (text.Length > 0 && _theirs.Spend(now)) Add(new(name, plays, text, false));
        }
        catch (Exception e) when (e is IOException or ArgumentException or FormatException) { }
    }

    private void Add(ChatLine line)
    {
        _lines.Add(line);
        Count++;
        if (_lines.Count > MostLines) _lines.RemoveAt(0);
    }

    public static string Clean(string text)
    {
        var clean = new StringBuilder();
        int marks = 0;
        foreach (var letter in text.Trim().EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(letter);
            marks = kind is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark ? marks + 1 : 0;
            if (marks > 2 || kind is UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned || letter.Value == 0xfffd) continue;
            if (clean.Length + letter.Utf16SequenceLength > LongestLine) break;
            clean.Append(kind is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? " " : letter.ToString());
        }
        return clean.ToString().Trim();
    }
}
