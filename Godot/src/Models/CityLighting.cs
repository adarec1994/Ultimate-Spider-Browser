using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class PcmShader
{
    private sealed class CityBinding
    {
        public Vector3[]? Tints;
        public Texture2D?[]? Diffuse, Windows, Film;
    }

    private readonly Dictionary<ShaderMaterial, CityBinding> _sources = [];
    private readonly Dictionary<ShaderMaterial, CityBinding> _draws = [];
    private readonly List<Color> _distantColors = [];
    private sealed class Reel(ShaderMaterial material, StringName slot, Texture2D?[] frames, bool timed)
    {
        private Texture2D? _shown;
        public void Forget() => _shown = null;
        public void Show(int sky, int frame)
        {
            if (frames[(timed ? sky + 4 * frame : frame) % frames.Length] is not { } texture || texture == _shown) return;
            _shown = texture;
            material.SetShaderParameter(slot, texture);
        }
    }

    private static readonly StringName DiffuseSlot = "diffuse", InkSlot = "ink";
    private readonly List<Reel> _animated = [];
    private readonly Dictionary<(ShaderMaterial Source, int Layer, int Detail, Vector2 Range), ShaderMaterial> _variants = [];

    internal ShaderMaterial Variant(ShaderMaterial source, int layer, int detail, Vector2 range)
    {
        if (_variants.TryGetValue((source, layer, detail, range), out var variant)) return variant;
        variant = (ShaderMaterial)source.Duplicate();
        if (layer == 3) variant.Shader = Fading(source.Shader);
        variant.SetShaderParameter("layer", layer);
        variant.SetShaderParameter("detail", detail);
        variant.SetShaderParameter("lod_range", range);
        Track(source, variant);
        return _variants[(source, layer, detail, range)] = variant;
    }

    internal void PrepareWeather(ShaderMaterial material, GameAssets assets, GameEntry entry,
        Vector3[]? tints, string diffuse, string windows, bool timed)
    {
        if (!_sources.TryGetValue(material, out var binding)) return;
        binding.Tints = tints;
        if (timed) (binding.Diffuse, binding.Windows) = (Frames(diffuse), Frames(windows));
        else if (assets.Film(entry, diffuse) is { Length: > 1 } film) binding.Film = film;

        Texture2D?[]? Frames(string name) => assets.Film(entry, name) is { Length: >= 4 } frames ? frames : null;
    }

    internal CityAtlas.Place? Placed(Material material) =>
        material is ShaderMaterial source && _sources.TryGetValue(source, out var binding) && binding.Film == null
            ? Atlas.Find(source, binding.Tints, binding.Diffuse, binding.Windows) : null;

    internal void Drop(Material source)
    {
        if (source is ShaderMaterial shader) _sources.Remove(shader);
    }

    internal void Track(Material source, Material draw)
    {
        if (source is ShaderMaterial sm && draw is ShaderMaterial target &&
            _sources.TryGetValue(sm, out var binding))
            _draws[target] = binding;
    }

    internal ShaderMaterial Clone(ShaderMaterial source)
    {
        var copy = (ShaderMaterial)source.Duplicate();
        copy.ResourceName = source.ResourceName;
        if (_draws.TryGetValue(source, out var binding)) _draws[copy] = new CityBinding { Tints = binding.Tints };
        return copy;
    }

    internal Vector2 DistantTint(ShaderMaterial material)
    {
        int index = _distantColors.Count / 4;
        _sources.TryGetValue(material, out var entry);
        var fallback = material.GetShaderParameter("diffuse").AsGodotObject() as Texture2D;
        for (int i = 0; i < 4; ++i)
        {
            var tex = entry?.Diffuse?[i] ?? fallback;
            var average = tex?.GetMeta("_average", Colors.Gray).AsColor() ?? Colors.Gray;
            var tint = entry?.Tints?[i] ?? Vector3.One;
            _distantColors.Add(average * new Color(tint.X, tint.Y, tint.Z));
        }
        return new Vector2(index % 256, index / 256 * 4);
    }

    internal void FinishCity(ShaderMaterial streets, ShaderMaterial towers)
    {
        Track(streets, streets);
        Track(streets, towers);
        _sources.Clear();
        _atlas?.Close();
        if (_distantColors.Count != 0)
        {
            using var image = Image.CreateEmpty(256, 4 * ((_distantColors.Count + 1023) / 1024), false, Image.Format.Rgb8);
            for (int i = 0; i < _distantColors.Count; ++i)
                image.SetPixel(i / 4 % 256, i / 1024 * 4 + i % 4, _distantColors[i]);
            var palette = ImageTexture.CreateFromImage(image);
            foreach (var target in new[] { streets, towers })
            {
                target.SetShaderParameter("distant_tints", palette);
                target.SetShaderParameter("distant_slot", SkyIndex);
            }
            _distantColors.Clear();
        }
        foreach (var (material, binding) in _draws)
        {
            if (binding.Diffuse is { Length: > 4 } diffuse) _animated.Add(new(material, DiffuseSlot, diffuse, true));
            if (binding.Windows is { Length: > 4 } windows) _animated.Add(new(material, InkSlot, windows, true));
            if (binding.Film is { } film) _animated.Add(new(material, DiffuseSlot, film, false));
        }
    }

    internal void AdvanceTimeOfDay(int frame)
    {
        foreach (var reel in _animated) reel.Show(SkyIndex, frame);
    }

    internal void Clear(bool on)
    {
        using var air = new StringName("clear_air");
        foreach (var material in _draws.Keys) material.SetShaderParameter(air, on ? 1f : 0f);
    }

    internal (Vector3 Near, Vector3 Glass, Vector3 Far) Strength() => SkyIndex switch
    {
        1 => (new(0.50f, 0.50f, 0.41f), new(0.74f, 0.74f, 0.78f), new Vector3(0.34f, 0.35f, 0.46f) * Horizon.Lerp(Vector3.One, 0.21f)),
        2 => (new(0.48f, 0.42f, 0.52f), new(0.40f, 0.30f, 0.75f), new(0.26f, 0.25f, 0.47f)),
        3 => (new(0.66f, 0.42f, 0.22f), new(1.16f, 0.52f, 0.20f), new(0.53f, 0.38f, 0.29f)),
        _ => (new(0.73f, 0.84f, 0.80f), Vector3.One, new(0.39f, 0.46f, 0.52f))
    };

    internal void Haze(Vector3? color)
    {
        _haze = color;
        using var horizon = new StringName("horizon");
        foreach (var material in _draws.Keys) material.SetShaderParameter(horizon, Horizon);
    }

    internal void ChangeSky(GameAssets assets, CityWorld.SkyType sky, ShaderMaterial streets, ShaderMaterial towers)
    {
        Sky = sky;
        LoadLights(assets);
        foreach (var reel in _animated) reel.Forget();
        int slot = SkyIndex;
        _atlas?.ChangeSky(slot);
        using var horizon = new StringName("horizon");
        using var night = new StringName("night");
        using var ramp = new StringName("ramp");
        using var windowRamp = new StringName("window_ramp");
        using var tint = new StringName("lod_color");
        foreach (var (material, binding) in _draws)
        {
            material.SetShaderParameter(horizon, Horizon);
            material.SetShaderParameter(night, slot == 1);
            if (_light != null) material.SetShaderParameter(ramp, _light);
            if (_windows != null) material.SetShaderParameter(windowRamp, _windows);
            if (binding.Tints != null) material.SetShaderParameter(tint, binding.Tints[slot]);
            if (binding.Diffuse?[slot] is { } diffuse) material.SetShaderParameter("diffuse", diffuse);
            if (binding.Windows?[slot] is { } windows) material.SetShaderParameter("ink", windows);
        }
        streets.SetShaderParameter("distant_slot", slot);
        towers.SetShaderParameter("distant_slot", slot);
    }
}
