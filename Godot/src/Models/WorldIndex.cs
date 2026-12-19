using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SpiderBrowser.Models;

// Packs are grouped by physical source. Select one version of each region
// before resolving placements, otherwise different mission states overlap.
internal sealed class WorldIndex
{
    internal const string Arena = "CITY_ARENA";
    internal readonly List<(string Zone, PcmReader Pcm)> Regions = [], Interiors = [];
    internal readonly Dictionary<string, PcmReader> Shared = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<uint, (PcmReader Pcm, int Part)> Landmarks = [];
    internal readonly Dictionary<(PcmReader Pcm, int Part, int Kind), List<Transform3D>> Props = [];
    internal GameEntry? LowLods;
    internal readonly List<string> Packs = [];
    private readonly Dictionary<(int, uint), PcmReader> _local = [];
    private readonly Dictionary<uint, PcmReader> _global = [];
    private readonly List<uint> _bindings = [];
    private readonly List<(int Pack, GameEntry Scene)> _blocks = [];
    internal readonly int[] Counts = new int[3];

    internal IEnumerable<int> Scan(GameAssets assets, int version)
    {
        var packs = assets.Resources.GroupBy(e => e.Source)
            .ToDictionary(g => Path.GetFileNameWithoutExtension(g.Key).ToUpperInvariant(), g => g);
        foreach (var (stem, entries) in packs.OrderBy(pair => pair.Key == Arena ? 0 : 1))
        {
            if (stem != Arena && !Regex.IsMatch(stem, @"^[A-Z]{2}(_INT_[A-Z])?$")) continue;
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
            yield return pack;
        }
        if (Regions.Count == 0 || LowLods == null)
            throw new InvalidDataException("Missing CITY_ARENA low LODs or city districts.");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Placement(int pack, uint pcm, int offset, int kind, IntPtr transform);

    [DllImport("SpiderWorld", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_placements(uint[] bindings, int count, byte[] data, int length, Placement place);

    internal void Resolve()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (var (pack, entry) in _blocks)
        {
            byte[] bytes = entry.ReadBytes(32 * 1024 * 1024);
            writer.Write(pack);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        float[] v = new float[16];
        Exception? error = null;
        int Record(int pack, uint hash, int part, int kind, IntPtr matrix)
        {
            try
            {
                if (!_local.TryGetValue((pack, hash), out var pcm)) pcm = _global[hash];
                if (part == -1) part = pcm.WorldParts[0];
                if (!pcm.WorldParts.Contains(part)) pcm = _global[hash];
                if (!pcm.WorldParts.Contains(part)) throw new InvalidDataException($"Unresolved mesh in {pcm.Entry.Path}");
                Marshal.Copy(matrix, v, 0, 16);
                Vector3 Row(int i) => new(v[i], v[i+1], v[i+2]);
                // Local PCM vertices are already converted, so change both axes of the placement.
                var pose = GameSpace.ToGodot(new Transform3D(Row(0), Row(4), Row(8), Row(12)));
                if (!pose.IsFinite()) return 1;
                var key = (pcm, part, kind);
                if (!Props.TryGetValue(key, out var instances)) Props[key] = instances = [];
                instances.Add(pose);
                Counts[kind]++;
                return 1;
            }
            catch (Exception e) { error = e; return 0; }
        }

        int count = usm_placements(_bindings.ToArray(), _bindings.Count / 4,
            stream.GetBuffer(), checked((int)stream.Length), Record);
        if (error != null) throw error;
        if (count != _blocks.Count) throw new InvalidDataException("Could not read city scene placements.");
    }
}
