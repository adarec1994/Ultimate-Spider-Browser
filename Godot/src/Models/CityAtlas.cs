using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal sealed class CityAtlas(PcmShader shaders)
{
    private const int Width = 1024, MostLayers = 2048;
    private const long MostBytes = 768L << 20;
    internal const int Slots = 16;
    private const int SlotStep = 4096;

    private readonly record struct Shape(Vector2I Size, Image.Format Format);

    private sealed class Sheet(Shape shape)
    {
        public readonly Shape Shape = shape;
        public readonly int Room = (int)Math.Clamp(MostBytes / (shape.Size.X * (long)shape.Size.Y * 16 / 3), 1, MostLayers);
        public readonly List<int> Pictures = [];
    }

    private sealed class Family
    {
        public readonly List<Sheet> Sheets = [];
        public readonly Dictionary<int, float> Codes = [];
        public Godot.Collections.Array<Texture2DArray>? Art;
    }

    internal readonly record struct Look(Shader Program, bool Solid, bool Blended, int Family, bool Glow, bool Beneath);

    internal const int Baked = 6;

    internal sealed record Place(int Row, Look Look);

    private readonly record struct Wear(Look Look, int Layer, int Detail, Vector2 Range);
    private static readonly StringName SetSlot = "sets", SkySlot = "sky", TableSlot = "table", ThingSlot = "things";
    private readonly record struct Picture(Image Pixels, Shape Shape, Color Average);

    private readonly List<Family> _families = [];
    private readonly Dictionary<Texture2D, int> _indices = [];
    private readonly List<Picture> _images = [];
    private readonly Dictionary<Image, int> _layers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, ImageTexture> _waiting = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ImageTexture> _pending = [];
    private readonly List<float> _table = [];
    private readonly Dictionary<Vector3, int> _centers = [];
    private readonly Dictionary<Wear, ShaderMaterial> _worn = [];
    private bool _closed;
    public int Materials => _worn.Count;
    public int Pictures => _families.Sum(f => f.Codes.Count);
    public int Sheets => _families.Sum(f => f.Sheets.Count);

    public ImageTexture? Waiting(string path) => _waiting.GetValueOrDefault(path);

    public void Upload(Texture2D? texture)
    {
        if (texture is ImageTexture picture && _pending.Remove(picture))
            picture.SetImage(_images[_indices[picture]].Pixels);
    }

    public bool Open => !_closed;

    public void Store(string path, ImageTexture texture, Image image, bool defer)
    {
        if (defer)
        {
            _waiting.Add(path, texture);
            _pending.Add(texture);
        }
        if (!_layers.TryGetValue(image, out int layer))
        {
            _layers.Add(image, layer = _images.Count);
            using var small = (Image)image.Duplicate();
            small.Resize(1, 1, Image.Interpolation.Trilinear);
            var shape = new Shape(image.GetSize(), image.GetFormat());
            _images.Add(new Picture((Image)image.Duplicate(), shape, small.GetPixel(0, 0)));
        }
        _indices.Add(texture, layer);
    }

    public Color Average(Texture2D? texture) =>
        texture != null && _indices.TryGetValue(texture, out int index) ? _images[index].Average : Colors.Gray;

    public Place? Make(PcmShader.CityBinding binding)
    {
        if (_closed || binding.Scrolling || binding.Material?.NextPass != null) return null;
        if (binding.Program == null || shaders.Merged(binding.Program) is not { } program) return null;
        Span<int> pictures = stackalloc int[8];
        if (!Four(pictures[..4], binding.Picture, binding.Diffuse) || !Four(pictures[4..], binding.Mask, binding.Windows)) return null;
        int family = 0;
        while (family < _families.Count && !Takes(_families[family], pictures)) ++family;
        if (family == _families.Count) _families.Add(new());
        int row = _table.Count / 4;
        Span<float> codes = stackalloc float[8];
        for (int i = 0; i < pictures.Length; ++i)
            codes[i] = pictures[i] < 0 ? -1f : Lay(_families[family], pictures[i]);
        float pass = binding.Room * 256f + Mathf.Round(binding.Reference * 255f);
        for (int i = 0; i < 4; ++i)
        {
            var tint = binding.Tints?[i] ?? Vector3.One;
            CollectionExtensions.AddRange(_table, [codes[i], codes[4 + i], pass, binding.Opacity, tint.X, tint.Y, tint.Z, binding.Bias]);
        }
        return new Place(row, new(program, binding.Solid, binding.Blended, family, binding.Glow, binding.Beneath));
    }

    private bool Four(Span<int> pictures, Texture2D? now, Texture2D?[]? timed)
    {
        if (now == null)
        {
            pictures.Fill(-1);
            return true;
        }
        if (timed is { Length: not 4 }) return false;
        for (int i = 0; i < 4; ++i)
        {
            if (!_indices.TryGetValue(timed?[i] ?? now, out int picture) ||
                _images[picture].Shape.Format != Image.Format.Rgba8) return false;
            pictures[i] = picture;
        }
        return true;
    }

    private static Sheet? Available(Family family, Shape shape, int more)
    {
        foreach (var sheet in family.Sheets)
            if (sheet.Shape == shape && sheet.Pictures.Count + more <= sheet.Room) return sheet;
        return null;
    }

    private bool Takes(Family family, ReadOnlySpan<int> pictures)
    {
        Span<Shape> missing = stackalloc Shape[8];
        int count = 0;
        int more = (pictures[0] < 0 ? 0 : 4) + (pictures[4] < 0 ? 0 : 4);
        foreach (int picture in pictures)
        {
            if (picture < 0 || family.Codes.ContainsKey(picture)) continue;
            var shape = _images[picture].Shape;
            if (missing[..count].Contains(shape) || Available(family, shape, more) != null) continue;
            if (family.Sheets.Count + count == Slots) return false;
            missing[count++] = shape;
        }
        return true;
    }

    private float Lay(Family family, int picture)
    {
        if (family.Codes.TryGetValue(picture, out float code)) return code;
        var size = _images[picture].Shape;
        var sheet = Available(family, size, 1);
        if (sheet == null) family.Sheets.Add(sheet = new Sheet(size));
        code = family.Sheets.IndexOf(sheet) * SlotStep + sheet.Pictures.Count;
        sheet.Pictures.Add(picture);
        return family.Codes[picture] = code;
    }

    private Texture2DArray Build(Sheet sheet)
    {
        var images = new Godot.Collections.Array<Image>();
        foreach (var picture in sheet.Pictures) images.Add(_images[picture].Pixels);
        var art = new Texture2DArray();
        var error = art.CreateFromImages(images);
        if (error != Error.Ok) GD.PushError($"[NYC] Could not lay out {images.Count} pictures of {sheet.Shape}: {error}.");
        sheet.Pictures.Clear();
        return art;
    }

    public int Center(Vector3 middle)
    {
        if (_centers.TryGetValue(middle, out int at)) return at;
        at = _centers[middle] = _table.Count / 4;
        CollectionExtensions.AddRange(_table, [middle.X, middle.Y, middle.Z, 0f]);
        return at;
    }

    public ShaderMaterial Worn(Look look, int layer, int detail, Vector2 range)
    {
        var (program, solid, blended, family, glow, beneath) = look;
        var wear = new Wear(look, layer, detail, range);
        if (_worn.TryGetValue(wear, out var material)) return material;
        material = new ShaderMaterial { ResourceName = "city", Shader = shaders.Fades(layer) ? shaders.Fading(program) : program, RenderPriority = PcmShader.Order(blended, beneath) };
        if (solid) material.SetMeta("solid", true);
        if (blended) material.SetMeta("blended", true);
        if (glow) material.SetShaderParameter("glow", true);
        material.SetShaderParameter("layer", layer);
        material.SetShaderParameter("detail", detail);
        material.SetShaderParameter("lod_range", range);
        material.SetShaderParameter(SkySlot, shaders.SkyIndex);
        shaders.Light(material);
        if (_closed)
        {
            if (_families[family].Art is { } art) material.SetShaderParameter(SetSlot, art);
            if (_rows != null) material.SetShaderParameter(TableSlot, _rows);
            if (layer == Baked && _shown != null) material.SetShaderParameter(ThingSlot, _shown);
        }
        return _worn[wear] = material;
    }

    private readonly List<float> _things = [];
    private Image? _entries;
    private ImageTexture? _shown, _rows;
    private bool _changed;

    public int AddThing(Vector3 at, float begin, float end)
    {
        CollectionExtensions.AddRange(_things, [at.X, at.Y, at.Z, 1f, begin, end, 0f, 0f]);
        return _things.Count / 8 - 1;
    }

    public void Hide(int thing)
    {
        if (_entries == null)
        {
            if (8 * thing + 3 < _things.Count) _things[8 * thing + 3] = 0f;
            return;
        }
        int at = 2 * thing;
        var entry = _entries.GetPixel(at % Width, at / Width);
        entry.A = 0f;
        _entries.SetPixel(at % Width, at / Width, entry);
        _changed = true;
    }

    public void Refresh()
    {
        if (!_changed) return;
        _changed = false;
        _shown!.Update(_entries);
    }

    private static Image Tabulate(List<float> values)
    {
        int height = (values.Count / 4 + Width - 1) / Width;
        CollectionsMarshal.SetCount(values, Width * height * 4);
        return Image.CreateFromData(Width, height, false, Image.Format.Rgbaf, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values)).ToArray());
    }

    public void Close()
    {
        _closed = true;
        if (_things.Count > 0)
        {
            _shown = ImageTexture.CreateFromImage(_entries = Tabulate(_things));
            foreach (var (wear, material) in _worn) if (wear.Layer == Baked) material.SetShaderParameter(ThingSlot, _shown);
            _things.Clear();
            _things.TrimExcess();
        }
        foreach (var family in _families)
        {
            if (family.Sheets.Count == 0) continue;
            family.Art = [.. family.Sheets.Select(Build)];
            while (family.Art.Count < Slots) family.Art.Add(family.Art[0]);
        }
        foreach (var (wear, material) in _worn)
            if (_families[wear.Look.Family].Art is { } art) material.SetShaderParameter(SetSlot, art);
        foreach (var source in _images) source.Pixels.Dispose();
        _waiting.Clear();
        _pending.Clear();
        _indices.Clear();
        _layers.Clear();
        _images.Clear();
        if (_table.Count == 0) return;
        using var image = Tabulate(_table);
        var table = _rows = ImageTexture.CreateFromImage(image);
        foreach (var material in _worn.Values) material.SetShaderParameter(TableSlot, table);
        _table.Clear();
        _table.TrimExcess();
        _centers.Clear();
    }

    public void ChangeSky(int sky)
    {
        foreach (var material in _worn.Values) material.SetShaderParameter(SkySlot, sky);
    }
}
