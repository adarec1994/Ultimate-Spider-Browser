using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SpiderBrowser.Models;

internal sealed class WorldIndex
{
    internal const string Arena = "CITY_ARENA";
    internal readonly List<(string Zone, PcmReader Pcm)> Regions = [], Interiors = [];
    internal readonly Dictionary<string, PcmReader> Shared = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<uint, (PcmReader Pcm, int Part)> Landmarks = [];
    internal readonly Dictionary<(PcmReader Pcm, int Part, int Kind, bool Visible), List<Transform3D>> Props = [];
    internal readonly record struct DamageSource(int Id, float Health, float Modifier, uint Debris, uint Sound);
    internal readonly Dictionary<(string Model, Transform3D Pose), DamageSource> Damage = [];
    internal GameEntry? LowLods;
    internal readonly List<string> Packs = [];
    private readonly Dictionary<(int, uint), PcmReader> _local = [];
    private readonly Dictionary<uint, PcmReader> _global = [];
    private readonly List<uint> _bindings = [];
    private readonly List<(int Pack, GameEntry Scene)> _blocks = [];
    internal readonly int[] Counts = new int[3];

    internal IEnumerable<float> Scan(GameAssets assets, int version)
    {
        var packs = assets.Resources.GroupBy(e => e.Source)
            .ToDictionary(g => Path.GetFileNameWithoutExtension(g.Key).ToUpperInvariant(), g => g);
        var selected = packs.Where(pair => pair.Key == Arena || Regex.IsMatch(pair.Key, @"^[A-Z]{2}(_INT_[A-Z])?$"))
            .OrderBy(pair => pair.Key == Arena ? 0 : 1).ToArray();
        foreach (var (stem, entries) in selected)
        {
            string name = stem;
            if (version > 0 && packs.ContainsKey(stem + "_V" + version)) name += "_V" + version;
            int pack = Packs.Count;
            Packs.Add(name);
            foreach (var entry in name == stem ? entries : packs[name])
            {
                if (entry.Type == 10) _blocks.Add((pack, entry));
                if (entry.Type == 40 && stem == Arena) LowLods = entry;
                if (entry.Type != 21) continue;
                string key = Path.GetFileNameWithoutExtension(entry.Name).ToUpperInvariant();
                var reader = new PcmReader(entry, assets, true);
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
                    (stem.Contains("_INT_") ? Interiors : Regions).Add((name, reader));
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
            yield return (float)Packs.Count / selected.Length;
        }
        if (Regions.Count == 0 || LowLods == null)
            throw new InvalidDataException("Missing CITY_ARENA low LODs or city districts.");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Placement(int pack, uint pcm, int offset, int kind, IntPtr transform, int entity, int bytes, int soundTable);

    [DllImport("SpiderWorld", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_placements_v2(uint[] bindings, int count, byte[] data, int length, Placement place);

    private static Transform3D ReadPose(ReadOnlySpan<float> m) => GameSpace.ToGodot(new Transform3D(
        new(m[0], m[1], m[2]), new(m[4], m[5], m[6]), new(m[8], m[9], m[10]), new(m[12], m[13], m[14])));

    private static void IndexHiddenColliders(int pack, byte[] data,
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
            }
            else if (type != 0x90) continue;
            if ((Word(p + 4) & visible) != 0 || !meshes.TryGetValue(template, out uint mesh)) continue;
            var pose = ReadPose(MemoryMarshal.Cast<byte, float>(data.AsSpan(p + 192, 64)));
            hidden.Add((pack, mesh, pose));
        }
    }

    internal void Resolve()
    {
        var hidden = new HashSet<(int Pack, uint Mesh, Transform3D Pose)>();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var (pack, entry) in _blocks)
        {
            byte[] bytes = entry.ReadBytes(32 * 1024 * 1024);
            IndexHiddenColliders(pack, bytes, hidden);
            writer.Write(pack);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        float[] v = new float[16];
        Exception? error = null;
        var data = stream.GetBuffer();
        int Record(int pack, uint hash, int part, int kind, IntPtr matrix, int entity, int bytes, int soundTable)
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
                bool visible = kind != 0 || !hidden.Contains((pack, pcm.MeshHash(part), pose));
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
                        uint sound = 0;
                        if (soundTable > 0 && BitConverter.ToUInt32(data, soundTable + 56) == GameAssets.Hash("EXPLODE"))
                        {
                            if (BitConverter.ToUInt32(data, soundTable + 84) == 20)
                                sound = BitConverter.ToUInt32(data, soundTable + 96);
                            else if (BitConverter.ToUInt32(data, soundTable + 108) == 20)
                                sound = BitConverter.ToUInt32(data, soundTable + 120);
                        }
                        Damage[(name, pose)] = new(entity, hp, mod, debris, sound);
                    }
                }
                var key = (pcm, part, kind, visible);
                if (!Props.TryGetValue(key, out var instances)) Props[key] = instances = [];
                instances.Add(pose);
                Counts[kind]++;
                return 1;
            }
            catch (Exception e) { error = e; return 0; }
        }

        int count = usm_placements_v2(_bindings.ToArray(), _bindings.Count / 4,
            data, checked((int)stream.Length), Record);
        if (error != null) throw error;
        if (count != _blocks.Count) throw new InvalidDataException("Could not read city scene placements.");
    }
}
