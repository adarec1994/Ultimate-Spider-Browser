using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Traffic;

internal readonly record struct CarStyle(int Nose, int Tail, int Paint, bool Police = false)
{
    public static readonly CarStyle PoliceCar = new(0, 1, 0, true);
}

internal sealed class CarModel
{
    internal const string Modular = "VCL_MODCAR", Taxi = "VCL_CHECKERCAB";
    private static readonly uint[] Paints =
    [
        0xFFFFFF, 0x323232, 0x4B7BA8, 0xD23C00, 0x719B56, 0xDCB469, 0x73AF64,
        0xC8FFBE, 0x3250A0, 0x64503C, 0xA00000, 0x9B7D5A, 0x874646
    ];
    private static readonly string[] Noses = ["N1", "N2", "N5"], Tails = ["T1", "T2", "T3"];
    private static readonly string[] SuvNoses = ["N2", "N3", "N5"], SuvTails = ["T2", "T4", "T5"];
    private const uint EntityTag = 0x7ACE5BAD;
    private readonly bool _whole, _made;

    private sealed record Part(string Name, ArrayMesh Mesh, Transform3D Pose);
    private readonly Dictionary<string, Part> _parts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<CarStyle, ArrayMesh> _bodies = [];
    private readonly Dictionary<(string Group, bool), ArrayMesh?> _cracks = [];
    private readonly Dictionary<Material, Material> _livery = [];
    private readonly GameAssets _assets;
    private readonly GameEntry _entry;
    private readonly StandardMaterial3D?[] _stages = new StandardMaterial3D?[4];
    public bool IsModular { get; }
    public ArrayMesh? Lamps { get; }
    public (ArrayMesh Mesh, Transform3D Pose, bool Front)[] Wheels { get; }
    public float WheelBase { get; }
    public float WheelRadius { get; }
    public Aabb Bounds { get; }
    public Transform3D[] Seats { get; }
    public Transform3D[] Doors { get; }
    public Transform3D[] Nooks { get; } = [];
    public bool Tall { get; }
    public bool Armed { get; }
    public bool Takes(int seat) => seat < 2 || seat < 4 && Tall || seat == 4 && Armed;
    public DoorClips? Swings { get; }
    public Transform3D Roof { get; }
    public Transform3D Bonnet { get; }
    public Vector3 FirePlace { get; }
    public float? Embers { get; }
    public bool High { get; }
    public Combat.Handle? Handle { get; }
    public Vector3 PoliceGear { get; }

    public static CarModel? Load(GameAssets assets, PcmReader? pcm, int detail)
    {
        if (pcm == null) return null;
        string name = Path.GetFileNameWithoutExtension(pcm.Entry.Name);
        try
        {
            if (assets.Find(pcm.Entry, 4, pcm.Entry.Hash) is not { } entity)
                throw new InvalidDataException("the part list is missing");
            return new CarModel(assets, pcm, entity.ReadBytes(1 << 20), name, detail);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            GD.PushWarning($"[Traffic] {name}: {e.Message}");
            return null;
        }
    }

    private readonly Dictionary<string, Transform3D> _places = new(StringComparer.OrdinalIgnoreCase);
    public Transform3D? Place(string part) => _places.TryGetValue(part, out var pose) ? pose : null;

    private static bool Runs(byte[] entity, string script)
    {
        uint name = GameAssets.Hash(script);
        for (int at = 0; at <= entity.Length - 8; at += 4)
            if (BitConverter.ToUInt32(entity, at) == name && BitConverter.ToUInt32(entity, at + 4) == 15) return true;
        return false;
    }

    private CarModel(GameAssets assets, PcmReader pcm, byte[] entity, string name, int detail)
    {
        IsModular = name.Equals(Modular, StringComparison.OrdinalIgnoreCase);
        _whole = !IsModular && !name.Equals(Taxi, StringComparison.OrdinalIgnoreCase);
        _assets = assets;
        _entry = pcm.Entry;
        Handle = Combat.Handle.Of(entity);
        var nodes = ReadNodes(assets, _entry, entity);
        foreach (var (key, _, mesh, pose, _) in ReadParts(pcm, nodes, entity, detail))
            if (mesh.GetSurfaceCount() > 0) _parts[key] = new(key, mesh, pose);
        _made = _whole && _parts.ContainsKey("N2") && _parts.ContainsKey("T2");
        Transform3D Find(string key, Vector3 fallback)
        {
            foreach (var node in nodes) if (node.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) return node.Pose;
            return new Transform3D(Basis.Identity, fallback);
        }
        bool Knows(string key) => nodes.Any(n => n.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
        Transform3D pilot = Find("driver_node", new Vector3(-0.45f, -0.32f, 0.16f)), mate = Find("pass_pf_node", Find("passfr_node", new Vector3(0.45f, -0.32f, 0.16f)).Origin);
        Seats = [pilot, mate, Find("pass_pr_node", mate.Origin), Find("pass_dr_node", pilot.Origin), Find("trunk", pilot.Origin)];
        Transform3D near = Find("ai_door_df_node", new Vector3(-1.88f, 0.23f, 0.94f)), far = Find("ai_door_pf_node", new Vector3(1.88f, 0.23f, 0.94f));
        Doors = [near, far, Find("ai_door_pr_node", far.Origin), Find("ai_door_dr_node", near.Origin), Find("ai_trunk_node", near.Origin)];
        Nooks = [.. nodes.Where(n => n.Name.StartsWith("AI_COVER", StringComparison.OrdinalIgnoreCase)).Select(n => n.Pose)];
        (Tall, Armed) = (Knows("pass_pr_node") && Knows("pass_dr_node"), Knows("ai_trunk_node"));
        if (IsModular) Swings = DoorClips.Load(assets, pcm.Entry);
        Roof = Find("roof", new Vector3(0f, 0.89f, 0.9f));
        Bonnet = Find("hood", new Vector3(0f, 0.19f, -1.72f));
        foreach (var node in nodes) _places.TryAdd(node.Name, node.Pose);
        High = Runs(entity, "car_combat_hummer");
        Embers = High ? 0f : Runs(entity, "vcl_modcar") ? 1f : null;
        FirePlace = High ? Bonnet.Origin
            : nodes.FirstOrDefault(n => n.Name.Equals("hood", StringComparison.OrdinalIgnoreCase)) is { Name: not null } hood ? hood.Own.Origin : new Vector3(0f, -0.7f, -2.62f);
        PoliceGear = Find("police_gear", new Vector3(0f, 0.16f, -0.97f)).Origin;
        if (assets.Find(pcm.Entry, 8, GameAssets.Hash("vcl_damage")) is { } list)
        {
            var frames = Encoding.ASCII.GetString(list.ReadPrefix(4096)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < Math.Min(4, frames.Length); ++i)
                if (assets.ResolveTexture(pcm.Entry, frames[i]) is { } cracks)
                    _stages[i] = new StandardMaterial3D
                    {
                        AlbedoTexture = cracks, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Grow = true, GrowAmount = 0.004f
                    };
        }

        Wheels = new[] { "DF", "PF", "DR", "PR" }.Where(_parts.ContainsKey)
            .Select(w => (_parts[w].Mesh, _parts[w].Pose, w[1] == 'F')).ToArray();
        if (Wheels.Length != 4) throw new InvalidDataException("a wheel is missing");
        WheelBase = MathF.Abs(Wheels[0].Pose.Origin.Z - Wheels[2].Pose.Origin.Z);
        WheelRadius = Wheels[0].Mesh.GetAabb().Size.Y * 0.5f;
        Lamps = Merge(_parts.Values.Where(p => p.Name is "BODY" or "TAXI_LIGHTCONES"), Colors.White, true);
        Bounds = Body(default).GetAabb();
    }

    internal static List<(string Name, int Id, ArrayMesh Mesh, Transform3D Pose)> Pieces(GameAssets assets, GameEntry mesh)
    {
        if (assets.Find(mesh, 4, mesh.Hash) is not { } entity) return [];
        try
        {
            var pcm = new PcmReader(mesh, assets, true);
            if (pcm.WorldParts.Count < 2) return [];
            byte[] data = entity.ReadBytes(1 << 20);
            bool car = mesh.Name.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase);
            return [.. ReadParts(pcm, ReadNodes(assets, mesh, data), data, 0).Select(p => (p.Name, p.Id, car ? p.Mesh : new PcmReader(mesh, assets, shown: [p.Look]).ReadMesh(), p.Pose))];
        }
        catch (InvalidDataException) { return []; }
    }

    internal static List<(string Name, int Bone, Transform3D Pose)> Places(GameAssets assets, GameEntry mesh)
    {
        if (assets.Find(mesh, 4, mesh.Hash) is not { } entity) return [];
        try { return [.. ReadNodes(assets, mesh, entity.ReadBytes(1 << 20)).Select(n => (n.Name, n.Id - 1, n.Pose))]; }
        catch (InvalidDataException) { return []; }
    }

    private static IEnumerable<(string Name, int Id, ArrayMesh Mesh, Transform3D Pose, int Look)> ReadParts(PcmReader pcm, List<Node> nodes, byte[] entity, int detail)
    {
        var drawn = nodes.Where(n => n.Drawn).ToArray();
        if (drawn.Length > pcm.WorldParts.Count) drawn = [.. drawn.Where(n => !n.Name.Equals("FAKEROOT", StringComparison.OrdinalIgnoreCase))];
        if (drawn.Length != pcm.WorldParts.Count)
            throw new InvalidDataException($"{drawn.Length} drawn parts but {pcm.WorldParts.Count} meshes");
        int[] looks = Looks(pcm, entity);
        if (looks.Length != drawn.Length || looks.Distinct().Count() != looks.Length) looks = [.. drawn.Select(d => drawn.Count(o => o.Id < d.Id))];
        foreach (var (part, look) in drawn.Zip(looks).OrderBy(p => p.First.Id))
        {
            var batch = new WorldBatch(detail);
            pcm.Emit(batch, pcm.WorldParts[look]);
            if (batch.Finish(part.Name).FirstOrDefault() is not { } mesh) mesh = new ArrayMesh();
            yield return (part.Name, part.Id, mesh, part.Pose, look);
        }
    }

    private static int[] Looks(PcmReader pcm, byte[] entity)
    {
        const int Letters = 28;
        var known = pcm.WorldParts.Select(pcm.MeshHash).ToArray();
        var found = new List<int>();
        for (int at = 0; at <= entity.Length - 4 - Letters; at += 4)
        {
            int look = Array.IndexOf(known, BitConverter.ToUInt32(entity, at));
            if (look < 0) continue;
            var letters = entity.AsSpan(at + 4, Letters);
            int end = letters.IndexOf((byte)0);
            if (GameAssets.Hash(Encoding.ASCII.GetString(end < 0 ? letters : letters[..end])) == known[look]) found.Add(look);
        }
        return [.. found];
    }

    public static List<(ArrayMesh Mesh, Transform3D Pose)> Wreckage(GameAssets assets, PcmReader? pcm, int detail)
    {
        if (pcm == null || assets.Find(pcm.Entry, 4, pcm.Entry.Hash) is not { } entity) return [];
        try
        {
            byte[] data = entity.ReadBytes(1 << 20);
            return ReadParts(pcm, ReadNodes(assets, pcm.Entry, data), data, detail).Select(p => (p.Mesh, p.Pose)).ToList();
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            GD.PushWarning($"[Traffic] Wreckage: {e.Message}");
            return [];
        }
    }

    private static Dictionary<string, string> Hangs(GameAssets assets, GameEntry entry)
    {
        const int Record = 48, Letters = 28;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (assets.Find(entry, 2, entry.Hash) is not { } skeleton) return found;
        var data = skeleton.ReadBytes(1 << 20);
        string Name(int at)
        {
            if (at > data.Length - Record) return "";
            var letters = data.AsSpan(at + 4, Letters);
            int end = letters.IndexOf((byte)0);
            string text = end > 0 ? Encoding.ASCII.GetString(letters[..end]) : "";
            return text != "" && GameAssets.Hash(text) == BitConverter.ToUInt32(data, at) ? text : "";
        }
        int first = 0;
        while (first <= data.Length - Record && Name(first) != "conglom") first += 4;
        first += Record;
        var names = new List<string>();
        while (Name(first + names.Count * Record) is { Length: > 0 } name) names.Add(name);
        for (int i = 0; i < names.Count; ++i)
            if (BitConverter.ToInt32(data, first + i * Record + Record - 4) is var number && number > 0 && number <= names.Count) found[names[i]] = names[number - 1];
        return found;
    }

    private static string? Parent(string name)
    {
        if (name is "DF" or "PF" or "DR" or "PR") return name + "_NODE";
        if (name.EndsWith("_WINDOW_NOTINT")) return name[..^"_WINDOW_NOTINT".Length];
        return name.Length > 3 && (name[0] is 'N' or 'T') && char.IsDigit(name[1]) && name[2] == '_' ? name[..2] : null;
    }

    private readonly record struct Node(string Name, int Id, bool Drawn, Transform3D Own, Transform3D Pose);

    private static List<Node> ReadNodes(GameAssets assets, GameEntry entry, byte[] data)
    {
        var names = assets.Mount.HashNames;
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        var found = new List<(string Name, int Id, bool Drawn)>();
        for (int p = 0x20; p <= data.Length - 72; p += 16)
        {
            if (Word(p) != EntityTag || Word(p + 8) != 0xD0000140 || data[p + 64] != 0xFF) continue;
            string label = names.GetValueOrDefault(Word(p + 16)) ?? Short(Word(p + 16));
            found.Add((label.ToUpperInvariant(), data[p + 66], (Word(p + 4) & 0x300) == 0x300));
        }
        if (found.Count == 0) throw new InvalidDataException("no parts were found");
        int last = found.Max(n => n.Id), table = 0x140 + BitConverter.ToUInt16(data, 0xD4) * 64;
        if (table + (last + 1) * 64 > data.Length) throw new InvalidDataException("the pose table is truncated");
        var parts = found.Select(n =>
        {
            Vector3 Row(int r)
            {
                int at = table + n.Id * 64 + r * 16;
                return new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
            }
            var pose = new Transform3D(Row(0), Row(1), Row(2), Row(3));
            if (!pose.IsFinite() || Math.Abs(pose.Basis.Determinant() - 1f) > 0.05f)
                throw new InvalidDataException($"bad pose for {n.Name}");
            return new Node(n.Name, n.Id, n.Drawn, GameSpace.ToGodot(pose), Transform3D.Identity);
        }).ToList();
        var hangs = Hangs(assets, entry);
        var own = new Dictionary<string, Transform3D>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in parts) own.TryAdd(part.Name, part.Own);
        string? Above(string name) => hangs.Count > 0 ? hangs.GetValueOrDefault(name) : Parent(name);
        Transform3D Whole(Node part)
        {
            var pose = part.Own;
            int left = 8;
            for (var above = Above(part.Name); above != null && left-- > 0; above = Above(above))
                if (own.TryGetValue(above, out var root)) pose = root * pose;
            return pose;
        }
        return [.. parts.Select(p => p with { Pose = Whole(p) })];
    }

    private static string Short(uint hash)
    {
        var text = new StringBuilder();
        foreach (var name in new[] { "DF", "PF", "DR", "PR", "D", "P" }.Concat(Noses).Concat(Tails).Concat(SuvNoses).Concat(SuvTails))
            if (text.Length == 0 && GameAssets.Hash(name) == hash) text.Append(name);
        return text.Length > 0 ? text.ToString() : $"0x{hash:X8}";
    }

    public CarStyle RandomStyle(Random random) =>
        IsModular || _made ? new(random.Next(3), random.Next(3), random.Next(Paints.Length)) : default;

    public CarStyle? Shown(IReadOnlySet<string> hidden, bool marked)
    {
        if (!IsModular && !_made) return null;
        int First(string[] parts) => Math.Max(0, Array.FindIndex(parts, p => !hidden.Contains(p)));
        return new(First(IsModular ? Noses : SuvNoses), First(IsModular ? Tails : SuvTails), 0, IsModular && marked && !hidden.Contains("POLICE_GEAR"));
    }

    private readonly Dictionary<CarStyle, (ArrayMesh? Shell, (ArrayMesh? Mesh, Vector3 Hinge)[] Leaves)> _split = [];

    public (ArrayMesh? Shell, (ArrayMesh? Mesh, Vector3 Hinge)[] Leaves) Split(CarStyle style)
    {
        if (!IsModular) return (null, []);
        if (_split.TryGetValue(style, out var split)) return split;
        string[] doors = [Noses[style.Nose] + "_D", Noses[style.Nose] + "_P"];
        bool Leaf(Part p, string door) => p.Name == door || p.Name == door + "_WINDOW_NOTINT";
        var leaves = doors.Select(door =>
        {
            if (!_parts.TryGetValue(door, out var leaf)) return default;
            var shift = new Transform3D(Basis.Identity, -leaf.Pose.Origin);
            return (Merge(Chosen(style).Where(p => Leaf(p, door)).Select(p => p with { Pose = shift * p.Pose }), Paint(style), false, style.Police), leaf.Pose.Origin);
        }).ToArray();
        return _split[style] = (Merge(Chosen(style).Where(p => !doors.Any(d => Leaf(p, d))), Paint(style), false, style.Police), leaves);
    }

    private IEnumerable<Part> Chosen(CarStyle style)
    {
        if (_whole)
        {
            string front = SuvNoses[style.Nose], back = SuvTails[style.Tail];
            return _parts.Values.Where(p => p.Name is not ("DF" or "PF" or "DR" or "PR") && (!_made || p.Name == "BODY" ||
                p.Name.StartsWith(front, StringComparison.Ordinal) || p.Name.StartsWith(back, StringComparison.Ordinal)));
        }
        string nose = Noses[style.Nose], tail = Tails[style.Tail];
        return _parts.Values.Where(p => p.Name == "BODY" || (style.Police && p.Name == "POLICE_GEAR") ||
            p.Name.StartsWith(nose, StringComparison.Ordinal) || p.Name.StartsWith(tail, StringComparison.Ordinal));
    }

    private static Color Paint(CarStyle style) => Color.Color8((byte)(Paints[style.Paint] >> 16),
        (byte)(Paints[style.Paint] >> 8), (byte)Paints[style.Paint]);

    private readonly Dictionary<string, ArrayMesh> _coated = [];

    public ArrayMesh Body(CarStyle style, IReadOnlyDictionary<string, Color> coats)
    {
        if (coats.Count == 0) return Body(style);
        string key = $"{style} {string.Join(' ', coats.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => $"{c.Key.ToUpperInvariant()} {c.Value.ToHtml()}"))}";
        return _coated.TryGetValue(key, out var mesh) ? mesh : _coated[key] = Merge(Chosen(style), Paint(style), false, style.Police, coats) ?? Body(style);
    }

    public ArrayMesh Body(CarStyle style)
    {
        if (_bodies.TryGetValue(style, out var mesh)) return mesh;
        return _bodies[style] = Merge(Chosen(style), Paint(style), false, style.Police)
            ?? throw new InvalidDataException("the body has no surfaces");
    }

    public Material? Stage(int stage) => _stages[stage];

    public ArrayMesh? Cracks(CarStyle style, bool tail)
    {
        string group = IsModular ? tail ? Tails[style.Tail] : Noses[style.Nose] : tail ? "BODY" : "";
        if (group.Length == 0) return null;
        if (_cracks.TryGetValue((group, tail), out var found)) return found;
        bool Swings(string name) => IsModular && !tail && (name.StartsWith(group + "_D") || name.StartsWith(group + "_P"));
        return _cracks[(group, tail)] = Cracks(_parts.Values.Where(p => p.Name.StartsWith(group, StringComparison.Ordinal) && !Swings(p.Name)));
    }

    public ArrayMesh? Cracks(string part)
    {
        var key = ($"={part.ToUpperInvariant()}", false);
        return _cracks.TryGetValue(key, out var found) ? found : _cracks[key] = _parts.TryGetValue(part, out var piece) ? Cracks([piece]) : null;
    }

    public (ArrayMesh? Mesh, Vector3 Hinge) DoorCracks(CarStyle style, int seat)
    {
        string door = Noses[style.Nose] + (seat == 0 ? "_D" : "_P");
        if (!IsModular || !_parts.TryGetValue(door, out var leaf)) return default;
        if (!_cracks.TryGetValue((door, false), out var mesh))
        {
            var shift = new Transform3D(Basis.Identity, -leaf.Pose.Origin);
            _cracks[(door, false)] = mesh = Cracks(_parts.Values.Where(p => p.Name.StartsWith(door, StringComparison.Ordinal)).Select(p => p with { Pose = shift * p.Pose }));
        }
        return (mesh, leaf.Pose.Origin);
    }

    private static ArrayMesh? Cracks(IEnumerable<Part> parts)
    {
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        foreach (var part in parts)
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); ++i)
            {
                using var arrays = part.Mesh.SurfaceGetArrays(i);
                if (arrays[(int)Mesh.ArrayType.TexUV2].VariantType == Variant.Type.Nil) continue;
                int start = points.Count;
                foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()) points.Add(part.Pose * v);
                foreach (var v in arrays[(int)Mesh.ArrayType.Normal].AsVector3Array()) normals.Add(part.Pose.Basis * v);
                uv.AddRange(arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array());
                foreach (int index in arrays[(int)Mesh.ArrayType.Index].AsInt32Array()) indices.Add(start + index);
            }
        ArrayMesh? mesh = null;
        if (indices.Count > 0)
        {
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
            mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }
        return mesh;
    }

    private Material Livery(Material material, string surface)
    {
        if (!surface.Contains("mission_car") || material is not ShaderMaterial shader) return material;
        if (_livery.TryGetValue(material, out var painted)) return painted;
        string sheet = surface.Contains("mission_car_2") ? "vcl_mission_car_2" : "vcl_mission_car";
        painted = material;
        if (_assets.Find(_entry, 8, GameAssets.Hash(sheet)) is { } list)
        {
            var frames = Encoding.ASCII.GetString(list.ReadPrefix(4096)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (frames.Length > 1 && _assets.ResolveTexture(_entry, frames[1]) is { } texture)
            {
                var copy = _assets.Materials.Clone(shader);
                copy.SetShaderParameter("diffuse", texture);
                painted = copy;
            }
        }
        return _livery[material] = painted;
    }

    private ArrayMesh? Merge(IEnumerable<Part> parts, Color paint, bool lamps, bool police = false, IReadOnlyDictionary<string, Color>? coats = null)
    {
        var tools = new Dictionary<Material, (List<Vector3> Points, List<Vector3> Normals, List<Vector2> Uv, List<Color> Colors, List<int> Indices)>();
        foreach (var part in parts)
        {
            var tint = coats != null && coats.TryGetValue(part.Name, out var coat) ? coat : part.Name == "BODY" || part.Name.Contains("NOTINT") || part.Name == "POLICE_GEAR" ? Colors.White : paint;
            var normals = part.Pose.Basis;
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); ++i)
            {
                string surface = part.Mesh.SurfaceGetName(i).ToLowerInvariant();
                bool glow = surface.Contains("flare") || surface.Contains("cone") || surface.EndsWith("_light1");
                if (glow != lamps || (!police && surface.Contains("mission_car"))) continue;
                var material = part.Mesh.SurfaceGetMaterial(i);
                if (police) material = Livery(material, surface);
                if (!tools.TryGetValue(material, out var dst)) tools[material] = dst = ([], [], [], [], []);
                using var arrays = part.Mesh.SurfaceGetArrays(i);
                int start = dst.Points.Count;
                foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array()) dst.Points.Add(part.Pose * v);
                foreach (var v in arrays[(int)Mesh.ArrayType.Normal].AsVector3Array()) dst.Normals.Add(normals * v);
                dst.Uv.AddRange(arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array());
                foreach (var c in arrays[(int)Mesh.ArrayType.Color].AsColorArray()) dst.Colors.Add(c * tint);
                foreach (int index in arrays[(int)Mesh.ArrayType.Index].AsInt32Array()) dst.Indices.Add(start + index);
            }
        }
        if (tools.Count == 0) return null;
        var mesh = new ArrayMesh();
        foreach (var (material, s) in tools)
        {
            using var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = s.Points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = s.Normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = s.Uv.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = s.Colors.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = s.Indices.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            mesh.SurfaceSetName(mesh.GetSurfaceCount() - 1, material.ResourceName);
        }
        return mesh;
    }
}
