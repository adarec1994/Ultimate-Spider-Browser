using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SpiderBrowser.Models;

internal sealed class WorldIndex
{
    internal const string Arena = "CITY_ARENA";
    internal readonly List<(string Zone, PcmReader Pcm)> Regions = [], Interiors = [];
    internal readonly List<GameEntry> Pictures = [];
    internal readonly Dictionary<string, PcmReader> Shared = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<uint, (PcmReader Pcm, int Part)> Landmarks = [];
    internal sealed record Look(string District, int Variant);
    internal readonly record struct Prop(PcmReader Pcm, int Part, int Kind, bool Visible, Transform3D Mount, Look? Look, int Reach, bool Room);
    internal readonly Dictionary<Prop, List<Transform3D>> Props = [];
    private const string Room = "_INT_";
    private const uint RangeTold = 0x208000;
    private static readonly float[] Sizes = [0f, 0.2f, 0.5f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f, 7f, 10f, 15f, 20f, 40f];

    internal static int ReachFor(float size)
    {
        int reach = 0;
        while (reach < Sizes.Length && size > Sizes[reach]) ++reach;
        return reach;
    }

    private static float Stretch(Transform3D place)
    {
        var scale = place.Basis.Scale.Abs();
        return MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z));
    }

    internal readonly record struct Piece(PcmReader Pcm, int Part, Transform3D Pose, Transform3D Mount, bool Visible, Look? Look, int Member);
    internal readonly Dictionary<uint, List<Piece>> Named = [];
    internal readonly List<(uint Name, Transform3D Pose, Look? Look)> Marks = [];
    internal readonly record struct Zone(string Name, Vector3 Centre, Plane[] Sides, bool Told, Look? Look)
    {
        internal bool Holds(Vector3 at)
        {
            foreach (var side in Sides) if (side.DistanceTo(at - Centre) > 0f) return false;
            return true;
        }
    }
    internal readonly List<Zone> Zones = [];
    internal readonly List<(string Pack, CityLamps.Set Set)> Lamps = [];
    internal readonly record struct DamageSource(int Id, float Health, float Modifier, uint Debris, uint Sound, uint Flags = 0, uint Script = 0, Debris.Burst Burst = default, float Variation = 0f);
    internal readonly Dictionary<(string Model, Transform3D Pose, Look? Look), DamageSource> Damage = [];
    internal GameEntry? LowLods;
    internal readonly List<string> Packs = [];
    private readonly List<Look?> _looks = [];
    private readonly Dictionary<string, Look?> _appearances = [];
    internal Look? LookOf(string pack) => _appearances.GetValueOrDefault(pack);
    private readonly Dictionary<(int, uint), PcmReader> _local = [];
    private readonly Dictionary<uint, PcmReader> _global = [];
    private readonly List<uint> _bindings = [];
    private readonly List<(int Pack, GameEntry Scene)> _blocks = [], _files = [];
    private readonly HashSet<uint> _scripts = [];
    private readonly HashSet<int> _told = [];
    internal IEnumerable<GameEntry> Scenes => _blocks.Select(b => b.Scene);
    internal IEnumerable<string> SceneOwners => _blocks.Select(b => Packs[b.Pack]);
    internal IEnumerable<bool> FirstLooks => _blocks.Select(b => _looks[b.Pack] is not { Variant: > 0 });
    internal readonly int[] Counts = new int[3];

    internal IEnumerable<float> Scan(GameAssets assets, int version, bool everyLook = false)
    {
        var packs = assets.Resources.GroupBy(e => e.Source)
            .ToDictionary(g => Path.GetFileNameWithoutExtension(g.Key).ToUpperInvariant(), g => g);
        var selected = packs.Where(pair => pair.Key == Arena || Regex.IsMatch(pair.Key, @"^[A-Z]{2}(_INT_[A-Z])?$"))
            .OrderBy(pair => pair.Key == Arena ? 0 : 1).ToArray();
        var requests = new List<(string Stem, string Name, Look? Look, GameEntry.PackReader? Load)>();
        long available = 192L << 20;
        foreach (var (stem, _) in selected)
        {
            int[] looks = everyLook ? [.. Enumerable.Range(0, 3).Where(v => v == 0 || packs.ContainsKey($"{stem}_V{v}"))]
                : [version > 0 && packs.ContainsKey($"{stem}_V{version}") ? version : 0];
            foreach (int variant in looks)
            {
                string name = variant == 0 ? stem : $"{stem}_V{variant}";
                var reader = packs[name].First().Reader;
                if (reader != null && reader.Size <= Math.Min(16L << 20, available)) available -= reader.Size;
                else reader = null;
                requests.Add((stem, name, looks.Length > 1 ? new Look(stem, variant) : null, reader));
            }
        }

        int done = 0;
        foreach (var (stem, name, look, models) in requests.InOrder(request => Task.Run(() =>
        {
            request.Load?.Load();
            var models = new Dictionary<GameEntry, PcmReader>();
            foreach (var entry in packs[request.Name])
                if (entry.Type == 21) models.Add(entry, new PcmReader(entry, assets, true) { Indoors = request.Stem.Contains(Room) });
            return (request.Stem, request.Name, request.Look, models);
        })))
        {
            int pack = Packs.Count;
            Packs.Add(name);
            _appearances.TryAdd(name, look);
            _looks.Add(look);
            foreach (var entry in packs[name])
            {
                if (entry.Type == 6) Pictures.Add(entry);
                if (entry.Type == 10) _blocks.Add((pack, entry));
                if (entry.Type == 4) _files.Add((pack, entry));
                if (entry.Type == 40 && stem == Arena) LowLods = entry;
                if (entry.Type == 15 && stem == Arena) _scripts.Add(entry.Hash);
                if (entry.Type == 15) _told.Add(pack);
                if (entry.Type != 21) continue;
                string key = Path.GetFileNameWithoutExtension(entry.Name).ToUpperInvariant();
                var reader = models[entry];
                if (reader.WorldParts.Count == 0) continue;
                if (stem == Arena)
                {
                    Shared[key] = reader;
                    if (key.EndsWith("_LOD"))
                    {
                        foreach (int part in reader.WorldParts)
                            Landmarks[reader.MeshHash(part)] = (reader, part);
                        continue;
                    }
                }
                else if (key == name + "C" || key == name + "R")
                {
                    (stem.Contains(Room) ? Interiors : Regions).Add((name, reader));
                    continue;
                }
                _global.TryAdd(entry.Hash, reader);
                _local[(pack, entry.Hash)] = reader;
                foreach (int part in reader.WorldParts)
                {
                    _bindings.Add((uint)pack);
                    _bindings.Add(entry.Hash);
                    _bindings.Add(reader.MeshHash(part));
                    _bindings.Add((uint)part);
                }
            }
            yield return (float)++done / requests.Count;
        }
        if (Regions.Count == 0 || LowLods == null)
            throw new InvalidDataException("Missing CITY_ARENA low LODs or city districts.");
    }

    internal PcmReader? Model(string pack, string name)
    {
        uint hash = GameAssets.Hash(name);
        return _local.GetValueOrDefault((Packs.IndexOf(pack), hash)) ?? _global.GetValueOrDefault(hash);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Placement(int pack, uint pcm, int offset, int kind, IntPtr transform, IntPtr mount, int entity, int bytes, int soundTable, int record, int member);

    [DllImport("SpiderWorld", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_placements_v6(uint[] bindings, int count, uint[] files, int fileCount, byte[] data, int length, Placement place);

    private static Transform3D ReadPose(ReadOnlySpan<float> m) => GameSpace.ToGodot(new Transform3D(
        new(m[0], m[1], m[2]), new(m[4], m[5], m[6]), new(m[8], m[9], m[10]), new(m[12], m[13], m[14])));

    private readonly Dictionary<uint, uint> _collisionFlags = [];

    internal uint CameraLayer(uint mesh)
    {
        uint flags = _collisionFlags.GetValueOrDefault(mesh);
        return (flags & 0x10) == 0 ? 0 : (flags & 0x100) != 0 ? BoxWorld.SeeThrough : BoxWorld.Camera;
    }

    private void IndexColliders(int pack, byte[] data,
        HashSet<(int Pack, uint Mesh, Transform3D Pose)> hidden)
    {
        const uint entityTag = 0x7ACE5BAD;
        const uint visible = 0x200;
        var meshes = new Dictionary<uint, uint>();
        uint Word(int offset) => BitConverter.ToUInt32(data, offset);
        for (int p = 0; p <= data.Length - 264; p += 16)
        {
            if (Word(p) != entityTag || Word(p + 256) != entityTag) continue;
            uint type = Word(p + 8) >> 24;
            uint template = Word(p + 260);
            if (type == 0x80)
            {
                if (p > data.Length - 364 || Word(p + 356) != 24 || Word(p + 352) != Word(p + 360)) continue;
                meshes[template] = Word(p + 352);
                _collisionFlags[Word(p + 352)] = Word(p + 268);
            }
            else if (type != 0x90) continue;
            if ((Word(p + 4) & visible) != 0 || !meshes.TryGetValue(template, out uint mesh)) continue;
            var pose = ReadPose(MemoryMarshal.Cast<byte, float>(data.AsSpan(p + 192, 64)));
            hidden.Add((pack, mesh, pose));
        }
    }

    private void IndexMarks(int pack, byte[] data)
    {
        const uint entityTag = 0x7ACE5BAD, plain = 0x340;
        for (int p = 0; p <= data.Length - 176; p += 16)
        {
            uint Word(int offset) => BitConverter.ToUInt32(data, p + offset);
            if (Word(0) != entityTag || (Word(8) & 0xFFFFFFF) != plain || (Word(4) & ~0x80u) != 0x200 || Word(16) == 0 || BitConverter.ToSingle(data, p + 172) != 1f) continue;
            var pose = ReadPose(MemoryMarshal.Cast<byte, float>(data.AsSpan(p + 112, 64)));
            if (pose.IsFinite()) Marks.Add((Word(16), pose, _looks[pack]));
        }
    }

    private void IndexZones(int pack, byte[] data, bool told)
    {
        const int boxes = 6, size = 168;
        float Real(int at) => BitConverter.ToSingle(data, at);
        string Name(int at)
        {
            int end = Array.IndexOf<byte>(data, 0, at, 32);
            if (end < at + 2) return "";
            for (int i = at; i < end; ++i) if (!char.IsAsciiLetterOrDigit((char)data[i]) && data[i] != '_') return "";
            return System.Text.Encoding.ASCII.GetString(data, at, end - at);
        }
        for (int p = 0; p <= data.Length - 8 - size; p += 4)
        {
            if (BitConverter.ToInt32(data, p) != boxes) continue;
            int count = BitConverter.ToInt32(data, p + 4);
            if (count is < 1 or > 63 || p + 8 + count * size > data.Length) continue;
            var found = new List<Zone>();
            for (int at = p + 8; found.Count < count && Name(at) is { Length: > 0 } name; at += size)
            {
                var sides = Enumerable.Range(0, 6).Select(i => new Plane(Real(at + 36 + i * 16), Real(at + 40 + i * 16), Real(at + 44 + i * 16), Real(at + 48 + i * 16))).ToArray();
                if (Array.Exists(sides, s => MathF.Abs(s.Normal.LengthSquared() - 1f) > 0.01f)) break;
                found.Add(new Zone(name, new(Real(at + 156), Real(at + 160), Real(at + 164)), sides, told, _looks[pack]));
            }
            if (found.Count < count) continue;
            Zones.AddRange(found);
            p += 4 + count * size;
        }
    }

    internal sealed class Placements(WorldIndex world, byte[][] scenes) : IDisposable
    {
        private readonly Task _work = Task.Run(() => world.Resolve(scenes));
        internal void Complete() => _work.GetAwaiter().GetResult();
        public void Dispose() => _work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
    }

    private void Resolve(byte[][] scenes)
    {
        var hidden = new HashSet<(int Pack, uint Mesh, Transform3D Pose)>();
        var entries = _files.Select(f => (f.Pack, f.Scene.Hash, Data: f.Scene.ReadBytes(1024 * 1024))).ToArray();
        using var stream = new MemoryStream(checked(scenes.Sum(s => s.Length + 8) + entries.Sum(e => e.Data.Length)));
        using var writer = new BinaryWriter(stream);
        var lit = entries.Where(f => CityLamps.Carries(f.Data)).ToLookup(f => f.Hash);
        for (int i = 0; i < _blocks.Count; ++i)
        {
            int pack = _blocks[i].Pack;
            byte[] bytes = scenes[i];
            Lamps.AddRange(CityLamps.Read(bytes, _looks[pack], hash => lit[hash].OrderBy(f => f.Pack == pack ? 0 : 1).FirstOrDefault().Data).Select(set => (Packs[pack], set)));
            IndexColliders(pack, bytes, hidden);
            IndexMarks(pack, bytes);
            IndexZones(pack, bytes, _told.Contains(pack));
            writer.Write(pack);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
        int blocks = checked((int)stream.Length);
        var files = new List<uint>(entries.Length * 4);
        foreach (var (pack, hash, bytes) in entries)
        {
            IndexColliders(pack, bytes, []);
            files.AddRange([(uint)pack, hash, (uint)stream.Length, (uint)bytes.Length]);
            writer.Write(bytes);
        }

        float[] v = new float[16];
        Exception? error = null;
        var data = stream.GetBuffer();
        var composite = new List<(PcmReader Pcm, int Part, Transform3D Pose, Transform3D Mount, bool Visible, Look? Look, bool Room)>();
        int composed = 0;

        void Put(PcmReader pcm, int part, int kind, bool visible, Transform3D mount, Look? look, int reach, bool room, Transform3D pose)
        {
            var key = new Prop(pcm, part, kind, visible, mount, look, reach, room);
            if (!Props.TryGetValue(key, out var instances)) Props[key] = instances = [];
            instances.Add(pose);
        }

        void Compose()
        {
            if (composite.Count == 0) return;
            var pose = composite[0].Pose;
            var middle = pose.Origin;
            foreach (var piece in composite)
                if (piece.Mount == Transform3D.Identity) { middle = pose * piece.Pcm.Ball(piece.Part).Middle; break; }
            float size = 0f;
            foreach (var piece in composite)
            {
                var place = piece.Pose * piece.Mount;
                var (centre, radius) = piece.Pcm.Ball(piece.Part);
                size = MathF.Max(size, radius * Stretch(place) + middle.DistanceTo(place * centre));
            }
            foreach (var p in composite) Put(p.Pcm, p.Part, 1, p.Visible, p.Mount, p.Look, ReachFor(size), p.Room, p.Pose);
            composite.Clear();
        }

        int Record(int pack, uint hash, int part, int kind, IntPtr matrix, IntPtr seat, int entity, int bytes, int soundTable, int record, int member)
        {
            try
            {
                if (!_local.TryGetValue((pack, hash), out var pcm)) pcm = _global[hash];
                if (part == -1) part = pcm.WorldParts[0];
                if (!pcm.WorldParts.Contains(part)) pcm = _global[hash];
                if (!pcm.WorldParts.Contains(part)) throw new InvalidDataException($"Unresolved mesh in {pcm.Entry.Path}");
                Marshal.Copy(matrix, v, 0, 16);
                var pose = ReadPose(v);
                if (!pose.IsFinite()) return 1;
                var mount = Transform3D.Identity;
                if (seat != IntPtr.Zero)
                {
                    Marshal.Copy(seat, v, 0, 16);
                    mount = ReadPose(v);
                    if (mount.IsEqualApprox(Transform3D.Identity)) mount = Transform3D.Identity;
                }
                bool visible = kind != 0 || !hidden.Contains((pack, pcm.MeshHash(part), pose)) && (record == 0 || (BitConverter.ToUInt32(data, record + 4) & 0x200) != 0);
                var look = _looks[pack];
                if (visible && bytes >= 600 && entity > 0 && entity <= stream.Length - bytes)
                {
                    int damage = entity + bytes - 600;
                    uint flags = BitConverter.ToUInt32(data, damage + 504);
                    float hp = BitConverter.ToSingle(data, damage + 508);
                    float mod = BitConverter.ToSingle(data, damage + 468);
                    if ((flags & 0x40000) == 0 && (BitConverter.ToUInt32(data, entity + 8) & 0x4000) == 0 &&
                        BitConverter.ToUInt32(data, damage + 388) == GameAssets.Hash("SHOOT_THRU") &&
                        hp > 0 && mod > 0 && float.IsFinite(hp) && float.IsFinite(mod))
                    {
                        string name = Path.GetFileNameWithoutExtension(pcm.Entry.Name);
                        uint debris = (flags & 0x10000) != 0 ? BitConverter.ToUInt32(data, damage + 216) : 0;
                        var (sound, variation) = (0u, 0f);
                        if (soundTable > 0 && BitConverter.ToUInt32(data, soundTable + 56) == GameAssets.Hash("EXPLODE"))
                        {
                            int choice = BitConverter.ToUInt32(data, soundTable + 84) == 20 ? soundTable + 96 : BitConverter.ToUInt32(data, soundTable + 108) == 20 ? soundTable + 120 : 0;
                            if (choice > 0) (sound, variation) = (BitConverter.ToUInt32(data, choice), BitConverter.ToSingle(data, choice + 12));
                        }
                        uint script = 0;
                        for (int at = entity + bytes; script == 0 && at <= Math.Min(entity + bytes + 160, stream.Length - 4); at += 4)
                            if (_scripts.Contains(BitConverter.ToUInt32(data, at))) script = BitConverter.ToUInt32(data, at);
                        Damage[(name, pose, look)] = new(entity, hp, mod, debris, sound, flags, script, Models.Debris.Burst.Read(data, damage), variation);
                    }
                }
                if (record > 0 && kind != 2 && BitConverter.ToUInt32(data, record + 16) is var named and not 0)
                {
                    if (!Named.TryGetValue(named, out var pieces)) Named[named] = pieces = [];
                    pieces.Add(new Piece(pcm, part, pose, mount, visible, look, member));
                }
                bool room = Packs[pack].Contains(Room);
                Counts[kind]++;
                if (record != composed) Compose();
                composed = record;
                if (kind == 1 && record > 0 && (BitConverter.ToUInt32(data, record + 4) & RangeTold) == 0)
                {
                    composite.Add((pcm, part, pose, mount, visible, look, room));
                    return 1;
                }
                int reach = record <= 0 ? 0 : kind == 0 && (BitConverter.ToUInt32(data, record + 4) & RangeTold) == 0
                    ? ReachFor(pcm.Ball(part).Radius * Stretch(pose)) : data[record + (kind == 2 ? 16 : 8)] & 0xF;
                Put(pcm, part, kind, visible, mount, look, reach, room, pose);
                return 1;
            }
            catch (Exception e) { error = e; return 0; }
        }

        int count = usm_placements_v6(_bindings.ToArray(), _bindings.Count / 4,
            files.ToArray(), files.Count / 4, data, blocks, Record);
        if (error != null) throw error;
        Compose();
        if (count != _blocks.Count) throw new InvalidDataException("Could not read city scene placements.");
    }
}
