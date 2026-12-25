using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SpiderBrowser.Online;

internal static class GameId
{
    private const string Letters = "23456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 12, Group = 4;
    private const string Book = "SpiderBrowser/1/";

    public static byte[] Games { get; } = Key("games");
    public static byte[] Seekers { get; } = Key("seekers");

    public static string Make() => Shown(RandomNumberGenerator.GetString(Letters, Length));

    public static string? Read(string text)
    {
        string bare = string.Concat(text.ToUpperInvariant().Where(c => c != '-' && !char.IsWhiteSpace(c)));
        return bare.Length == Length && bare.All(Letters.Contains) ? Shown(bare) : null;
    }

    private static string Shown(string bare) => string.Join('-', bare.Chunk(Group).Select(g => new string(g)));

    public static byte[] GameKey(string id) => Key("game/" + id);
    public static byte[] SeekerKey(string id) => Key("seeker/" + id);

    public static ulong Handle(string id) => BitConverter.ToUInt64(SHA256.HashData(Encoding.ASCII.GetBytes("handle/" + id)));

    private static byte[] Key(string text) => SHA1.HashData(Encoding.ASCII.GetBytes(Book + text));
}
