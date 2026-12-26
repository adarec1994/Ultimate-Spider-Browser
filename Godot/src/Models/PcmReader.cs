using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal sealed partial class PcmReader
{
    private readonly GameEntry _entry;
    private readonly GameAssets _assets;
    private readonly byte[] _data;
    private readonly Dictionary<int, (int Offset, int Size)> _materials = new();
    private readonly Dictionary<int, Material> _built = new();
    private readonly List<(int At, int Part)> _sections = new();
    private readonly Vector3 _middle;
    private ShaderMaterial? _line;
    public Transform3D[] BindPoses { get; }
    internal const string PartsKey = "_usm_parts";

    private int Int(int at) => BitConverter.ToInt32(_data, at);
    private int Short(int at) => BitConverter.ToUInt16(_data, at);
    private float Float(int at) => BitConverter.ToSingle(_data, at);
    private Vector3 Vec(int at) => new(Float(at), Float(at + 4), Float(at + 8));

    private int Table(int at, int count, int stride, int limit)
    {
        if (at < 0 || count < 0 || count > limit || at + (long)count * stride > _data.Length)
            throw new InvalidDataException($"Invalid PCM table at 0x{at:X}.");
        return at;
    }

    private string Name(int at)
    {
        if (at <= 0 || at > _data.Length - 32) return "";
        int end = Array.IndexOf(_data, (byte)0, at + 4, 28);
        return Encoding.ASCII.GetString(_data, at + 4, end < 0 ? 28 : end - at - 4);
    }

    public PcmReader(GameEntry entry, GameAssets assets, bool world = false, int[]? shown = null)
    {
        _entry = entry;
        _assets = assets;
        _data = entry.ReadBytes(64 * 1024 * 1024);
        if (_data.Length < 16 || !_data.AsSpan().StartsWith("PCM "u8))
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

    public ArrayMesh ReadMesh()
    {
        var mesh = new ArrayMesh { ResourceName = _entry.Name };
        var parts = new List<int>();
        foreach (var (at, part) in _sections)
        {
            AddSection(mesh, at);
            if (mesh.GetSurfaceCount() > parts.Count) parts.Add(part);
        }
        if (mesh.GetSurfaceCount() == 0) throw new InvalidDataException("No drawable PCM surfaces.");
        mesh.SetMeta(PartsKey, parts.ToArray());
        return mesh;
    }

    private void AddSection(ArrayMesh? mesh, int at, WorldBatch? batch = null)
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
        bool grunge = painter.StartsWith("us_grunge"), inked = painter is "us_outline" or "usoutlineinterior";
        int colorAt = shiny ? 56 : grunge ? 28 : 20;
        var second = grunge && batch != null ? new Vector2[count] : null;
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var uv = new Vector2[count];
        var colors = new Color[count];

        bool skinned = stride == 64 && BindPoses.Length > 0;
        int[] bones = skinned ? new int[count * 4] : [];
        float[] weights = skinned ? new float[count * 4] : [];
        int paletteCount = skinned ? Int(at + 8) : 0;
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
                if (second != null) second[i] = new Vector2(Float(p + 20), Float(p + 24));
                if (shiny || inked) normals[i] = GameSpace.ToGodot(Vec(p + (shiny ? 12 : 20))).Normalized();
                if (stride >= 24 && !inked)
                    colors[i] = Color.Color8(_data[color+2], _data[color+1], _data[color], _data[color+3]);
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
        var triangles = new List<int>(elements);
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
            var surfaceMaterial = WorldMaterial(material);
            if (surfaceMaterial.HasMeta("solid")) OpenEdges.LetOut(positions, triangles);
            batch.Append(surfaceMaterial, positions, normals, uv, colors, triangles, second);
            return;
        }
        if (mesh == null) throw new ArgumentNullException(nameof(mesh));
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = triangles.ToArray();
        if (skinned)
        {
            arrays[(int)Mesh.ArrayType.Bones] = bones;
            arrays[(int)Mesh.ArrayType.Weights] = weights;
        }
        int surface = mesh.GetSurfaceCount();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetName(surface, Name(material));
        if (!_built.TryGetValue(material, out var resolved))
            _built[material] = resolved = ReadMaterial(material);
        mesh.SurfaceSetMaterial(surface, resolved);
    }

    private Material WorldMaterial(int key)
    {
        if (!_built.TryGetValue(key, out var material)) _built[key] = material = ReadMaterial(key, true);
        return material;
    }

    internal void Forget()
    {
        foreach (var material in _built.Values) _assets.Materials.Drop(material);
        _built.Clear();
    }

    private Material ReadMaterial(int key, bool world = false)
    {
        string name = Name(key);
        var (at, size) = _materials.GetValueOrDefault(key);
        string shader = size == 0 ? "" : Name(Int(at + 4)).ToLowerInvariant();
        if (world && shader == "usocean2" && size == 272) return OceanMaterial(at, name);
        int texField = size switch
        {
            48 or 60 or 64 or 68 => 28,
            32 or 44 or 80 or 84 or 88 or 272 => 24,
            >= 108 => 96,
            _ => 0
        };
        string diffuse = texField == 0 ? "" : Name(Int(at + texField));
        string model = Path.GetFileNameWithoutExtension(_entry.Name);
        bool timed = size is >= 108 and <= 136 && Int(at + 92) != 0;
        Texture2D? texture = shader is "uscolorvol" or "uslod" ? null : _assets.ResolveTexture(_entry, diffuse, timed)
            ?? _assets.ResolveTexture(_entry, model + "_d")
            ?? _assets.ResolveTexture(_entry, model)
            ?? _assets.ResolveTexture(_entry, name);
        PersonMaterial? person = null;
        if (size >= 80 && (shader.Contains("person") || size == 84))
        {
            var tint = new Vector4(Float(at+40), Float(at+44), Float(at+48), Float(at+52));
            if (!tint.IsFinite() || tint[(int)tint.MinAxisIndex()] < 0 || tint[(int)tint.MaxAxisIndex()] > 8)
                tint = Vector4.One;
            Texture2D? ink = Int(at+60) != 0 || Int(at+64) != 0
                ? _assets.ResolveTexture(_entry, Name(Int(at+32))) : null;
            person = new(ink, tint, Int(at+68) != 0);
        }
        var pass = ReadPass(at, size, shader);
        var result = _assets.Materials.Create(model, name, shader, texture, person, world, pass);
        Vector3[]? tints = null;
        if ((shader == "uslod" && size >= 92) || (world && person == null && size is >= 108 and <= 136))
        {
            tints = new Vector3[4];
            for (int slot = 0; slot < 4; ++slot)
            {
                Vector3 color = Vec(at + 28 + 16 * slot);
                tints[slot] = color.IsFinite() && color[(int)color.MinAxisIndex()] >= 0 &&
                    color[(int)color.MaxAxisIndex()] <= 8 ? color : Vector3.One;
            }
            result.SetShaderParameter("lod_color", tints[_assets.Materials.SkyIndex]);
        }
        string windowName = size == 116 && shader is ("usm_building" or "usbuildingglass")
            ? Name(Int(at + 104)) : "";
        if (_assets.ResolveTexture(_entry, windowName, timed) is { } windows)
        {
            result.SetShaderParameter("window_mask", true);
            result.SetShaderParameter("ink", windows);
        }
        if (world) _assets.Materials.PrepareWeather(result, _assets, _entry, tints, diffuse, windowName, timed);
        if (texture != null && (!world || model.StartsWith("VCL_", StringComparison.OrdinalIgnoreCase)))
        {
            FilmReel.Note(result, "diffuse", _assets.Film(_entry, diffuse));
            if (person?.Ink != null) FilmReel.Note(result, "ink", _assets.Film(_entry, Name(Int(at + 32))));
        }
        int line = shader switch { "us_outline" => 104, "usoutlineinterior" => 36, _ => size };
        if (line + 24 <= size && _data[at + line] != 0) result.NextPass = PcmShader.Outline(Vec(at + line + 4), Float(at + line + 20));
        else if (person != null && Int(at + 72) != 0) result.NextPass = _line ??= PcmShader.InkLine(_middle);
        return result;
    }
}
