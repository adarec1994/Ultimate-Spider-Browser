using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Traffic;

internal sealed class WalkingMaps
{
    internal const uint ResourceType = 13;
    internal const float Slack = 4f;

    internal sealed class Quad
    {
        public Patch Home = null!;
        public Vector3[] Corners = [];
        public Quad[][] Beside = [];
        public int Up, Across, Along;
        public Vector3 Middle, Low, High;

        private bool Within(int side, Vector3 at)
        {
            Vector3 from = Corners[side], way = Corners[side + 1 & 3] - from, to = at - from;
            return way[Across] * to[Along] - way[Along] * to[Across] >= 0f;
        }

        private bool Within(Vector3 at) => Within(0, at) && Within(1, at) && Within(2, at) && Within(3, at);

        public bool Holds(Vector3 at, float slack) => at[Across] > Low[Across] && at[Across] < High[Across] && at[Along] > Low[Along] && at[Along] < High[Along] &&
            at[Up] > Low[Up] - slack && at[Up] < High[Up] + slack && Within(at);

        public float Away(Vector3 at) => Within(at) ? (at[Up] - Middle[Up]) * (at[Up] - Middle[Up]) : Corners.Min(c => c.DistanceSquaredTo(at));

        public Vector3 Rim(Vector3 at) => Enumerable.Range(0, 4).Select(i => Nearest(at, i)).MinBy(p => p.DistanceSquaredTo(at));

        public Vector3 Nearest(Vector3 at, int side)
        {
            Vector3 from = Corners[side], way = Corners[side + 1 & 3] - from;
            float length = way.LengthSquared();
            return length > 0f ? from + way * Math.Clamp((at - from).Dot(way) / length, 0f, 1f) : from;
        }

        public Vector3? Meets(Vector3 from, Vector3 to)
        {
            Vector3? found = null;
            float nearest = float.MaxValue;
            for (int i = 0; i < 4; ++i)
            {
                Vector3 a = Corners[i], b = Corners[i + 1 & 3];
                float dx = to[Across] - from[Across], dy = to[Along] - from[Along], ex = b[Across] - a[Across], ey = b[Along] - a[Along], cross = dx * ey - dy * ex;
                if (MathF.Abs(cross) < 0.001f) continue;
                float ox = a[Across] - from[Across], oy = a[Along] - from[Along], t = (ox * ey - oy * ex) / cross, s = (ox * dy - oy * dx) / cross;
                if (t is < 0f or > 1f || s is < 0f or > 1f) continue;
                float x = t * dx, y = t * dy, away = 0f;
                var hit = Middle;
                (hit[Across], hit[Along]) = (from[Across] + x + 0.5f * (x < 0f ? -1f : 1f), from[Along] + y + 0.5f * (y < 0f ? -1f : 1f));
                away = (hit[Across] - from[Across]) * (hit[Across] - from[Across]) + (hit[Along] - from[Along]) * (hit[Along] - from[Along]);
                if (away >= nearest) continue;
                (nearest, found) = (away, hit);
            }
            return found is { } place ? Rim(place) : null;
        }

        public Vector3 Gate(Quad next)
        {
            int mine = Math.Max(0, Array.FindIndex(Beside, b => b.Contains(next))), theirs = Math.Max(0, Array.FindIndex(next.Beside, b => b.Contains(this)));
            Vector3[] ends = [Corners[mine], Corners[mine + 1 & 3], next.Corners[theirs], next.Corners[theirs + 1 & 3]];
            var way = (ends[1] - ends[0]).Abs();
            int axis = way.Y > way.X ? way.Z > way.Y ? 2 : 1 : way.Z > way.X ? 2 : 0;
            Array.Sort(ends, (a, b) => a[axis].CompareTo(b[axis]));
            return 0.5f * (ends[1] + ends[2]);
        }

        public float To(Quad other)
        {
            if (other == this) return 0f;
            var way = other.Middle - Middle;
            int big = Math.Abs((int)way[Across]), small = Math.Abs((int)way[Along]);
            if (big < small) (big, small) = (small, big);
            int far = 441 * small + 1007 * big;
            if (big < 16 * small) far -= 40 * big;
            return Math.Max(1f, far + 512 >> 10);
        }
    }

    internal readonly record struct Exit(int District, int Patch, Quad Quad, int Side);

    internal sealed class Patch
    {
        public District Home = null!;
        public int Number;
        public Vector3 Low, High;
        public Quad[] Quads = [];
        public Exit[] Exits = [];

        public Quad? Under(Vector3 at, float slack) => Array.Find(Quads, q => q.Holds(at, slack));

        public float To(Patch other) => other == this ? 0f : MathF.Max(1f, (0.5f * (Low + High)).DistanceTo(0.5f * (other.Low + other.High)));

        public (Vector3 Place, Quad Quad)? Out(Vector3 from, int district, int patch)
        {
            (Vector3, Quad)? best = null;
            float nearest = float.MaxValue;
            foreach (var exit in Exits)
            {
                if (exit.District != district || patch >= 0 && exit.Patch != patch) continue;
                var place = exit.Quad.Nearest(from, exit.Side);
                float away = place.DistanceSquaredTo(from);
                if (away < nearest) (nearest, best) = (away, (place, exit.Quad));
            }
            return best;
        }
    }

    internal sealed class District
    {
        public int Id;
        public string Pack = "";
        public int Look;
        public Patch[] Patches = [];
    }

    private const float Tile = 20f;
    private readonly Dictionary<int, List<District>> _districts = [];
    private readonly Dictionary<(int, int), List<Quad>> _tiles = [];
    private readonly Func<string, int> _look;

    public WalkingMaps(GameAssets assets, Func<string, int> look)
    {
        _look = look;
        foreach (var entry in assets.Resources.Where(e => e.Type == ResourceType))
        {
            string pack = Path.GetFileNameWithoutExtension(entry.Source).ToUpperInvariant();
            if (Read(entry.ReadBytes(1 << 20)) is not { } district) continue;
            int cut = pack.Length > 3 && pack[^3..^1] == "_V" ? pack.Length - 3 : pack.Length;
            (district.Pack, district.Look) = (pack[..cut], cut < pack.Length ? pack[^1] - '0' : 0);
            if (!_districts.TryGetValue(district.Id, out var looks)) _districts[district.Id] = looks = [];
            looks.Add(district);
            foreach (var quad in district.Patches.SelectMany(p => p.Quads))
                for (int x = Tiled(quad.Low.X); x <= Tiled(quad.High.X); ++x)
                    for (int z = Tiled(quad.Low.Z); z <= Tiled(quad.High.Z); ++z)
                    {
                        if (!_tiles.TryGetValue((x, z), out var tile)) _tiles[(x, z)] = tile = [];
                        tile.Add(quad);
                    }
        }
    }

    public int Count => _districts.Values.Sum(l => l.Sum(d => d.Patches.Sum(p => p.Quads.Length)));
    private static int Tiled(float at) => (int)MathF.Floor(at / Tile);

    private static District? Read(byte[] data)
    {
        const int Head = 68, PatchSize = 52, QuadSize = 80, ExitSize = 12;
        int Word(int at) => BitConverter.ToInt32(data, at);
        int Half(int at) => BitConverter.ToUInt16(data, at);
        Vector3 Point(int at) => new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
        if (data.Length < Head) return null;
        int patches = Word(24), quads = Word(52), exits = Word(56), links = Word(60);
        int quadsAt = Head + PatchSize * patches, exitsAt = quadsAt + QuadSize * quads, linksAt = exitsAt + ExitSize * exits;
        if (patches < 0 || quads < 0 || exits < 0 || links < 0 || linksAt + 4L * links > data.Length) return null;
        var all = new Quad[quads];
        for (int i = 0; i < quads; ++i)
        {
            int at = quadsAt + QuadSize * i;
            var corners = new[] { Point(at), Point(at + 12), Point(at + 24), Point(at + 36) };
            var (up, across, along) = data[at + 76] switch { 1 or 2 => (0, 1, 2), 16 or 32 => (2, 0, 1), _ => (1, 0, 2) };
            all[i] = new Quad
            {
                Corners = corners, Up = up, Across = across, Along = along, Middle = 0.25f * (corners[0] + corners[1] + corners[2] + corners[3]),
                Low = corners.Aggregate((a, b) => a.Min(b)), High = corners.Aggregate((a, b) => a.Max(b))
            };
        }
        for (int i = 0; i < quads; ++i)
        {
            int at = quadsAt + QuadSize * i;
            all[i].Beside = [.. Enumerable.Range(0, 4).Select(side =>
                Enumerable.Range(0, data[at + 64 + side]).Select(k => Word(linksAt + Word(at + 48 + 4 * side) + 4 * k)).Where(k => k >= 0 && k < quads).Select(k => all[k]).ToArray())];
        }
        var district = new District { Id = Word(16) };
        district.Patches = [.. Enumerable.Range(0, patches).Select(i =>
        {
            int at = Head + PatchSize * i, first = Word(at + 36) / QuadSize, firstExit = Word(at + 32) / ExitSize;
            var patch = new Patch { Home = district, Number = Half(at + 30), Low = Point(at), High = Point(at + 12), Quads = all[first..(first + Half(at + 42))] };
            foreach (var quad in patch.Quads) quad.Home = patch;
            patch.Exits = [.. Enumerable.Range(firstExit, Half(at + 40)).Select(k => exitsAt + ExitSize * k).Where(e => (data[e + 8] & 2) == 0 && Half(e + 4) < patch.Quads.Length)
                .Select(e => new Exit(Half(e), Half(e + 2), patch.Quads[Half(e + 4)], Half(e + 6) & 3))];
            return patch;
        })];
        return district;
    }

    private bool Shown(District district) => district.Look == _look(district.Pack) || _districts[district.Id].Count == 1;
    private District? Named(int id) => _districts.TryGetValue(id, out var looks) ? looks.Find(Shown) ?? looks[0] : null;

    public Quad? Under(Vector3 at, float slack)
    {
        if (!_tiles.TryGetValue((Tiled(at.X), Tiled(at.Z)), out var tile)) return null;
        foreach (var quad in tile) if (quad.Holds(at, slack) && Shown(quad.Home.Home)) return quad;
        return null;
    }

    private Quad? Near(Vector3 at)
    {
        const int Rings = 3;
        Quad? best = null;
        float nearest = float.MaxValue;
        for (int x = -Rings; x <= Rings; ++x)
            for (int z = -Rings; z <= Rings; ++z)
                if (_tiles.TryGetValue((Tiled(at.X) + x, Tiled(at.Z) + z), out var tile))
                    foreach (var quad in tile)
                        if (quad.Away(at) is var away && away < nearest && Shown(quad.Home.Home)) (nearest, best) = (away, quad);
        return best;
    }

    public Vector3[]? Route(Vector3 from, Vector3 to)
    {
        if (Under(to, Slack) is not { } last || (Under(from, Slack) ?? Near(from)) is not { } first) return null;
        var goal = last.Home;
        var districts = Search(first.Home.Home, d => d == goal.Home, d => d.Patches.SelectMany(p => p.Exits).Select(e => Named(e.District)).OfType<District>().Where(n => n != d).Distinct(),
            (_, _) => 1f, d => d == goal.Home ? 0f : 1f);
        if (districts == null) return null;
        var route = new List<Vector3>();
        var at = from;
        for (int i = 0; i < districts.Count; ++i)
        {
            var home = districts[i];
            var next = i + 1 < districts.Count ? districts[i + 1] : null;
            if ((Array.Find(home.Patches, p => p.Under(at, Slack) != null) ?? home.Patches.MinBy(p => p.Quads.Min(q => (float?)q.Away(at)) ?? float.MaxValue)) is not { } start) return null;
            int into = next == goal.Home ? goal.Number : -1;
            var patches = next == null ? Search(start, p => p == goal, Neighbours, (a, b) => a.To(b), p => p.To(goal))
                : Search(start, p => p.Exits.Any(e => e.District == next.Id), Neighbours, (_, _) => 1f, p => p.Exits.Any(e => e.District == next.Id) ? 0f : 1f);
            if (patches == null) return null;
            for (int k = 0; k < patches.Count; ++k)
            {
                var patch = patches[k];
                var cell = patch.Under(at, Slack) ?? patch.Quads.MinBy(q => q.Away(at));
                (Vector3 Place, Quad Quad)? exit = k + 1 < patches.Count ? patch.Out(at, home.Id, patches[k + 1].Number)
                    : next != null ? patch.Out(at, next.Id, into) ?? patch.Out(at, next.Id, -1) : patch.Under(to, Slack) is { } there ? (to, there) : null;
                if (cell == null || exit is not var (place, end)) return null;
                if (Search(cell, q => q == end, q => q.Beside.SelectMany(b => b), (a, b) => a.To(b), q => q.To(end)) is not { } cells) return null;
                Pull(route, ref at, cells, place);
            }
        }
        return [.. route];
    }

    public bool Straight(Vector3 from, Vector3 to)
    {
        const float Step = 0.5f;
        int steps = (int)MathF.Ceiling(from.DistanceTo(to) / Step);
        for (int i = 0; i <= steps; ++i) if (Under(from.Lerp(to, i / (float)Math.Max(1, steps)), Slack) == null) return false;
        return true;
    }

    private static IEnumerable<Patch> Neighbours(Patch patch) => patch.Exits.Where(e => e.District == patch.Home.Id)
        .Select(e => Array.Find(patch.Home.Patches, p => p.Number == e.Patch)).OfType<Patch>();

    private static void Pull(List<Vector3> route, ref Vector3 at, List<Quad> cells, Vector3 end)
    {
        Vector3 Beyond(int i) => i + 1 < cells.Count ? cells[i].Gate(cells[i + 1]) : end;
        for (int i = 0; i < cells.Count; ++i)
        {
            int first = i;
            while (i + 1 < cells.Count && Straight(cells, first, i + 1, at, Beyond(i + 1))) ++i;
            route.Add(at = Beyond(i));
        }
    }

    private static bool Straight(List<Quad> cells, int first, int last, Vector3 from, Vector3 to)
    {
        for (int i = first + 1; i <= last; ++i)
        {
            Quad before = cells[i - 1], quad = cells[i];
            if (quad.Holds(from, Slack) || quad.Meets(from, to) is not { } hit) return false;
            var gap = before.Rim(hit) - quad.Rim(hit);
            if (gap.X * gap.X + gap.Z * gap.Z > 0.001f || MathF.Abs(gap.Y) > Slack) return false;
        }
        return true;
    }

    private static List<T>? Search<T>(T start, Func<T, bool> there, Func<T, IEnumerable<T>> next, Func<T, T, float> cost, Func<T, float> left) where T : class
    {
        var open = new PriorityQueue<T, float>();
        var known = new Dictionary<T, (T? From, float Cost)> { [start] = (null, 0f) };
        open.Enqueue(start, 0f);
        while (open.TryDequeue(out var at, out _))
        {
            if (there(at))
            {
                var way = new List<T>();
                for (T? step = at; step != null; step = known[step].From) way.Add(step);
                way.Reverse();
                return way;
            }
            foreach (var other in next(at))
            {
                float sum = known[at].Cost + cost(at, other);
                if (known.TryGetValue(other, out var before) && before.Cost <= sum) continue;
                known[other] = (at, sum);
                open.Enqueue(other, sum + left(other));
            }
        }
        return null;
    }
}
