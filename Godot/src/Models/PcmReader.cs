using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed partial class PcmReader
{
    private readonly record struct Piece(int Material, Vector3[] Positions, Vector3[] Normals, Vector2[] Uv,
        Color[] Colors, List<int> Triangles, int[] Bones, float[] Weights, Vector2[]? Second);
    private Dictionary<int, Piece>? _decoded;
    private readonly GameEntry _entry;
    private readonly GameAssets _assets;
    private ReadOnlyMemory<byte> _data;
    private readonly Dictionary<int, (int Offset, int Size)> _materials = new();
    private readonly Dictionary<int, PcmShader.CityBinding> _built = new();
    private readonly List<(int At, int Part)> _sections = new();
    private readonly Vector3 _middle;
    private ShaderMaterial? _line;
    public Transform3D[] BindPoses { get; }
    internal const string PartsKey = "_usm_parts";

    private int Int(int at) => BitConverter.ToInt32(_data.Span[at..]);
    private int Short(int at) => BitConverter.ToUInt16(_data.Span[at..]);
    private float Float(int at) => BitConverter.ToSingle(_data.Span[at..]);
    private Vector3 Vec(int at) => new(Float(at), Float(at + 4), Float(at + 8));
    internal (Vector3 Middle, float Radius) Ball(int mesh) => mesh + 52 <= _data.Length ? (GameSpace.ToGodot(Vec(mesh + 32)), Float(mesh + 48)) : default;

    private int Table(int at, int count, int stride, int limit)
    {
        if (at < 0 || count < 0 || count > limit || at + (long)count * stride > _data.Length)
            throw new InvalidDataException($"Invalid PCM table at 0x{at:X}.");
        return at;
    }

    internal static float Reach(byte[] data)
    {
        int Int(int at) => BitConverter.ToInt32(data, at);
        float Float(int at) => BitConverter.ToSingle(data, at);
        var balls = new List<(Vector3 Middle, float Radius)>();
        for (int i = 0, record = Int(12); i < Int(8); ++i, record += 12)
        {
            if (BitConverter.ToUInt16(data, record + 2) is not (512 or 513)) continue;
            int mesh = Int(record + 4);
            if (Int(mesh + 16) > 0) balls.Add((new(Float(mesh + 32), Float(mesh + 36), Float(mesh + 40)), Float(mesh + 48)));
        }
        if (balls.Count == 0) return 0f;
        Vector3 least = Vector3.Inf, most = -Vector3.Inf;
        foreach (var (at, radius) in balls) (least, most) = (least.Min(at - Vector3.One * radius), most.Max(at + Vector3.One * radius));
        var middle = (least + most) * 0.5f;
        float reach = 0f;
        foreach (var (at, radius) in balls) reach = MathF.Max(reach, at.DistanceTo(middle) + radius);
        return reach;
    }

    private string Name(int at)
    {
        if (at <= 0 || at > _data.Length - 32) return "";
        var name = _data.Span.Slice(at + 4, 28);
        int end = name.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? name : name[..end]);
    }

    public PcmReader(GameEntry entry, GameAssets assets, bool world = false, int[]? shown = null, PcmReader? source = null)
    {
        _entry = entry;
        _assets = assets;
        if (source?._entry != entry) source = null;
        _data = source?._data ?? entry.ReadMemory(64 * 1024 * 1024);
        if (_data.Length < 16 || !_data.Span.StartsWith("PCM "u8))
            throw new InvalidDataException("Missing PCM header.");
        int count = Int(8), table = Table(Int(12), count, 12, 65536);
        int[] parts = shown ?? entry.Name.ToLowerInvariant() switch
        {
            "ped_male.pcm" => [0, 2, 3, 4],
            "ped_fem.pcm" => [0, 1, 3, 6],
            _ => [0]
        };
        int mesh = 0, meshIndex = 0;
        for (int i = 0; i < count; ++i)
        {
            int record = table + i * 12;
            int size = Short(record), tag = Short(record + 2), at = Int(record + 4);
            if (tag == 256 && size >= 20)
            {
                Table(at, 1, size, 1);
                _materials[Int(at)] = (at, size);
            }
            if (tag is not (512 or 513)) continue;
            if (world)
            {
                Table(at, 1, 52, 1);
                WorldParts.Add(at);
                continue;
            }
            int part = meshIndex++;
            if (Array.IndexOf(parts, part) < 0) continue;
            Table(at, 1, 24, 1);
            if (mesh == 0) mesh = at;
            else if (Int(at + 16) != Int(mesh + 16)) continue;
            int sections = Int(at+8), records = Table(Int(at+12), sections, 8, 4096);
            for (int j = 0; j < sections; ++j)
                _sections.Add((Table(Int(records + j*8 + 4), 1, 76, 1), part));
        }
        if (world)
        {
            BindPoses = [];
            return;
        }
        if (mesh == 0) throw new InvalidDataException("Missing PCM mesh.");
        if (mesh + 44 <= _data.Length) _middle = GameSpace.ToGodot(Vec(mesh + 32));
        int bones = Int(mesh + 16);
        if (source?.BindPoses.Length == bones)
        {
            _decoded = source._decoded;
            if (source._middle == _middle) _built = source._built;
        }
        int poses = Table(Int(mesh + 20), bones, 64, 1024);
        BindPoses = new Transform3D[bones];
        for (int i = 0; i < bones; i++)
        {
            int at = poses + i * 64;
            var pose = new Transform3D(Vec(at), Vec(at + 16), Vec(at + 32), Vec(at + 48));
            BindPoses[i] = pose.IsFinite() && Math.Abs(pose.Basis.Determinant()) > 1e-8f
                ? pose : Transform3D.Identity;
        }
    }

    internal bool Indoors { get; init; }
    internal bool Rides { get; init; }

    internal static PcmReader? PrepareModel(GameEntry entry, GameAssets assets, int[]? parts, System.Threading.CancellationToken stop)
    {
        try
        {
            var model = new PcmReader(entry, assets, shown: parts) { _decoded = [] };
            foreach (var (at, _) in model._sections)
            {
                if (stop.IsCancellationRequested) return null;
                if (!model._decoded.ContainsKey(at)) model.AddSection(null, at, store: model._decoded);
            }
            return model;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private int _nextMaterial;

    internal bool PrepareMaterial()
    {
        while (_decoded != null && _nextMaterial < _sections.Count)
        {
            int at = _sections[_nextMaterial++].At;
            if (!_decoded.TryGetValue(at, out var part) || _built.ContainsKey(part.Material)) continue;
            _built[part.Material] = ReadMaterial(part.Material);
            return true;
        }
        return false;
    }

    public ArrayMesh ReadMesh()
    {
        var mesh = new ArrayMesh { ResourceName = _entry.Name };
        var parts = new List<int>();
        foreach (var (at, part) in _sections)
        {
            if (_decoded != null && _decoded.TryGetValue(at, out var piece)) AddPiece(mesh, piece);
            else AddSection(mesh, at);
            if (mesh.GetSurfaceCount() > parts.Count) parts.Add(part);
        }
        if (mesh.GetSurfaceCount() == 0) throw new InvalidDataException("No drawable PCM surfaces.");
        mesh.SetMeta(PartsKey, parts.ToArray());
        return mesh;
    }

    private sealed class SectionBuffer
    {
        internal const int Limit = 2048;
        public readonly Vector3[] Positions = new Vector3[Limit], Normals = new Vector3[Limit];
        public readonly Vector2[] Uv = new Vector2[Limit];
        public readonly Color[] Colors = new Color[Limit];
        public readonly List<int> Triangles = [];
    }

    [ThreadStatic] private static SectionBuffer? _section;

    private void AddSection(ArrayMesh? mesh, int at, WorldBatch? batch = null, Dictionary<int, PcmShader.CityBinding>? paints = null, Dictionary<int, Piece>? store = null)
    {
        int material = Int(at);
        int primitive = Int(at + 40), indexCount = Int(at + 44);
        int indices = Table(Int(at + 48), indexCount, 2, 300000);
        int count = Int(at + 56), stride = Int(at + 72);
        if (stride is not (12 or 20 or 24 or 32 or 60 or 64))
            throw new InvalidDataException($"Unknown PCM vertex stride {stride}.");
        int vertices = Table(Int(at + 60), count, stride, 100000);
        bool shiny = stride == 60;
        string painter = stride == 32 && _materials.TryGetValue(material, out var source) ? Name(Int(source.Offset + 4)).ToLowerInvariant() : "";
        bool grunge = painter.StartsWith("us_grunge"), glazed = painter == "usbuildingglass", inked = painter is "us_outline" or "usoutlineinterior";
        int colorAt = shiny ? 56 : grunge ? 28 : 20, secondAt = glazed ? 24 : 20;
        var second = grunge || glazed ? new Vector2[count] : null;
        var buffer = batch != null && paints != null && count <= SectionBuffer.Limit && indexCount <= 8192 ? _section ??= new() : null;
        var positions = buffer?.Positions ?? new Vector3[count];
        var normals = buffer?.Normals ?? new Vector3[count];
        var uv = buffer?.Uv ?? new Vector2[count];
        var colors = buffer?.Colors ?? new Color[count];
        if (buffer != null)
        {
            if (stride != 64 && !shiny && !inked) Array.Clear(normals, 0, count);
            if (stride == 12) Array.Clear(uv, 0, count);
        }

        bool skinned = stride == 64 && BindPoses.Length > 0;
        int[] bones = skinned ? new int[count * 4] : [];
        float[] weights = skinned ? new float[count * 4] : [];
        int paletteCount = skinned ? Int(at + 8) : 0;
        var bytes = _data.Span;
        int palette = paletteCount == 0 ? 0 : Table(Int(at + 12), paletteCount, 2, 1024);
        for (int i = 0; i < count; ++i)
        {
            int p = vertices + i * stride;
            positions[i] = GameSpace.ToGodot(Vec(p));
            if (!positions[i].IsFinite()) throw new InvalidDataException("Invalid PCM position.");
            colors[i] = Colors.White;
            if (stride == 64)
            {
                normals[i] = GameSpace.ToGodot(Vec(p + 12)).Normalized();
                uv[i] = new Vector2(Float(p + 24), Float(p + 28));
            }
            else if (stride >= 20)
            {
                int texture = p + (shiny ? 48 : 12), color = p + colorAt;
                uv[i] = new Vector2(Float(texture), Float(texture + 4));
                if (second != null) second[i] = new Vector2(Float(p + secondAt), Float(p + secondAt + 4));
                if (shiny || inked) normals[i] = GameSpace.ToGodot(Vec(p + (shiny ? 12 : 20))).Normalized();
                if (stride >= 24 && !inked)
                    colors[i] = Color.Color8(bytes[color+2], bytes[color+1], bytes[color], bytes[color+3]);
            }
            if (!skinned) continue;
            float sum = 0;
            for (int k = 0; k < 4; k++)
            {
                int slot = (int)Float(p + 32 + 4*k);
                float w = Float(p + 48 + 4*k);
                if (w <= 0 || !float.IsFinite(w) || slot < 0) continue;
                int bone = slot < paletteCount ? Short(palette + 2*slot) : slot;
                if (bone >= BindPoses.Length) continue;
                bones[i*4 + k] = bone;
                weights[i*4 + k] = w;
                sum += w;
            }
            if (sum > 1e-8f)
                for (int k = 0; k < 4; k++) weights[i*4 + k] /= sum;
            else
                weights[i*4] = 1;
        }

        int elements = indexCount == 0 ? count : indexCount;
        int Index(int i) => indexCount == 0 ? i : Short(indices + 2*i);
        var triangles = buffer?.Triangles ?? new List<int>(elements);
        triangles.Clear();
        for (int i = 0; i + 2 < elements; i += primitive == 4 ? 3 : 1)
        {
            int a = Index(i), b = Index(i+1), c = Index(i+2);
            if (a == b || b == c || a == c || a >= count || b >= count || c >= count) continue;
            bool oddStripTriangle = primitive != 4 && (i & 1) != 0;
            if (!oddStripTriangle) (b, c) = (c, b);
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
            if (stride == 64 || shiny || inked) continue;
            Vector3 normal = (positions[c] - positions[a]).Cross(positions[b] - positions[a]);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }
        if (triangles.Count == 0) return;
        for (int i = 0; i < count; ++i)
            normals[i] = normals[i].IsFinite() && normals[i].LengthSquared() > 1e-10f
                ? normals[i].Normalized() : Vector3.Up;

        if (batch != null)
        {
            var paint = paints == null ? WorldMaterial(material) : paints[material];
            if (paint.Hidden) return;
            var verticesInUse = positions.AsSpan(0, count);
            if (paint.Solid) OpenEdges.LetOut(verticesInUse, triangles);
            var across = second != null ? second.AsSpan() : uv.AsSpan(0, count);
            batch.Append(paint, verticesInUse, normals.AsSpan(0, count), paint.Crossed ? across : uv.AsSpan(0, count), colors.AsSpan(0, count), triangles, grunge ? second : null, paint.Solid);
            if (paint.Over is { } over)
            {
                for (int i = 0; i < count; ++i) colors[i].A = 1f;
                batch.Append(over, verticesInUse, normals.AsSpan(0, count), over.Crossed ? across : uv.AsSpan(0, count), colors.AsSpan(0, count), triangles, placed: true);
            }
            return;
        }
        var piece = new Piece(material, positions, normals, uv, colors, triangles, bones, weights, second);
        if (store != null) store.Add(at, piece);
        else AddPiece(mesh!, piece);
    }

    private void AddPiece(ArrayMesh mesh, in Piece part)
    {
        int material = part.Material;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        void Set(Mesh.ArrayType slot, Variant values)
        {
            using (values) arrays[(int)slot] = values;
        }
        Set(Mesh.ArrayType.Vertex, part.Positions);
        Set(Mesh.ArrayType.Normal, part.Normals);
        Set(Mesh.ArrayType.TexUV, part.Uv);
        if (part.Second != null) Set(Mesh.ArrayType.TexUV2, part.Second);
        Set(Mesh.ArrayType.Color, part.Colors);
        Set(Mesh.ArrayType.Index, CollectionsMarshal.AsSpan(part.Triangles));
        if (part.Bones.Length != 0)
        {
            Set(Mesh.ArrayType.Bones, part.Bones);
            Set(Mesh.ArrayType.Weights, part.Weights);
        }
        int surface = mesh.GetSurfaceCount();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetName(surface, Name(material));
        if (!_built.TryGetValue(material, out var resolved))
            _built[material] = resolved = ReadMaterial(material);
        mesh.SurfaceSetMaterial(surface, _assets.Materials.Resolve(resolved));
    }

    private PcmShader.CityBinding WorldMaterial(int key, bool defer = false)
    {
        if (!_built.TryGetValue(key, out var material)) _built[key] = material = ReadMaterial(key, true, defer);
        return material;
    }

    internal void Preserve()
    {
        if (MemoryMarshal.TryGetArray(_data, out var segment) && segment.Array?.Length != _data.Length)
            _data = _data.ToArray();
    }

    internal void Forget() => _built.Clear();

    private int Edges(int at, int size, string shader)
    {
        int first = shader switch
        {
            "smsimple" or "ussimpletrilinear" or "ussimpleprop" or "usmsimplemorphable" or "smtranslucent" or "ustranslucenttrilinear"
                or "usstreet" or "us_grunge" or "us_grunge_morphable" or "usbuildingsimple" => 104,
            "ussimpleinterior" or "ustranslucentinterior" or "usmsimplemorphableinterior" or "usfloor" => 36,
            _ => size
        };
        return first + 8 > size ? 0 : (Int(at + first) != 0 ? 32 : 0) + (Int(at + first + 4) != 0 ? 64 : 0);
    }

    private string Dirt(int at)
    {
        string picture = Name(Int(at + 112));
        return _assets.Find(_entry, 8, GameAssets.Hash(Path.GetFileNameWithoutExtension(picture))) != null ? "" : picture;
    }

    private string Highlight(int at, string shader) => Name(Int(at + (shader.EndsWith("interior") ? 40 : 108)));

    private (int Kind, Texture2D? Picture)? Extra(int at, string shader)
    {
        if (shader == "usbuildingglass") return (1, null);
        bool dirty = shader is "us_grunge" or "us_grunge_morphable", shiny = shader.Contains("shiny");
        if (!dirty && !shiny || _assets.ResolveTexture(_entry, dirty ? Dirt(at) : Highlight(at, shader)) is not { } picture) return null;
        return (dirty ? 2 : 3, picture);
    }

    private PcmShader.CityBinding? Second(int at, string model, string name, string shader, string diffuse, Texture2D? texture,
        Vector3[]? tints, bool timed, int place, PcmPass pass, bool defer)
    {
        bool dirty = shader is "us_grunge" or "us_grunge_morphable", shiny = shader.Contains("shiny");
        if (!dirty && !shiny && shader != "usbuildingglass") return null;
        string mask = shiny ? Highlight(at, shader) : "";
        if (dirty)
        {
            diffuse = Dirt(at);
            texture = _assets.ResolveTexture(_entry, diffuse, defer: defer);
            timed = false;
        }
        var light = _assets.ResolveTexture(_entry, mask, defer: defer);
        if (texture == null || shiny && light == null) return null;
        var over = _assets.Materials.Describe(model, name + " +", "smtranslucent", texture, null, true,
            new PcmPass(shiny ? 3 : 2, 0, pass.Opacity, Vector2.Zero, 0, pass.CullBack, 1f), defer);
        (over.Beneath, over.Crossed) = (true, dirty);
        _assets.Materials.PrepareWeather(over, _assets, _entry, shiny ? null : tints, diffuse, mask, timed, place + (shiny ? 7 : dirty ? 0 : 2), light);
        if (over.Material is not { } result) return over;
        result.RenderPriority = PcmShader.Order(true, true);
        result.SetShaderParameter("room", (float)over.Room);
        if (over.Tints != null) result.SetShaderParameter("lod_color", over.Tints[_assets.Materials.SkyIndex]);
        if (light != null)
        {
            result.SetShaderParameter("window_mask", true);
            result.SetShaderParameter("ink", light);
        }
        return over;
    }

    private PcmShader.CityBinding ReadMaterial(int key, bool world = false, bool defer = false)
    {
        string name = Name(key);
        var (at, size) = _materials.GetValueOrDefault(key);
        string shader = size == 0 ? "" : Name(Int(at + 4)).ToLowerInvariant();
        if (world && shader == "usocean2" && size == 272) return new() { Name = name, Material = OceanMaterial(at, name) };
        int texField = size switch
        {
            48 or 60 or 64 or 68 => 28,
            32 or 44 or 80 or 84 or 88 or 272 => 24,
            >= 108 => 96,
            _ => 0
        };
        string diffuse = texField == 0 ? "" : Name(Int(at + texField));
        string model = Path.GetFileNameWithoutExtension(_entry.Name);
        var pass = ReadPass(at, size, shader);
        bool character = size >= 80 && (shader.Contains("person") || size == 84);
        int line = shader switch { "us_outline" => 104, "usoutlineinterior" => 36, _ => size };
        bool outline = line + 24 <= size && _data.Span[at + line] != 0;
        defer = defer && !outline && !character && pass.Scroll == Vector2.Zero && pass.Hole == 0 && shader is not ("usocean" or "usocean2" or "uscolorvol" or "usshadowvol")
            && !model.StartsWith("sky_", StringComparison.OrdinalIgnoreCase) && !model.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase);
        bool timed = size is >= 108 and <= 136 && Int(at + 92) != 0;
        Texture2D? texture = shader is "uscolorvol" or "uslod" ? null : _assets.ResolveTexture(_entry, diffuse, timed, defer)
            ?? _assets.ResolveTexture(_entry, model + "_d", defer: defer)
            ?? _assets.ResolveTexture(_entry, model, defer: defer)
            ?? _assets.ResolveTexture(_entry, name, defer: defer);
        PersonMaterial? person = null;
        if (character)
        {
            var tint = new Vector4(Float(at+40), Float(at+44), Float(at+48), Float(at+52));
            if (!tint.IsFinite() || tint[(int)tint.MinAxisIndex()] < 0 || tint[(int)tint.MaxAxisIndex()] > 8)
                tint = Vector4.One;
            Texture2D? ink = Int(at+60) != 0 || Int(at+64) != 0
                ? _assets.ResolveTexture(_entry, Name(Int(at+32))) : null;
            person = new(ink, tint, Int(at+68) != 0, Int(at+64) != 0, Int(at+60) != 0);
        }
        var binding = _assets.Materials.Describe(model, name, shader, texture, person, world, pass, defer);
        bool shiny = shader.Contains("shiny");
        int kind = 0, edges = Edges(at, size, shader);
        if (world)
        {
            kind = shader switch
            {
                "usm_building" or "usbuildingsimple" => 2, "usbuildingglass" => 3, "uslod" => 4, "usfloor" => 1, _ => shader.EndsWith("interior") ? 1 : 0
            };
            if (Indoors || kind == 1) kind += 8;
            if (Rides || model.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase)) kind += 16;
            kind += edges + (shiny ? 128 : 0) + CityGlow.Marks(model, name, pass.Blend);
        }
        Vector3[]? tints = null;
        bool far = shader == "uslod" && size >= 92;
        if (far || person == null && size is >= 108 and <= 136)
        {
            tints = new Vector3[4];
            for (int slot = 0; slot < 4; ++slot)
            {
                Vector3 color = Vec(at + 28 + 16 * slot);
                tints[slot] = color.IsFinite() && color[(int)color.MinAxisIndex()] >= 0 &&
                    color[(int)color.MaxAxisIndex()] <= 8 ? color : Vector3.One;
            }
        }
        string windowName = size == 116 && shader is ("usm_building" or "usbuildingglass")
            ? Name(Int(at + 104)) : "";
        var windows = _assets.ResolveTexture(_entry, windowName, timed, defer);
        if (world)
        {
            _assets.Materials.PrepareWeather(binding, _assets, _entry, tints, diffuse, windowName, timed, kind, windows);
            if (binding.Program != null)
            {
                binding.Crossed = shader == "usbuildingglass";
                binding.Over = Second(at, model, name, shader, diffuse, texture, tints, timed, kind & 24, pass, defer);
            }
        }
        if (binding.Material is not { } result) return binding;
        if (kind != 0) result.SetShaderParameter("room", (float)kind);
        if (binding.Program == null && edges != 0) result.SetShaderParameter("edges", edges);
        if (tints != null)
        {
            if ((world || far) && pass.Hole == 0) result.SetShaderParameter("lod_color", tints[_assets.Materials.SkyIndex]);
            else
            {
                result.SetShaderParameter("timed", true);
                result.SetShaderParameter("hours", tints);
            }
        }
        if (windows != null)
        {
            result.SetShaderParameter("window_mask", true);
            result.SetShaderParameter(world ? "ink" : "other", windows);
        }
        if (!world && Extra(at, shader) is { } extra)
        {
            result.SetShaderParameter("extra", extra.Kind);
            if (extra.Picture != null) result.SetShaderParameter(extra.Kind == 3 ? "ink" : "other", extra.Picture);
        }
        if (texture != null && (!world || model.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase)))
        {
            FilmReel.Note(result, "diffuse", _assets.Film(_entry, diffuse));
            if (person?.Ink != null) FilmReel.Note(result, "ink", _assets.Film(_entry, Name(Int(at + 32))));
        }
        if (outline) result.NextPass = PcmShader.Outline(Vec(at + line + 4), Float(at + line + 20));
        else if (person != null && Int(at + 72) != 0) result.NextPass = _line ??= PcmShader.InkLine(_middle);
        return binding;
    }
}
