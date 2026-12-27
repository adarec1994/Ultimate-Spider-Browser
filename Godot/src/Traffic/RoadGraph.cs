using Godot;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Traffic;

internal enum LaneKind { Traffic = 0, Pedestrian = 1, Parking = 2 }

internal sealed class Lane
{
    internal const int Capacity = 20;
    public required Vector3[] Nodes { get; init; }
    public required ushort Flags { get; init; }
    public required float Length { get; init; }
    public required int Id { get; init; }
    public Road? Start, End;
    public readonly List<TrafficCar> Cars = [];

    public LaneKind Kind => (Flags & 2) != 0 ? LaneKind.Traffic : (Flags & 1) != 0 ? LaneKind.Parking : LaneKind.Pedestrian;
    public bool NoLeft => (Flags & 0x80) != 0;
    public bool NoRight => (Flags & 0x40) != 0;
    public bool NoStraight => (Flags & 0x100) != 0;
    public bool Slow => (Flags & 0x800) != 0;
    public bool Uneven => (Flags & 0x20) != 0;
    public Vector3 First => Nodes[0];
    public Vector3 Last => Nodes[^1];
    public Vector3 Node(int i) => Nodes[Math.Clamp(i, 0, Nodes.Length - 1)];

    public Lane? Sibling()
    {
        if (End == null) return null;
        var group = End.In.Contains(this) ? End.In : End.Out;
        return group.Find(l => l != this && l.Kind == Kind);
    }

    public bool Blocked(bool spawning, bool ignoreLast = false)
    {
        if (Cars.Count >= 17) return true;
        return !Clear(spawning ? 20f : 10f, spawning, ignoreLast);
    }

    public bool Clear(float distance, bool checkCrossing, bool ignoreLast)
    {
        if (Cars.Count >= 19) return false;
        if (Cars.Count > 0)
        {
            var car = Cars[^1];
            float span = Flat(First - Node(1)), entry = Flat(car.Position - First);
            if (Flat(car.Position - Node(1)) >= span && entry < span) return false;
            if (entry <= distance * distance) return false;
            if (!ignoreLast && car.Index < 1) return false;
        }
        return !checkCrossing || Start?.Crossing.Turning.Count is null or 0;
    }

    internal static float Flat(Vector3 v) => v.X * v.X + v.Z * v.Z;
}

internal sealed class Road
{
    public required int Slot { get; init; }
    public required byte Access { get; init; }
    public required Crossing Crossing { get; init; }
    public required int Far { get; init; }
    public readonly List<Lane> In = [], Out = [], All = [];

    public bool Admits(LaneKind kind) => (Access >> (kind == LaneKind.Traffic ? 2 : 3) & 1) != 0;

    public int Count(LaneKind kind, List<Lane> lanes)
    {
        int n = 0;
        foreach (var lane in lanes) if (lane.Kind == kind) n++;
        return n;
    }

    public Lane? Pick(LaneKind kind, List<Lane> lanes, int index = 0)
    {
        foreach (var lane in lanes) if (lane.Kind == kind && index-- == 0) return lane;
        return null;
    }

    public int Turns(Lane lane)
    {
        int count = Count(lane.Kind, In);
        if (count <= 1) return 4;
        if (Pick(lane.Kind, In) == lane) return 2;
        return Pick(lane.Kind, In, count - 1) == lane ? 1 : 4;
    }

    public Lane? Opposite(LaneKind kind, int place)
    {
        int direct = All.Count - place - 1;
        if (direct >= 0 && direct < All.Count && All[direct].Kind == kind && Out.Contains(All[direct]))
            return All[direct];
        Lane? before = null;
        for (int i = All.Count - 1, passed = 0; i >= 0; --i, ++passed)
        {
            var lane = All[i];
            if (lane.Kind != kind || !Out.Contains(lane)) continue;
            if (passed >= place) return lane;
            before = lane;
        }
        return before;
    }
}

internal sealed class Crossing
{
    public readonly Road?[] Roads = new Road?[4];
    public readonly List<TrafficCar> Turning = [];
    private int _left, _straight;
    private bool _right;

    public bool Reserve(int turn)
    {
        if (_right) return false;
        switch (turn)
        {
            case -1 when _left < 7: _left++; return true;
            case 2 when _straight < 7: _straight++; return true;
            case 1 when _left == 0 && _straight == 0: return _right = true;
            default: return false;
        }
    }

    public void Release(int turn)
    {
        if (turn == -1) _left = Math.Max(0, _left - 1);
        else if (turn == 2) _straight = Math.Max(0, _straight - 1);
        else if (turn == 1) _right = false;
    }
}

internal sealed class RoadGraph
{
    internal const uint ResourceType = 11;
    private const int Version = 7;
    public readonly List<Lane> Lanes = [];
    public readonly Crossing[] Crossings;
    private readonly Dictionary<Vector2I, List<Lane>> _cells = [];
    private const float Cell = 100f;

    public RoadGraph(byte[] data)
    {
        int Int(int at) => BitConverter.ToInt32(data, at);
        if (data.Length < 60 || Int(0) != Version) throw new InvalidDataException("Unknown road graph version.");
        int traffic = Int(8), people = Int(16), parking = Int(24), crossings = Int(44), extra = Int(52);
        if (traffic < 0 || people < 0 || parking < 0 || extra < 0 || crossings is < 0 or > 65536)
            throw new InvalidDataException("Invalid road graph header.");

        var roads = new List<(Road Road, int[] In, int[] Out)>();
        Crossings = new Crossing[crossings];
        int p = checked(60 + 4 * crossings);
        for (int i = 0; i < crossings; ++i)
        {
            var crossing = Crossings[i] = new Crossing();
            p += 24;
            for (int slot = 0; slot < 4; ++slot)
            {
                if (p > data.Length - 32) throw new InvalidDataException("Road graph is truncated.");
                int arriving = Int(p + 4), leaving = Int(p + 12);
                if (arriving is < 0 or > 7 || leaving is < 0 or > 7)
                    throw new InvalidDataException("Invalid road in graph.");
                if (Int(p + 28) != i) throw new InvalidDataException("Road does not belong to its crossing.");
                if (p + 32 + 8 * (arriving + leaving) > data.Length)
                    throw new InvalidDataException("Road graph is truncated.");
                if (arriving + leaving > 0)
                {
                    var road = new Road { Slot = data[p + 20], Access = data[p + 22], Crossing = crossing, Far = Int(p + 24) };
                    var refs = new int[2 * (arriving + leaving)];
                    Buffer.BlockCopy(data, p + 32, refs, 0, refs.Length * 4);
                    crossing.Roads[slot] = road;
                    roads.Add((road, refs[..arriving], refs[arriving..]));
                }
                p += 32 + 8 * (arriving + leaving);
            }
        }
        p += 4 * extra;

        var groups = new Lane[2][];
        groups[0] = ReadLanes(traffic);
        groups[1] = ReadLanes(people);
        ReadLanes(parking);
        if (p != data.Length) throw new InvalidDataException("Unexpected data after the road graph.");

        Lane Resolve(int reference)
        {
            var list = groups[reference < 0 ? 0 : 1];
            int index = Math.Abs(reference) - 1;
            if (index < 0 || index >= list.Length) throw new InvalidDataException("Bad lane reference.");
            return list[index];
        }
        foreach (var (road, arriving, rest) in roads)
        {
            foreach (int reference in arriving)
            {
                var lane = Resolve(reference);
                lane.End = road;
                road.In.Add(lane);
            }
            int leaving = (rest.Length - arriving.Length) / 2;
            foreach (int reference in rest.AsSpan(0, leaving))
            {
                var lane = Resolve(reference);
                lane.Start = road;
                road.Out.Add(lane);
            }
            foreach (int reference in rest.AsSpan(leaving)) road.All.Add(Resolve(reference));
        }

        Lane[] ReadLanes(int count)
        {
            p = checked(p + 4 * count);
            var lanes = new Lane[count];
            for (int i = 0; i < count; ++i)
            {
                if (p > data.Length - 20) throw new InvalidDataException("Road graph is truncated.");
                int nodes = BitConverter.ToUInt16(data, p + 12);
                if (nodes is < 2 or >= 64 || p + 20 + 12 * nodes > data.Length)
                    throw new InvalidDataException("Invalid lane.");
                var points = new Vector3[nodes];
                for (int k = 0; k < nodes; ++k)
                {
                    int at = p + 20 + 12 * k;
                    points[k] = new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4),
                        BitConverter.ToSingle(data, at + 8));
                    if (!points[k].IsFinite()) throw new InvalidDataException("Invalid lane position.");
                }
                lanes[i] = new Lane
                {
                    Id = Lanes.Count, Nodes = points,
                    Length = BitConverter.ToSingle(data, p + 8), Flags = BitConverter.ToUInt16(data, p + 14)
                };
                Lanes.Add(lanes[i]);
                Index(lanes[i]);
                p += 20 + 12 * nodes;
            }
            return lanes;
        }
    }

    private static Vector2I CellAt(float x, float z) => new(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));

    private void Index(Lane lane)
    {
        for (int i = 0; i + 1 < lane.Nodes.Length; ++i)
        {
            Vector3 a = lane.Nodes[i], b = lane.Nodes[i + 1];
            Vector2I lo = CellAt(Math.Min(a.X, b.X), Math.Min(a.Z, b.Z)), hi = CellAt(Math.Max(a.X, b.X), Math.Max(a.Z, b.Z));
            for (int x = lo.X; x <= hi.X; ++x)
                for (int z = lo.Y; z <= hi.Y; ++z)
                {
                    if (!_cells.TryGetValue(new(x, z), out var list)) _cells[new(x, z)] = list = [];
                    if (list.Count == 0 || list[^1] != lane) list.Add(lane);
                }
        }
    }

    public HashSet<Lane> Near(Vector3 point, float radius, LaneKind kind, HashSet<Lane>? reuse = null)
    {
        var found = reuse ?? new HashSet<Lane>();
        found.Clear();
        Vector2I lo = CellAt(point.X - radius, point.Z - radius), hi = CellAt(point.X + radius, point.Z + radius);
        for (int x = lo.X; x <= hi.X; ++x)
            for (int z = lo.Y; z <= hi.Y; ++z)
                if (_cells.TryGetValue(new(x, z), out var list))
                    foreach (var lane in list)
                        if (lane.Kind == kind && lane.End != null) found.Add(lane);
        return found;
    }

    public static Lane? Next(Road arm, Lane lane, int turn, Vector3 position)
    {
        var target = arm.Crossing.Roads[(turn + arm.Slot) & 3];
        if (target == null || target == arm) return null;
        if (lane.Kind == LaneKind.Traffic)
            return target.Out.Count == 0 ? null : target.Opposite(LaneKind.Traffic, arm.All.IndexOf(lane));
        if (turn != 2) return Closest(target.All, position);

        int place = 0, after = 0;
        foreach (var other in arm.All)
        {
            if (other == lane) break;
            if (other.Kind == lane.Kind) place++;
        }
        foreach (var other in target.All) if (other.Kind == lane.Kind) after++;
        return target.Pick(lane.Kind, target.All, Math.Max(0, after - 1 - place));
    }

    internal static Lane? Closest(IEnumerable<Lane> lanes, Vector3 position)
    {
        Lane? best = null;
        float nearest = float.MaxValue;
        foreach (var lane in lanes)
        {
            if (lane.Kind != LaneKind.Pedestrian) continue;
            float distance = Nearest(lane, position, out _).DistanceSquaredTo(position);
            if (distance >= nearest) continue;
            nearest = distance;
            best = lane;
        }
        return best;
    }

    internal static Vector3 Nearest(Lane lane, Vector3 position, out int segment)
    {
        var best = lane.First;
        segment = 0;
        for (int i = 0; i + 1 < lane.Nodes.Length; ++i)
        {
            Vector3 a = lane.Nodes[i], along = lane.Nodes[i + 1] - a;
            float t = Math.Clamp((position - a).Dot(along) / Math.Max(along.LengthSquared(), 1e-6f), 0f, 1f);
            var point = a + along * t;
            if (i > 0 && point.DistanceSquaredTo(position) >= best.DistanceSquaredTo(position)) continue;
            best = point;
            segment = i;
        }
        return best;
    }

    private const float Never = 0f;

    public static int ChooseTurn(Road arm, Lane lane, Random random)
    {
        float Weight(int turn, float bias)
        {
            var target = arm.Crossing.Roads[(turn + arm.Slot) & 3];
            if (target == null || !target.Admits(lane.Kind)) return Never;
            float scale = 1f;
            if (turn != 2 && target.Pick(lane.Kind, target.Out) is { } exit)
            {
                Vector3 heading = lane.Last - lane.First, turned = exit.Last - exit.First;
                if (heading.Dot(turned) < 0.2f && turned.LengthSquared() > 400f) scale = 0.1f;
            }
            return (random.NextSingle() + bias) * scale;
        }

        int allowed = lane.Kind == LaneKind.Pedestrian ? 4 : arm.Turns(lane);
        bool traffic = lane.Kind == LaneKind.Traffic;
        bool left = !traffic || !lane.NoLeft, right = !lane.NoRight;
        float straight = lane.NoStraight ? Never : 2f * Weight(2, 0.2f);
        float a = Never, b = Never;
        if (allowed == 1)
        {
            if (right) b = Weight(1, 0.1f);
            if (Math.Max(straight, b) <= 0f && left) a = Weight(-1, 0.1f);
        }
        else if (allowed == 2)
        {
            if (left) a = Weight(-1, 0.1f);
            if (Math.Max(straight, a) <= 0f && right) b = Weight(1, 0.1f);
        }
        else
        {
            if (left) a = Weight(-1, 0.1f);
            if (right) b = Weight(1, 0.1f);
        }
        float total = straight + a + b;
        if (total <= 0f) return Weight(-1, 0.1f) > 0f ? -1 : 0;
        float roll = random.NextSingle() * total;
        return roll <= straight ? 2 : roll <= straight + a ? -1 : 1;
    }

    public static int TurnTowards(Road arm, Lane lane, Vector3 goal, bool following, Random random)
    {
        float Score(int turn)
        {
            var target = arm.Crossing.Roads[(turn + arm.Slot) & 3];
            if (target == null || !target.Admits(lane.Kind) || target.Pick(lane.Kind, target.Out) is not { } exit) return 0f;
            float score = ((exit.Node(1) - exit.First).Normalized().Dot((goal - exit.First).Normalized()) + 1f) * 0.5f;
            score = Math.Max(score, 0.001f);
            if (following) return score;
            if (exit.Blocked(false)) score *= 0.01f;
            return target.Out.Count > 1 ? score * 1.5f : score;
        }

        int allowed = arm.Turns(lane);
        float left = Score(-1), right = Score(1), straight = Score(2);
        if (following)
        {
            if (allowed == 4 && straight > 0f && arm.Count(lane.Kind, arm.In) > 1) return 2;
            float best = Math.Max(left, Math.Max(right, straight));
            return best <= 0f ? 0 : best == left ? -1 : best == right ? 1 : 2;
        }
        straight *= 2f;
        if (allowed == 1 && Math.Max(straight, right) > 1e-4f) left = 0f;
        else if (allowed == 2 && Math.Max(straight, left) > 1e-4f) right = 0f;
        float total = left + right + straight, roll = random.NextSingle() * total;
        return total <= 0f ? 0 : roll <= straight ? 2 : roll <= straight + left ? -1 : 1;
    }

    public List<Lane>? Route(Lane from, Lane to)
    {
        static bool Same(Lane a, Lane b) => a == b || (a.Start == b.Start && a.End == b.End && a.End != null);
        float Estimate(Lane lane) => Same(lane, to) ? 0f : lane.Last.DistanceSquaredTo(to.Last);

        var cost = new Dictionary<Lane, float> { [from] = 0f };
        var parent = new Dictionary<Lane, Lane>();
        var open = new PriorityQueue<Lane, float>();
        var closed = new HashSet<Lane>();
        open.Enqueue(from, Estimate(from));
        while (open.TryDequeue(out var lane, out _))
        {
            if (Same(lane, to))
            {
                var way = new List<Lane> { lane };
                while (parent.TryGetValue(way[^1], out var before)) way.Add(before);
                return way;
            }
            if (!closed.Add(lane) || lane.End is not { } arm) continue;
            for (int i = 1; i < 4; ++i)
            {
                if (arm.Crossing.Roads[(i + arm.Slot) & 3] is not { } road || road.Pick(LaneKind.Traffic, road.Out) is not { } next) continue;
                float total = cost[lane] + lane.Last.DistanceSquaredTo(next.Last);
                if (closed.Contains(next) || (cost.TryGetValue(next, out float known) && known <= total)) continue;
                cost[next] = total;
                parent[next] = lane;
                open.Enqueue(next, total + Estimate(next));
            }
        }
        return null;
    }

    public static int TurnInto(Lane lane, Lane next)
    {
        if (lane.End is not { } arm || next.Start is not { } road || road.Crossing != arm.Crossing) return 0;
        return ((road.Slot - arm.Slot) & 3) switch { 3 => -1, 2 => 2, _ => 1 };
    }

    public (Lane Lane, Vector3 Point, int Segment)? OnRoad(Vector3 position, Vector3? facing = null)
    {
        (Lane, Vector3, int)? best = null;
        float nearest = float.MaxValue;
        for (float radius = 60f; best == null && radius < 1000f; radius *= 2f)
            foreach (var lane in Near(position, radius, LaneKind.Traffic))
            {
                var point = Nearest(lane, position, out int segment);
                float distance = point.DistanceSquaredTo(position);
                if (facing is { } way && (lane.Node(segment + 1) - lane.Node(segment)).Normalized().Dot(way) < 0f) distance *= 4f;
                if (distance >= nearest) continue;
                nearest = distance;
                best = (lane, point, segment);
            }
        return best;
    }
}
