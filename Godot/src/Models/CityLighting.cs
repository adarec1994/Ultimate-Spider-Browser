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
        public Texture2D?[]? Diffuse, Windows;
    }

    private readonly Dictionary<ShaderMaterial, CityBinding> _sources = [];
    private readonly Dictionary<ShaderMaterial, CityBinding> _draws = [];
    private readonly List<Color> _distantColors = [];
    private readonly List<(ShaderMaterial Material, string Slot, Texture2D?[] Frames)> _animated = [];

    internal void PrepareWeather(ShaderMaterial material, GameAssets assets, GameEntry entry,
        Vector3[]? tints, string diffuse, string windows)
    {
        if (!_sources.TryGetValue(material, out var binding)) return;
        binding.Tints = tints;
        binding.Diffuse = Frames(diffuse);
        binding.Windows = Frames(windows);

        Texture2D?[]? Frames(string name)
        {
            if (!name.Contains("_tod", StringComparison.OrdinalIgnoreCase)) return null;
            return assets.TimeOfDayTextures(entry, name);
        }
    }

    internal void Track(Material source, Material draw)
    {
        if (source is ShaderMaterial sm && draw is ShaderMaterial target &&
            _sources.TryGetValue(sm, out var binding))
            _draws[target] = binding;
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
            if (binding.Diffuse is { Length: > 4 } diffuse) _animated.Add((material, "diffuse", diffuse));
            if (binding.Windows is { Length: > 4 } windows) _animated.Add((material, "ink", windows));
        }
    }

    internal void AdvanceTimeOfDay(int frame)
    {
        foreach (var (material, slot, frames) in _animated)
            if (frames[(SkyIndex + 4 * frame) % frames.Length] is { } texture)
                material.SetShaderParameter(slot, texture);
    }

    internal void ChangeSky(GameAssets assets, CityWorld.SkyType sky, ShaderMaterial streets, ShaderMaterial towers)
    {
        Sky = sky;
        LoadLights(assets);
        int slot = SkyIndex;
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
