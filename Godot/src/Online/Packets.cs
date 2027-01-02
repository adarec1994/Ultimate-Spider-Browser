using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SpiderBrowser.Online;

internal enum Seen : byte
{
    Everyone, ById, Lan,
}

internal enum PacketKind : byte
{
    Query = 1,
    Info,
    Knock,
    Hello, Challenge, Join, Refused, Data, Bye,
    Loose,
}

internal enum Refusal : byte
{
    Full, WrongId, OtherVersion, Closed,
}

internal enum Farewell : byte
{
    Left, Kicked,
}

internal sealed record GameInfo(ulong Handle, string Id, Seen Seen, string Title, string Host, string Campaign, string Area, int Players, int Most);

internal static class Packets
{
    public const int QuerySize = 400, Longest = 1200, NonceSize = 16, ProofSize = 16, SealSize = 8;
    public const byte Version = 11;
    public const int LongestName = 24;
    private const int LongestText = 48;
    private static readonly byte[] Mark = "USPB"u8.ToArray();

    public static byte[] Make(PacketKind kind, Action<BinaryWriter>? fill = null, int size = 0)
    {
        var to = new MemoryStream();
        using var writer = new BinaryWriter(to, Encoding.UTF8);
        writer.Write(Mark);
        writer.Write(Version);
        writer.Write((byte)kind);
        fill?.Invoke(writer);
        writer.Flush();
        if (to.Length < size) to.SetLength(size);
        return to.ToArray();
    }

    public static bool IsOurs(byte[] packet) => packet.Length >= 6 && packet.AsSpan(0, 4).SequenceEqual(Mark);

    public static (PacketKind Kind, byte Version, BinaryReader Body) Open(byte[] packet) =>
        ((PacketKind)packet[5], packet[4], new BinaryReader(new MemoryStream(packet, 6, packet.Length - 6), Encoding.UTF8));

    public static string Clean(string text, int longest) =>
        new string([.. text.Where(c => !char.IsControl(c) && !char.IsSurrogate(c) && c is not ('<' or '>' or '&' or '"' or '\\' or ';'))]).Trim() is var clean && clean.Length > longest ? clean[..longest] : clean;

    public static void Write(BinaryWriter to, GameInfo info)
    {
        to.Write(info.Handle);
        to.Write(info.Id);
        to.Write((byte)info.Seen);
        foreach (string text in (string[])[info.Title, info.Host, info.Campaign, info.Area]) to.Write(Clean(text, LongestText));
        to.Write((byte)info.Players);
        to.Write((byte)info.Most);
    }

    public static GameInfo ReadInfo(BinaryReader from)
    {
        ulong handle = from.ReadUInt64();
        string id = from.ReadString();
        var seen = (Seen)from.ReadByte();
        string Text() => Clean(from.ReadString(), LongestText);
        return new(handle, GameId.Read(id) ?? "", seen, Text(), Text(), Text(), Text(), from.ReadByte(), from.ReadByte());
    }

    public static byte[] SharedKey(string id, byte[] theirs, byte[] ours) => HMACSHA256.HashData(Encoding.ASCII.GetBytes(id), (byte[])[.. theirs, .. ours]);

    public static byte[] Proof(byte[] key) => HMACSHA256.HashData(key, "join"u8)[..ProofSize];

    public static byte[] Seal(byte[] key, byte[] packet, bool fromHost) => [.. packet, .. Stamp(key, packet, fromHost)];

    public static bool IsSealed(byte[] key, byte[] packet, bool fromHost) => packet.Length > SealSize
        && CryptographicOperations.FixedTimeEquals(packet.AsSpan(packet.Length - SealSize), Stamp(key, packet.AsSpan(0, packet.Length - SealSize), fromHost));

    private static byte[] Stamp(byte[] key, ReadOnlySpan<byte> packet, bool fromHost) => HMACSHA256.HashData(key, (byte[])[.. packet, (byte)(fromHost ? 1 : 0)])[..SealSize];
}
