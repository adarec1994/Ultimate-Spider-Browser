using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class PcmShader
{
    internal sealed class CityBinding
    {
        public string Name = "";
        public ShaderMaterial? Material;
        public bool Hidden, CullBack;
        public Shader? Program;
        public Vector3[]? Tints;
        public Texture2D?[]? Diffuse, Windows, Film;
        public Texture2D? Picture, Mask;
        public int Room;
        public float Reference, Bias, Opacity = 1f;
        public bool Solid, Blended, Scrolling, Checked, Glow, Beneath, Crossed;
        public CityBinding? Over;
        public CityAtlas.Place? Location;
    }

    private readonly Dictionary<ShaderMaterial, CityBinding> _draws = [];
    private readonly List<Color> _distantColors = [];
    private sealed class Reel(ShaderMaterial material, StringName slot, Texture2D?[] frames, bool timed)
    {
        private Texture2D? _shown;
        public void Forget() => _shown = null;
        public void Show(PcmShader owner, int sky, int frame)
        {
            if (frames[(timed ? sky + 4 * frame : frame) % frames.Length] is not { } texture || texture == _shown) return;
            _shown = texture;
            material.SetShaderParameter(slot, owner.AnimationFrame(texture));
        }
    }

    internal static readonly StringName DiffuseSlot = "diffuse";
    private static readonly StringName InkSlot = "ink";
    private readonly List<Reel> _animated = [];
    private readonly Dictionary<(CityBinding Source, int Layer, int Detail, Vector2 Range), ShaderMaterial> _variants = [];

    internal bool Fades(int layer) => layer is 3 or CityAtlas.Baked || layer == 1 && DetailScale <= 2f;

    internal ShaderMaterial Resolve(CityBinding binding)
    {
        if (binding.Material == null) binding.Material = Build(binding, false);
        if (binding.Program != null) _draws[binding.Material] = binding;
        return binding.Material;
    }

    internal static Texture2D? Picture(CityBinding source) =>
        source.Program != null ? source.Picture : source.Material?.GetShaderParameter(DiffuseSlot).AsGodotObject() as Texture2D;

    private void LightSource(ShaderMaterial material, bool glow)
    {
        material.SetShaderParameter("lod_scale", DetailScale);
        material.SetShaderParameter("night", SkyIndex == 1);
        material.SetShaderParameter("glow", glow);
        if (_light != null) material.SetShaderParameter("ramp", _light);
        if (_windows != null) material.SetShaderParameter("window_ramp", _windows);
    }

    private ShaderMaterial Build(CityBinding binding, bool fades)
    {
        var source = new ShaderMaterial
        {
            ResourceName = binding.Name,
            Shader = fades ? Fading(binding.Program!) : binding.Program,
            RenderPriority = Order(binding.Blended, binding.Beneath)
        };
        if (binding.Solid) source.SetMeta("solid", true);
        if (binding.Blended) source.SetMeta("blended", true);
        Atlas.Upload(binding.Picture);
        Atlas.Upload(binding.Mask);
        if (binding.Diffuse != null) foreach (var frame in binding.Diffuse) Atlas.Upload(frame);
        if (binding.Windows != null) foreach (var frame in binding.Windows) Atlas.Upload(frame);
        if (binding.Film != null) foreach (var frame in binding.Film) Atlas.Upload(frame);
        LightSource(source, binding.Glow);
        if (binding.Picture != null)
        {
            source.SetShaderParameter(DiffuseSlot, binding.Picture);
            source.SetShaderParameter("has_texture", true);
        }
        if (binding.Mask != null)
        {
            source.SetShaderParameter(InkSlot, binding.Mask);
            source.SetShaderParameter("window_mask", true);
        }
        if (binding.Bias != 0f) source.SetShaderParameter("depth_bias", binding.Bias);
        if (binding.Reference != 0f) source.SetShaderParameter("alpha_reference", binding.Reference);
        if (binding.Opacity != 1f) source.SetShaderParameter("opacity", binding.Opacity);
        if (binding.Room != 0) source.SetShaderParameter("room", (float)binding.Room);
        if (binding.Tints != null) source.SetShaderParameter("lod_color", binding.Tints[SkyIndex]);
        return source;
    }

    internal ShaderMaterial Variant(CityBinding source, int layer, int detail, Vector2 range)
    {
        if (layer == 0) return Resolve(source);
        var key = (source, layer, detail, range);
        if (_variants.TryGetValue(key, out var variant)) return variant;
        bool fades = Fades(layer);
        if (source.Material == null) variant = Build(source, fades);
        else
        {
            variant = (ShaderMaterial)source.Material.Duplicate();
            if (fades) variant.Shader = Fading(source.Material.Shader);
        }
        variant.SetShaderParameter("layer", layer);
        variant.SetShaderParameter("detail", detail);
        variant.SetShaderParameter("lod_range", range);
        if (source.Program != null) _draws[variant] = source;
        return _variants[key] = variant;
    }

    internal void PrepareWeather(CityBinding binding, GameAssets assets, GameEntry entry,
        Vector3[]? tints, string diffuse, string windows, bool timed, int room, Texture2D? mask)
    {
        if (binding.Program == null) return;
        binding.Tints = tints;
        binding.Room = room;
        binding.Mask = mask;
        if (timed) (binding.Diffuse, binding.Windows) = (Frames(diffuse), Frames(windows));
        else if (assets.Film(entry, diffuse, binding.Material == null) is { Length: > 1 } film) binding.Film = film;

        Texture2D?[]? Frames(string name) => assets.Film(entry, name, binding.Material == null) is { Length: >= 4 } frames ? frames : null;
    }

    internal CityAtlas.Place? Placed(CityBinding binding)
    {
        if (binding.Program == null || binding.Film != null) return null;
        if (!binding.Checked)
        {
            binding.Location = Atlas.Make(binding);
            binding.Checked = true;
        }
        return binding.Location;
    }

    private readonly Dictionary<ShaderMaterial, ShaderMaterial> _leaving = [];

    internal Material Leaving(Material source)
    {
        if (source is not ShaderMaterial solid) return source;
        if (_leaving.TryGetValue(solid, out var copy)) return copy;
        copy = Clone(solid);
        copy.Shader = Fading(solid.Shader);
        copy.SetShaderParameter("layer", 7);
        return _leaving[solid] = copy;
    }

    internal ShaderMaterial Clone(ShaderMaterial source)
    {
        var copy = (ShaderMaterial)source.Duplicate();
        copy.ResourceName = source.ResourceName;
        if (_draws.TryGetValue(source, out var binding)) _draws[copy] = new CityBinding { Tints = binding.Tints };
        return copy;
    }

    internal Vector2 DistantTint(CityBinding entry)
    {
        int index = _distantColors.Count / 8;
        bool glazed = entry.Mask != null, wall = (entry.Room & 7) is 2 or 3;
        var fallback = entry.Picture;
        for (int i = 0; i < 4; ++i)
        {
            var average = Atlas.Average(entry.Diffuse?[i] ?? fallback);
            var tint = entry.Tints?[i] ?? Vector3.One;
            _distantColors.Add(new Color(average.R * tint.X, average.G * tint.Y, average.B * tint.Z, glazed ? average.A : 1f));
        }
        for (int i = 0; i < 4; ++i) _distantColors.Add(glazed ? Atlas.Average(entry.Windows?[i] ?? entry.Mask) : Colors.Black);
        return new Vector2(index % 256 + (wall ? 0.5f : 0f), index / 256 * 8);
    }

    internal void FinishCity(ShaderMaterial streets, ShaderMaterial towers)
    {
        if (_draws.TryGetValue(streets, out var street)) _draws[towers] = street;
        _variants.Clear();
        _atlas?.Close();
        if (_distantColors.Count != 0)
        {
            using var image = Image.CreateEmpty(256, 8 * ((_distantColors.Count + 2047) / 2048), false, Image.Format.Rgba8);
            for (int i = 0; i < _distantColors.Count; ++i)
                image.SetPixel(i / 8 % 256, i / 2048 * 8 + i % 8, _distantColors[i]);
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

    private readonly Dictionary<Texture2D, Variant> _animationFrames = [];

    internal Variant AnimationFrame(Texture2D texture)
    {
        if (!_animationFrames.TryGetValue(texture, out var picture)) _animationFrames[texture] = picture = texture;
        return picture;
    }

    internal void ReleaseFrames()
    {
        foreach (var frame in _animationFrames.Values) frame.Dispose();
        _animationFrames.Clear();
    }

    internal void AdvanceTimeOfDay(int frame)
    {
        foreach (var reel in _animated) reel.Show(this, SkyIndex, frame);
    }

    internal void Clear(bool on)
    {
        using var air = new StringName("clear_air");
        foreach (var material in _draws.Keys) material.SetShaderParameter(air, on ? 1f : 0f);
    }

    internal (Vector3 Near, Vector3 Glass, Vector3 Far) Strength() => SkyIndex switch
    {
        1 => (new(0.50f, 0.50f, 0.41f), new(0.74f, 0.74f, 0.78f), new(0.22f, 0.22f, 0.24f)),
        2 => (new(0.48f, 0.42f, 0.52f), new(0.40f, 0.30f, 0.75f), new(0.16f, 0.13f, 0.23f)),
        3 => (new(0.66f, 0.42f, 0.22f), new(1.16f, 0.52f, 0.20f), new(0.42f, 0.21f, 0.07f)),
        _ => (new(0.73f, 0.84f, 0.80f), Vector3.One, new(0.39f, 0.46f, 0.52f))
    };

    internal void Haze(Vector3? color)
    {
        _haze = color;
        RenderingServer.GlobalShaderParameterSet(PaintedLight.Horizon, Horizon);
    }

    internal void ChangeSky(GameAssets assets, CityWorld.SkyType sky, ShaderMaterial streets, ShaderMaterial towers)
    {
        Sky = sky;
        LoadLights(assets);
        foreach (var reel in _animated) reel.Forget();
        int slot = SkyIndex;
        _atlas?.ChangeSky(slot);
        using var night = new StringName("night");
        using var ramp = new StringName("ramp");
        using var windowRamp = new StringName("window_ramp");
        using var tint = new StringName("lod_color");
        foreach (var (material, binding) in _draws)
        {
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
