using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Combat;

internal sealed class Course
{
    public PathGraph? Way;
    public PathGraph.Node? Node, From;
}

internal sealed class PathGraph
{
    public sealed record Node(int Index, Vector3 Place, string State, string Call, IReadOnlyDictionary<string, object> Settings)
    {
        public float? Number(string name) => Settings.GetValueOrDefault(name) switch
        {
            float real => real,
            int whole => whole,
            _ => null
        };
    }

    public string Name { get; }
    public IReadOnlyList<Node> Nodes => _nodes;
    private readonly Node[] _nodes;
    private readonly List<int>[] _next;

    private const uint Settings = 0x9A, Follows = 0x1C001ACE;

    public PathGraph(string name, byte[] data, IReadOnlyDictionary<uint, string> names)
    {
        Name = name;
        uint U(int at) => BitConverter.ToUInt32(data, at);
        float F(int at) => BitConverter.ToSingle(data, at);
        int H(int at) => BitConverter.ToUInt16(data, at);
        string N(uint hash) => names.GetValueOrDefault(hash, "");
        if (data.Length < 52 || U(4) != 46) throw new InvalidDataException("not a path");
        int count = (int)U(12), edges = (int)U(32), end = data.Length - 24 * edges;
        if (count is < 1 or > 4096 || edges is < 0 or > 8192 || end < 52) throw new InvalidDataException("not a path");
        _nodes = new Node[count];
        _next = [.. Enumerable.Range(0, count).Select(_ => new List<int>())];
        int at = 52 + 4 * count;
        for (int i = 0; i < count; ++i)
        {
            if (!Starts(at)) throw new InvalidDataException($"node {i} is not where it should be");
            var place = new Vector3(F(at), F(at + 4), F(at + 8));
            bool more = U(at + 20) != 0;
            int body = at + 48 + (2 * (int)U(at + 28) + 3 & ~3), stop = body;
            string state = "", call = "";
            var settings = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (more)
            {
                stop = body + 48;
                while (stop < end && !(i + 1 < count && Starts(stop))) stop += 4;
                state = U(body) == Settings ? N(U(body + 8)) : "";
                int letters = (int)U(body + 36);
                if (letters is > 0 and < 200 && stop - (letters + 4 & ~3) is var text && text > body) call = Encoding.ASCII.GetString(data, text, letters).TrimEnd('\0');
                for (int p = body + 48; p + 12 <= stop; p += 4)
                    if (U(p + 4) <= 4 && N(U(p + 8)) is { Length: > 2 } key && !settings.ContainsKey(key) && U(p + 8) > 0xFFFF)
                        settings[key] = U(p + 4) switch
                        {
                            0 => F(p), 1 => (int)U(p), 2 => N(U(p)), 3 => Text(p + 12), _ => new Vector3(F(p + 12), F(p + 16), F(p + 20))
                        };
            }
            _nodes[i] = new Node(i, place, state, call, settings);
            at = stop;
        }
        for (int e = 0, p = end + 4 * edges; e < edges; ++e, p += 20)
        {
            int to = H(p + 12), from = H(p + 14);
            short way = (short)H(p + 16);
            if (to >= count || from >= count) continue;
            if (way is 0 or -1) _next[from].Add(to);
            if (way is 1 or -1) _next[to].Add(from);
        }

        bool Starts(int p) => p + 48 <= data.Length && U(p + 12) == 0 && U(p + 24) == 0 && U(p + 16) > 0xFFFF && U(p + 28) < 16 && U(p + 36) == U(p + 28) && U(p + 40) == 0 &&
            U(p + 44) == 0xFFFFFFFF && U(p + 20) is 0 or Follows;
        string Text(int p)
        {
            int stop = Array.IndexOf(data, (byte)0, p);
            return stop < p || stop - p > 128 ? "" : Encoding.ASCII.GetString(data, p, stop - p);
        }
    }

    public Node Nearest(Vector3 place) => _nodes.MinBy(n => n.Place.DistanceSquaredTo(place))!;

    public Node? After(Node node, Node? from, Random random)
    {
        var ways = _next[node.Index].Where(n => from == null || n != from.Index).ToArray();
        return ways.Length == 0 ? null : _nodes[ways[random.Next(ways.Length)]];
    }
}
