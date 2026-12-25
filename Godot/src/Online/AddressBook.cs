using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;

namespace SpiderBrowser.Online;

internal sealed class AddressBook(Action<byte[], IPEndPoint> send, bool everywhere = false)
{
    public const int KeyLength = 20;
    private const int Closest = 8, AtOnce = 4, MostNodes = 200, MostAsked = 120, MostFound = 200;
    private const double Patience = 2;

    private sealed class Node(byte[]? id, IPEndPoint at)
    {
        public byte[]? Id = id;
        public readonly IPEndPoint At = at;
        public bool Asked, Answered, Failed;
        public byte[]? Token;
    }

    private sealed class Search(byte[] key, bool writes)
    {
        public readonly byte[] Key = key;
        public readonly bool Writes = writes;
        public readonly Dictionary<IPEndPoint, Node> Nodes = [];
        public readonly HashSet<IPEndPoint> Found = [];
        public int Waiting;
    }

    private readonly byte[] _id = RandomNumberGenerator.GetBytes(KeyLength);
    private readonly List<IPEndPoint> _doors = [];
    private readonly Dictionary<IPEndPoint, byte[]> _known = [];
    private readonly List<Search> _searches = [];
    private readonly Dictionary<ushort, (Search Search, Node Node, double At)> _asked = [];
    private ushort _last;

    public event Action<byte[], IPEndPoint>? Found;
    public int Reached => _known.Count;

    public void AddDoor(IPEndPoint at)
    {
        if (!_doors.Contains(at)) _doors.Add(at);
        foreach (var search in _searches) search.Nodes.TryAdd(at, new Node(null, at));
    }

    public void Look(byte[] key, bool writes)
    {
        if (_searches.Exists(s => s.Key.AsSpan().SequenceEqual(key) && s.Writes == writes)) return;
        var search = new Search(key, writes);
        foreach (var (at, id) in _known.OrderBy(k => k.Value, Nearer(key)).Take(Closest * 2)) search.Nodes[at] = new Node(id, at);
        if (search.Nodes.Count < Closest)
            foreach (var door in _doors) search.Nodes.TryAdd(door, new Node(null, door));
        _searches.Add(search);
    }

    public void Forget(byte[] key) => _searches.RemoveAll(s => s.Key.AsSpan().SequenceEqual(key));

    public void Update(double now)
    {
        foreach (var (number, (search, node, _)) in _asked.Where(a => now - a.Value.At > Patience).ToArray())
        {
            _asked.Remove(number);
            _known.Remove(node.At);
            node.Failed = true;
            search.Waiting--;
        }
        foreach (var search in _searches.ToArray()) Go(search, now);
    }

    private void Go(Search search, double now)
    {
        var near = search.Nodes.Values.Where(n => !n.Failed).OrderBy(n => n.Id, Nearer(search.Key)).ToList();
        int doors = near.TakeWhile(n => n.Id == null).Count();
        foreach (var node in near.Take(doors + Closest))
        {
            if (search.Waiting >= AtOnce || search.Nodes.Values.Count(n => n.Asked) >= MostAsked) break;
            if (node.Asked) continue;
            node.Asked = true;
            search.Waiting++;
            while (_asked.ContainsKey(++_last)) { }
            _asked[_last] = (search, node, now);
            Ask("get_peers", BitConverter.GetBytes(_last), node.At, new() { ["info_hash"] = search.Key });
        }
        if (search.Waiting > 0 || near.Count == 0 && _doors.Count == 0) return;
        _searches.Remove(search);
        if (!search.Writes) return;
        foreach (var node in near.Where(n => n is { Answered: true, Token: not null }).Take(Closest))
            Ask("announce_peer", [0], node.At, new() { ["info_hash"] = search.Key, ["implied_port"] = 1, ["port"] = 1, ["token"] = node.Token! });
    }

    private void Ask(string what, byte[] number, IPEndPoint to, Dictionary<string, object> values)
    {
        values["id"] = _id;
        send(Bencode.Write(new() { ["t"] = number, ["y"] = "q", ["q"] = what, ["ro"] = 1, ["a"] = values }), to);
    }

    public void Receive(byte[] packet, IPEndPoint from)
    {
        if (Bencode.Read(packet) is not { } answer || answer.GetValueOrDefault("t") is not byte[] { Length: 2 } number) return;
        ushort asked = BitConverter.ToUInt16(number);
        if (!_asked.TryGetValue(asked, out var question) || !question.Node.At.Equals(from)) return;
        _asked.Remove(asked);
        var (search, node, _) = question;
        search.Waiting--;
        if (answer.GetValueOrDefault("r") is not Dictionary<string, object> values || values.GetValueOrDefault("id") is not byte[] { Length: KeyLength } id)
        {
            node.Failed = true;
            return;
        }
        (node.Id, node.Answered, node.Token) = (id, true, values.GetValueOrDefault("token") as byte[]);
        if (_known.Count < MostNodes) _known[from] = id;
        if (values.GetValueOrDefault("nodes") is byte[] nodes)
            for (int i = 0; i + 26 <= nodes.Length; i += 26)
                if (Address(nodes.AsSpan(i + KeyLength, 6)) is { } at) search.Nodes.TryAdd(at, new Node(nodes[i..(i + KeyLength)], at));
        if (values.GetValueOrDefault("values") is not List<object> found) return;
        foreach (byte[] one in found.OfType<byte[]>())
            if (one.Length == 6 && Address(one) is { } at && search.Found.Count < MostFound && search.Found.Add(at)) Found?.Invoke(search.Key, at);
    }

    private IPEndPoint? Address(ReadOnlySpan<byte> bytes)
    {
        var ip = new IPAddress(bytes[..4]);
        int port = bytes[4] << 8 | bytes[5];
        return port == 0 || !everywhere && !IsPublic(ip) ? null : new IPEndPoint(ip, port);
    }

    public static bool IsPublic(IPAddress ip) => ip.GetAddressBytes() is [var a, var b, _, _]
        && a is not (0 or 10 or 127 or >= 224) && (a, b) is not (172, >= 16 and < 32) and not (192, 168) and not (169, 254) and not (100, >= 64 and < 128);

    private static IComparer<byte[]?> Nearer(byte[] key) => Comparer<byte[]?>.Create((x, y) =>
    {
        if (x == null || y == null) return (x == null ? 0 : 1) - (y == null ? 0 : 1);
        for (int i = 0; i < key.Length; i++)
            if ((x[i] ^ key[i]) - (y[i] ^ key[i]) is not 0 and var difference) return difference;
        return 0;
    });
}
