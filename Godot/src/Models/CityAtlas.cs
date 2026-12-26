using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal sealed class CityAtlas(PcmShader shaders)
{
    private const int Width = 1024, MostLayers = 2048;
    private const long MostBytes = 768L << 20;
    internal const int Slots = 16;
    private const int SlotStep = 4096;

    private sealed class Sheet(Vector2I size)
    {
        public readonly Vector2I Size = size;
        public readonly int Room = (int)Math.Clamp(MostBytes / (size.X * (long)size.Y * 16 / 3), 1, MostLayers);
        public readonly List<Texture2D> Pictures = [];
    }

    private sealed class Family
    {
        public readonly List<Sheet> Sheets = [];
        public readonly Dictionary<string, float> Codes = [];
        public Godot.Collections.Array<Texture2DArray>? Art;
    }

    internal readonly record struct Look(Shader Program, bool Solid, bool Blended, int Family);

    internal const int Baked = 6;

    internal sealed record Place(int Row, Look Look);

    private readonly record struct Wear(Look Look, int Layer, int Detail, Vector2 Range);
    private static readonly StringName SetSlot = "sets", SkySlot = "sky", TableSlot = "table", ThingSlot = "things";
    internal static readonly StringName Key = "_atlas_key";

    private readonly List<Family> _families = [];
    private readonly List<float> _table = [];
    private readonly Dictionary<Vector3, int> _centers = [];
    private readonly ConditionalWeakTable<ShaderMaterial, object> _places = [];
    private readonly Dictionary<Wear, ShaderMaterial> _worn = [];
    private bool _closed;
    public int Materials => _worn.Count;
    public int Pictures => _families.Sum(f => f.Codes.Count);
    public int Sheets => _families.Sum(f => f.Sheets.Count);

    public Place? Find(ShaderMaterial source, Vector3[]? tints, Texture2D?[]? diffuses, Texture2D?[]? inks)
    {
        if (_places.TryGetValue(source, out var known)) return known as Place;
        if (_closed) return null;
        var place = Make(source, tints, diffuses, inks);
        _places.Add(source, (object?)place ?? "none");
        return place;
    }

    private Place? Make(ShaderMaterial source, Vector3[]? tints, Texture2D?[]? diffuses, Texture2D?[]? inks)
    {
        if (source.HasMeta("scrolling") || source.NextPass != null) return null;
        if (shaders.Merged(source.Shader) is not { } program) return null;
        bool textured = source.GetShaderParameter("has_texture").AsBool(), masked = source.GetShaderParameter("window_mask").AsBool();
        if (Four(source, "diffuse", textured, diffuses) is not { } diffuse || Four(source, "ink", masked, inks) is not { } ink) return null;
        Texture2D[] all = [.. diffuse, .. ink];
        foreach (var picture in all)
            if (picture is not ImageTexture art || art.GetFormat() != Image.Format.Rgba8 || !picture.HasMeta(Key)) return null;
        int family = _families.FindIndex(f => Takes(f, all));
        if (family < 0)
        {
            family = _families.Count;
            _families.Add(new());
        }
        int row = _table.Count / 4;
        float Number(string name, float otherwise) =>
            source.GetShaderParameter(name) is { VariantType: not Variant.Type.Nil } value ? value.AsSingle() : otherwise;
        foreach (var four in new[] { diffuse, ink })
            _table.AddRange(four.Length == 0 ? [-1f, -1f, -1f, -1f] : Array.ConvertAll(four, t => Lay(_families[family], t)));
        _table.AddRange([Number("alpha_reference", 0f), Number("opacity", 1f), Number("depth_bias", 0f), 0f]);
        for (int i = 0; i < 4; ++i)
        {
            var tint = tints?[i] ?? Vector3.One;
            _table.AddRange([tint.X, tint.Y, tint.Z, 0f]);
        }
        return new Place(row, new(program, source.HasMeta("solid"), source.HasMeta("blended"), family));
    }

    private static Texture2D[]? Four(ShaderMaterial source, string slot, bool used, Texture2D?[]? timed)
    {
        if (!used) return [];
        if (source.GetShaderParameter(slot).AsGodotObject() is not Texture2D now || timed is { Length: not 4 }) return null;
        return timed == null ? [now, now, now, now] : Array.ConvertAll(timed, t => t ?? now);
    }

    private static Sheet? Open(Family family, Vector2I size, int more) => family.Sheets.Find(s => s.Size == size && s.Pictures.Count + more <= s.Room);

    private static bool Takes(Family family, Texture2D[] pictures)
    {
        var sizes = new HashSet<Vector2I>();
        foreach (var picture in pictures)
            if (!family.Codes.ContainsKey(picture.GetMeta(Key).AsString())) sizes.Add((Vector2I)picture.GetSize());
        return family.Sheets.Count + sizes.Count(size => Open(family, size, pictures.Length) == null) <= Slots;
    }

    private static float Lay(Family family, Texture2D picture)
    {
        string key = picture.GetMeta(Key).AsString();
        if (family.Codes.TryGetValue(key, out float code)) return code;
        var size = (Vector2I)picture.GetSize();
        var sheet = Open(family, size, 1);
        if (sheet == null) family.Sheets.Add(sheet = new Sheet(size));
        code = family.Sheets.IndexOf(sheet) * SlotStep + sheet.Pictures.Count;
        sheet.Pictures.Add(picture);
        return family.Codes[key] = code;
    }

    private static Texture2DArray Build(Sheet sheet)
    {
        var images = new Godot.Collections.Array<Image>();
        foreach (var picture in sheet.Pictures)
        {
            var image = picture.GetImage();
            if (!image.HasMipmaps()) image.GenerateMipmaps();
            images.Add(image);
        }
        var art = new Texture2DArray();
        var error = art.CreateFromImages(images);
        if (error != Error.Ok) GD.PushError($"[NYC] Could not lay out {images.Count} pictures of {sheet.Size}: {error}.");
        foreach (var image in images) image.Dispose();
        sheet.Pictures.Clear();
        return art;
    }

    public int Center(Vector3 middle)
    {
        if (_centers.TryGetValue(middle, out int at)) return at;
        at = _centers[middle] = _table.Count / 4;
        _table.AddRange([middle.X, middle.Y, middle.Z, 0f]);
        return at;
    }

    public ShaderMaterial Worn(Look look, int layer, int detail, Vector2 range)
    {
        var (program, solid, blended, family) = look;
        var wear = new Wear(look, layer, detail, range);
        if (_worn.TryGetValue(wear, out var material)) return material;
        material = new ShaderMaterial { ResourceName = "city", Shader = layer is 3 or Baked ? shaders.Fading(program) : program };
        if (solid) material.SetMeta("solid", true);
        if (blended) material.SetMeta("blended", true);
        material.SetShaderParameter("glow", program.Code.Contains("blend_add"));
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
        _things.AddRange([at.X, at.Y, at.Z, 1f, begin, end, 0f, 0f]);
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
