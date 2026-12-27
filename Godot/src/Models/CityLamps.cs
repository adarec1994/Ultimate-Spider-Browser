using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal readonly record struct Glow(Vector3 Way, Vector3 Tone, Vector3 Base)
{
    internal static readonly Glow None = new(Vector3.Up, Vector3.Zero, Vector3.One);
    internal static readonly Glow Day = new(new Vector3(0.6537f, 2.7837f, 0.9075f), Vector3.One * 0.50196f, Vector3.One);

    internal bool Like(in Glow other) => Way.DistanceSquaredTo(other.Way) < 0.0004f && Tone.DistanceSquaredTo(other.Tone) < 0.00002f && Base.DistanceSquaredTo(other.Base) < 0.00002f;
}

internal sealed record Lamp(uint Name, int Kind, Transform3D Pose, Vector3 Tone, Vector3 Base, float Near, float Far, float Fade, float Inner, float Edge, float Rim, float Sharp)
{
    private const int Round = 0, Cone = 1, Beam = 2;

    internal Lamp Between(float near, float far) => this with { Near = near, Far = far, Fade = far == near ? 1e10f : 1f / (far - near) };

    internal bool Reaches(Vector3 at)
    {
        var way = at - Pose.Origin;
        switch (Kind)
        {
            case Round: return way.LengthSquared() <= Far * Far;
            case Cone: return way.LengthSquared() <= Far * Far && way.Length() * Edge >= way.Dot(Pose.Basis.Y);
            case Beam:
                float along = -way.Dot(Pose.Basis.Y);
                return along >= 0f && along <= Far && way.LengthSquared() - along * along <= Edge * Edge;
            default: return false;
        }
    }

    private float Strength(Vector3 at)
    {
        var way = at - Pose.Origin;
        float along = way.Dot(Pose.Basis.Y);
        return Kind switch
        {
            Round => Falls(way.Length(), -1000f),
            Cone => Falls(way.Length(), along),
            _ => Falls(-along, MathF.Sqrt(MathF.Max(0f, way.LengthSquared() - along * along)))
        };
    }

    private float Falls(float far, float aside)
    {
        if (far <= Near && aside <= Inner) return 1f;
        if (far < 0f || far >= Far || aside >= Edge) return 0f;
        return (1f - Rim * MathF.Max(0f, aside - Inner)) * (1f - Fade * MathF.Max(0f, far - Near));
    }

    internal Glow On(Vector3 at)
    {
        float share = Strength(at);
        var way = Kind == Beam ? Pose.Basis.Y : (Pose.Origin - at).Normalized();
        return new Glow(way * Sharp, Tone * share, Vector3.One * (1f - share) + Base * share);
    }
}

internal sealed class CityLamps
{
    internal static CityLamps? Lit { get; set; }

    internal readonly record struct Set(Lamp[] Lamps, Vector3 Root, WorldIndex.Look? Look);

    private sealed class District(Vector3 from, Vector3 to)
    {
        private static readonly int[] Parts = [4, 16];
        private readonly List<(Lamp Lamp, WorldIndex.Look? Look)>?[][] _cells = [.. Array.ConvertAll(Parts, n => new List<(Lamp, WorldIndex.Look?)>?[n * n])];

        internal bool Holds(Vector3 at, float reach = 0f) =>
            at.X >= from.X - reach && at.Y >= from.Y - reach && at.Z >= from.Z - reach && at.X <= to.X + reach && at.Y <= to.Y + reach && at.Z <= to.Z + reach;

        private static int Slot(float at, float from, float to, int parts)
        {
            float size = to - from;
            return size > 0f ? (int)(Math.Clamp(at - from, 0f, size - 0.5f * size / parts) / size * parts) : 0;
        }

        private (int Level, Vector2I From, Vector2I To) Span(Lamp lamp)
        {
            for (int level = Parts.Length - 1; ; --level)
            {
                int parts = Parts[level];
                var at = lamp.Pose.Origin;
                Vector2I first = new(Slot(at.X - lamp.Far, from.X, to.X, parts), Slot(at.Z - lamp.Far, from.Z, to.Z, parts)),
                    last = new(Slot(at.X + lamp.Far, from.X, to.X, parts), Slot(at.Z + lamp.Far, from.Z, to.Z, parts));
                if (level == 0 || (last.X - first.X + 1) * (last.Y - first.Y + 1) <= 4) return (level, first, last);
            }
        }

        internal void Add(Lamp lamp, WorldIndex.Look? look)
        {
            var (level, first, last) = Span(lamp);
            for (int x = first.X; x <= last.X; ++x)
                for (int z = first.Y; z <= last.Y; ++z)
                    (_cells[level][x + z * Parts[level]] ??= []).Add((lamp, look));
        }

        internal Lamp? Over(Vector3 at, IReadOnlyList<Lamp> carried, Func<WorldIndex.Look?, bool> shown)
        {
            for (int level = 0; level < Parts.Length; ++level)
            {
                int parts = Parts[level], x = Slot(at.X, from.X, to.X, parts), z = Slot(at.Z, from.Z, to.Z, parts);
                for (int i = carried.Count - 1; i >= 0; --i)
                {
                    var lamp = carried[i];
                    if (!lamp.Reaches(at) || !Holds(lamp.Pose.Origin, 3f)) continue;
                    var (own, first, last) = Span(lamp);
                    if (own == level && x >= first.X && x <= last.X && z >= first.Y && z <= last.Y) return lamp;
                }
                if (_cells[level][x + z * parts] is not { } cell) continue;
                for (int i = cell.Count - 1; i >= 0; --i)
                    if (cell[i].Lamp.Reaches(at) && shown(cell[i].Look)) return cell[i].Lamp;
            }
            return null;
        }
    }

    private const uint Tag = 0x7ACE5BAD;
    private const int Struct = 108, Facts = 104, Poses = 0x130;
    private readonly List<(string Name, District Place)> _districts = [];
    private readonly Dictionary<CityWorld.SkyType, Lamp> _suns = [];
    internal int Count { get; private set; }
    internal Func<CityWorld.SkyType> Sky { get; init; } = () => CityWorld.SkyType.Day;
    internal World3D? World { get; init; }
    internal Func<Vector3, bool> Shut { get; init; } = _ => false;
    internal Func<WorldIndex.Look?, bool> Shown { get; init; } = _ => true;
    internal Func<Vector3, bool> Roofed { get; init; } = _ => false;

    internal Vector3 Sunward { get; set; } = Vector3.Up;
    internal float Dark { get; set; }
    private readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = BoxWorld.Solid };

    internal float Veil(Vector3 at)
    {
        if (Dark <= 0f || World is not { } world || Roofed(at)) return 1f;
        const float feet = -0.2f, head = 0.6f;
        float veiled = 0f;
        foreach (float height in (ReadOnlySpan<float>)[feet, head])
        {
            _ray.From = at + Vector3.Up * height;
            _ray.To = _ray.From + Sunward * 450f;
            using var hit = world.DirectSpaceState.IntersectRay(_ray);
            if (hit.Count > 0) veiled += 0.5f;
        }
        return 1f - Dark * veiled;
    }

    internal Vector3? Turned { get; set; }
    internal Vector3? SunOf(CityWorld.SkyType sky) => _suns.TryGetValue(sky, out var sun) ? sun.Pose.Basis.Y : null;

    internal CityLamps(IEnumerable<(string Name, Aabb Area)> districts)
    {
        foreach (var (name, area) in districts.OrderBy(d => d.Name.Length == 2 ? 0 : 1))
        {
            Vector3 a = GameSpace.ToGodot(area.Position), b = GameSpace.ToGodot(area.End);
            _districts.Add((name, new District(a.Min(b), a.Max(b))));
        }
    }

    internal Glow At(Vector3 place)
    {
        if (_suns.TryGetValue(Sky(), out var sun) && !Shut(place)) return Turned is { } way ? sun.On(place) with { Way = way * sun.Sharp } : sun.On(place);
        var carried = LampHolder.In(World);
        foreach (var (_, district) in _districts)
            if (district.Holds(place) && district.Over(place, carried, Shown) is { } lamp) return lamp.On(place);
        return Glow.None;
    }

    internal void Add(string pack, Set set)
    {
        bool room = pack.Length > 2 && pack[2] == '_';
        var (low, high) = (set.Root, set.Root);
        foreach (var lamp in set.Lamps) (low, high) = (low.Min(lamp.Pose.Origin), high.Max(lamp.Pose.Origin));
        var middle = (low + high) * 0.5f;
        float reach = (high - low).Length() * 0.5f;
        Count += set.Lamps.Length;
        foreach (var (name, district) in _districts)
            if (room ? pack.StartsWith(name, StringComparison.OrdinalIgnoreCase) && name.Length > 2 : name.Length == 2 && district.Holds(middle, reach))
                foreach (var lamp in set.Lamps) district.Add(lamp, set.Look);
    }

    internal void Rise(CityWorld.SkyType sky, byte[] data)
    {
        foreach (var lamp in Carried(data)) _suns[sky] = lamp;
    }

    internal static bool Carries(byte[] file) => Members(file, (0, file.Length)).Count > 0;

    internal static Lamp[] Carried(byte[] file, Transform3D? place = null) =>
        Of(file, (0, file.Length), (0, file.Length), Members(file, (0, file.Length)), place ?? Transform3D.Identity).Lamps;

    private static Transform3D? Placed(byte[] data, (int At, int Size) record, (int At, int Size) shared, out uint file)
    {
        const int reference = 6, pose = 208;
        file = 0;
        int thing = record.At + (record.At == shared.At ? 16 : 0), key = shared.At + BitConverter.ToInt32(data, shared.At + 8) + 16;
        if (BitConverter.ToUInt16(data, shared.At + 12) != reference || key < 0 || key + 8 > shared.At + shared.Size || thing + pose + 64 > data.Length || BitConverter.ToInt32(data, key + 4) != 4) return null;
        file = BitConverter.ToUInt32(data, key);
        return Pose(data, thing + pose);
    }

    internal static List<Set> Read(byte[] data, WorldIndex.Look? look, Func<uint, byte[]?> carrier)
    {
        const int boxed = 13, box = 48, string32 = 32;
        var found = new List<Set>();
        int at = 0;
        int Take()
        {
            int value = at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : -1;
            at += 4;
            return value;
        }
        int code = Take();
        if (code == boxed)
        {
            int boxes = Take();
            if (boxes is < 0 or > 100000) return found;
            at = Up(at, 16) + boxes * box;
            code = Take();
        }
        if (code != 0) return found;
        Take();
        int groups = Take();
        for (int group = 0; group < groups && at < data.Length; ++group)
        {
            int count = Take();
            (int At, int Size) first = default;
            List<(uint Name, int Facts, int Bone)> members = [];
            for (int i = 0; i < count; ++i)
            {
                int size = Take();
                at = Up(at, 16);
                if (size <= 0 || at + size > data.Length) return found;
                if (i == 0) members = Members(data, first = (at, size));
                if (members.Count > 0) Keep(Of(data, (at, size), first, members));
                else if (Placed(data, (at, size), first, out uint file) is { } place && carrier(file) is { } carried) Keep((Carried(carried, place), place.Origin));
                at = Up(at + size, 4);
                int names = Take();
                if (names is < 0 or > 100000) return found;
                at = Up(at, 8) + names * string32;
            }
        }
        return found;

        void Keep((Lamp[] Lamps, Vector3 Root) made)
        {
            if (made.Lamps.Length > 0) found.Add(new(made.Lamps, made.Root, look));
        }
    }

    private static int Up(int at, int step) => at + step - 1 & ~(step - 1);

    private static List<(uint Name, int Facts, int Bone)> Members(byte[] data, (int At, int Size) shared)
    {
        var found = new List<(uint, int, int)>();
        int end = Math.Min(shared.At + shared.Size, data.Length);
        for (int at = Up(shared.At + 32, 16); at + Struct + Facts <= end; at += 16)
            if (BitConverter.ToUInt32(data, at) == Tag && Shines(MemoryMarshal.Cast<byte, float>(data.AsSpan(at + Struct, Facts)), BitConverter.ToInt32(data, at + Struct)))
                found.Add((BitConverter.ToUInt32(data, at + 16), at + Struct, BitConverter.ToUInt16(data, at + 66)));
        return found;
    }

    private static bool Shines(ReadOnlySpan<float> facts, int kind)
    {
        if (kind is < 0 or > 2 || facts[4] is not (0f or 1f) || facts[8] is not (0f or 1f) || !(facts[13] > 0f) || !(facts[14] > 0f) || !(facts[19] > 0f && facts[19] < 100f)) return false;
        for (int i = 1; i <= 12; ++i) if (!(facts[i] >= 0f && facts[i] <= 16f)) return false;
        return true;
    }

    private static (Lamp[] Lamps, Vector3 Root) Of(byte[] data, (int At, int Size) record, (int At, int Size) shared, List<(uint Name, int Facts, int Bone)> members, Transform3D? place = null)
    {
        int thing = record.At + (record.At == shared.At ? 16 : 0), end = Math.Min(record.At + record.Size, data.Length);
        if (members.Count == 0 || thing + Poses > end) return ([], default);
        int bones = BitConverter.ToUInt16(data, thing + 0xDC), first = thing + Poses + BitConverter.ToUInt16(data, thing + 0xD4) * 64;
        var root = place ?? Transform3D.Identity;
        for (int at = Up(thing + Poses, 4); place == null && at + 64 <= end; at += 4)
            if (Pose(data, at) is { } pose) root = pose;
        var found = new List<Lamp>();
        foreach (var (name, facts, bone) in members)
        {
            int at = first + bone * 64;
            if (bone >= bones || at + 64 > end || Pose(data, at) is not { } own) continue;
            float F(int word) => BitConverter.ToSingle(data, facts + 4 * word);
            found.Add(new Lamp(name, BitConverter.ToInt32(data, facts), root * own, new(F(1), F(2), F(3)), new(F(5), F(6), F(7)), F(13), F(14), F(15), F(16), F(17), F(18), F(19)));
        }
        return ([.. found], root.Origin);
    }

    private static Transform3D? Pose(byte[] data, int at)
    {
        var m = MemoryMarshal.Cast<byte, float>(data.AsSpan(at, 64));
        if (!(MathF.Abs(m[3]) <= 0.01f && MathF.Abs(m[7]) <= 0.01f && MathF.Abs(m[11]) <= 0.01f && MathF.Abs(m[15] - 1f) <= 0.1f)) return null;
        for (int row = 0; row < 12; row += 4)
            if (!(m[row] * m[row] + m[row + 1] * m[row + 1] + m[row + 2] * m[row + 2] is > 0.81f and < 1.21f)) return null;
        for (int i = 12; i < 15; ++i) if (!(MathF.Abs(m[i]) <= 100000f)) return null;
        return GameSpace.ToGodot(new Transform3D(new(m[0], m[1], m[2]), new(m[4], m[5], m[6]), new(m[8], m[9], m[10]), new(m[12], m[13], m[14])));
    }
}
