using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed class GraphicsOptions
{
    private const string FileName = "user://display.cfg", Section = "graphics";
    internal const string OverrideName = "user://renderer.cfg";
    private const string Compatibility = "gl_compatibility", ForwardPlus = "forward_plus";

    private static readonly int[] Limits = [0, 30, 60, 120, 144, 240], Scales = [50, 75, 100, 125, 150, 200], Atlases = [0, 2048, 4096, 8192, 16384], Days = [0, 12, 24, 48, 96];
    private static readonly Dictionary<string, (string[] Names, int Usual)> Settings = new()
    {
        ["renderer"] = (["COMPATIBILITY", "FORWARD+"], 0),
        ["render_distance"] = (["1X (ORIGINAL)", "2X", "4X", "8X"], -1),
        ["model_culling"] = (["OFF", "ON"], 1),
        ["occlusion_culling"] = (["OFF", "ON"], 1),
        ["distance_fading"] = (["OFF", "ON"], 1),
        ["animation_culling"] = (["OFF", "ON"], 1),
        ["render_scale"] = ([.. Scales.Select(s => $"{s}%")], 2),
        ["anti_aliasing"] = (["OFF", "FXAA", "SMAA"], 0),
        ["msaa"] = (["OFF", "2X", "4X", "8X"], 0),
        ["ambient_occlusion"] = (["OFF", "LOW", "MEDIUM", "HIGH", "ULTRA"], 0),
        ["reflections"] = (["OFF", "ON"], 1),
        ["pbr"] = (["OFF", "ON"], 0),
        ["shadows"] = (["OFF", "LOW", "MEDIUM", "HIGH", "ULTRA"], 2),
        ["dynamic_sky"] = (["OFF", "ON"], 0),
        ["day_length"] = ([.. Days.Select(d => d == 0 ? "OFF" : $"{d} MINUTES")], 2),
        ["bloom"] = (["OFF", "ON"], 0),
        ["texture_filter"] = (["OFF", "2X", "4X", "8X", "16X"], 2),
        ["hdr"] = (["OFF", "ON"], 0),
        ["vsync"] = (["OFF", "ON", "ADAPTIVE"], 1),
        ["frame_limit"] = ([.. Limits.Select(l => l == 0 ? "UNLIMITED" : $"{l}")], 0)
    };

    private readonly Dictionary<string, int> _chosen = [];
    private readonly Window _window;
    private readonly string _running = RenderingServer.GetCurrentRenderingMethod();
    private Viewport? _view;
    private CityWorld? _city;

    internal int Music { get; private set; } = 8;
    internal int Effects { get; private set; } = 7;

    internal GraphicsOptions(Window window)
    {
        _window = window;
        using var config = new ConfigFile();
        config.Load(FileName);
        foreach (var (key, (names, usual)) in Settings)
            _chosen[key] = Math.Clamp(config.GetValue(Section, key, usual).AsInt32(), usual < 0 ? -1 : 0, names.Length - 1);
        Music = Math.Clamp(config.GetValue("sound", "music", Music).AsInt32(), 0, 10);
        Effects = Math.Clamp(config.GetValue("sound", "effects", Effects).AsInt32(), 0, 10);
        if (!FileAccess.FileExists(OverrideName)) _chosen["renderer"] = Advanced ? 1 : 0;
        Apply();
    }

    internal static bool Knows(string key) => Settings.ContainsKey(key);
    private bool Advanced => _running == ForwardPlus;
    private bool HdrThere => Advanced && DisplayServer.WindowIsHdrOutputSupported();
    private bool RestartWaits => _chosen["renderer"] != (Advanced ? 1 : 0);
    internal bool CanRestart => RestartWaits && !Engine.IsEmbeddedInEditor();

    private float? Distance => _chosen["render_distance"] is >= 0 and var step ? 1 << step : null;
    private bool ScaleWaits => _city != null && Distance is { } wanted && !Mathf.IsEqualApprox(_city.DetailScale, wanted);
    private bool CullingWaits => _city != null && _city.ModelCulling != (_chosen["model_culling"] == 1);
    internal bool DistanceWaits => ScaleWaits || CullingWaits;

    internal void Prepare(CityWorld city)
    {
        if (Distance is { } wanted) city.DetailScale = wanted;
        city.ModelCulling = _chosen["model_culling"] == 1;
    }

    private static int? _cityStep;
    private int DistanceStep
    {
        get
        {
            if (_chosen["render_distance"] is >= 0 and var step) return step;
            if (_cityStep is { } known) return known;
            var probe = new CityWorld();
            _cityStep = Math.Clamp(Mathf.RoundToInt(Math.Log2(probe.DetailScale)), 0, 3);
            probe.Free();
            return _cityStep.Value;
        }
    }

    internal string Value(string key) => Settings[key].Names[key == "render_distance" ? DistanceStep : _chosen[key]];

    internal bool Open(string key) => key switch
    {
        "anti_aliasing" => Advanced, "hdr" => HdrThere, "day_length" => _chosen["dynamic_sky"] == 1, _ => true
    };

    internal string Hint(string key, bool playing) => key switch
    {
        "anti_aliasing" when !Advanced => "NEEDS THE FORWARD+ RENDERER",
        "hdr" when !Advanced => "NEEDS THE FORWARD+ RENDERER",
        "hdr" when !HdrThere => "HDR IS OFF IN WINDOWS OR NOT SUPPORTED BY THIS SCREEN",
        "renderer" when RestartWaits => CanRestart && !playing ? "ENTER: RESTART NOW" : "CHANGES THE NEXT TIME THE GAME IS STARTED",
        "render_distance" when ScaleWaits => "CHANGES WHEN A GAME IS LOADED OR STARTED",
        "model_culling" when CullingWaits => "CHANGES WHEN A GAME IS LOADED OR STARTED",
        "model_culling" => "SMALL THINGS ARE DRAWN AS FAR AS THE ORIGINAL SAYS",
        "occlusion_culling" => "SKIPS WHAT STANDS BEHIND BUILDINGS",
        "distance_fading" => "THINGS FADE OUT INSTEAD OF VANISHING",
        "animation_culling" => "PEOPLE NOBODY SEES STAND STILL",
        "ambient_occlusion" or "bloom" when !Advanced => "SIMPLER IN COMPATIBILITY THAN IN FORWARD+",
        "dynamic_sky" => "MOVING CLOUDS, SUN AND SHADOWS",
        "day_length" when !Open(key) => "NEEDS DYNAMIC SKY & SHADOWS",
        "day_length" => "HOW LONG A DAY TAKES. MISSIONS KEEP THEIR OWN TIME AND WEATHER",
        "reflections" => "SCREEN SPACE REFLECTIONS ON THE WATER",
        "pbr" => "SURFACE DETAIL AND SHINE FOR THE CITY",
        _ => "LEFT / RIGHT TO ADJUST"
    };

    internal bool Adjust(string key, int by)
    {
        if (!Open(key)) return false;
        int count = Settings[key].Names.Length;
        _chosen[key] = Mathf.PosMod((key == "render_distance" ? DistanceStep : _chosen[key]) + by, count);
        Keep(Section, key, _chosen[key]);
        if (key == "renderer") KeepRenderer();
        Apply();
        return true;
    }

    internal void SetVolumes(int music, int effects)
    {
        if (music == Music && effects == Effects) return;
        (Music, Effects) = (music, effects);
        Keep("sound", "music", music);
        Keep("sound", "effects", effects);
    }

    private static void Keep(string section, string key, int value)
    {
        using var config = new ConfigFile();
        config.Load(FileName);
        config.SetValue(section, key, value);
        if (config.Save(FileName) != Error.Ok) GD.PushWarning("Could not save the options.");
    }

    private void KeepRenderer()
    {
        using var file = FileAccess.Open(OverrideName, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushWarning("Could not save the renderer.");
            return;
        }
        file.StoreString($"config_version=5\n\n[rendering]\n\nrenderer/rendering_method=\"{(_chosen["renderer"] == 1 ? ForwardPlus : Compatibility)}\"\nrendering_device/driver.windows=\"d3d12\"\n");
    }

    internal static void Restart(SceneTree tree)
    {
        string[] args = OS.GetCmdlineArgs(), user = OS.GetCmdlineUserArgs();
        OS.SetRestartOnExit(true, user.Length == 0 ? args : [.. args.TakeWhile(a => a is not ("--" or "++")), "--", .. user]);
        tree.Quit();
    }

    internal void Watch(Viewport view, CityWorld city)
    {
        (_view, _city) = (view, city);
        Apply();
    }

    private void Apply()
    {
        bool hdr = _chosen["hdr"] == 1 && Advanced;
        DisplayServer.WindowSetVsyncMode(_chosen["vsync"] switch
        {
            0 => DisplayServer.VSyncMode.Disabled, 2 => DisplayServer.VSyncMode.Adaptive, _ => DisplayServer.VSyncMode.Enabled
        });
        Engine.MaxFps = Limits[_chosen["frame_limit"]];
        if (_window.HdrOutputRequested != hdr) _window.HdrOutputRequested = hdr;
        RenderingServer.GlobalShaderParameterSet("usm_pbr", _chosen["pbr"] == 1);
        RenderingServer.GlobalShaderParameterSet("usm_highlight", hdr ? 2.5f : 1f);
        RenderingServer.GlobalShaderParameterSet("usm_fade", _chosen["distance_fading"] == 1 ? 10f : 0f);
        int atlas = Atlases[_chosen["shadows"]];
        if (atlas > 0) RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(_chosen["shadows"] switch
        {
            <= 1 => RenderingServer.ShadowQuality.Hard, 2 => RenderingServer.ShadowQuality.SoftLow,
            3 => RenderingServer.ShadowQuality.SoftMedium, _ => RenderingServer.ShadowQuality.SoftHigh
        });
        int shade = _chosen["ambient_occlusion"];
        if (shade > 0) RenderingServer.EnvironmentSetSsaoQuality((RenderingServer.EnvironmentSsaoQuality)shade, shade < 3, 0.5f, 2, 50f, 300f);

        if (_view != null && GodotObject.IsInstanceValid(_view))
        {
            _view.Scaling3DScale = Scales[_chosen["render_scale"]] / 100f;
            _view.Msaa3D = (Viewport.Msaa)_chosen["msaa"];
            _view.ScreenSpaceAA = Advanced ? (Viewport.ScreenSpaceAAEnum)_chosen["anti_aliasing"] : Viewport.ScreenSpaceAAEnum.Disabled;
            _view.AnisotropicFilteringLevel = (Viewport.AnisotropicFiltering)_chosen["texture_filter"];
            if (_view != _window) _view.UseHdr2D = hdr;
        }
        if (_city == null || !GodotObject.IsInstanceValid(_city)) return;
        if (_city.GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun) sun.ShadowEnabled = atlas > 0;
        (_city.OcclusionCulling, _city.AnimationCulling) = (_chosen["occlusion_culling"] == 1, _chosen["animation_culling"] == 1);
        _city.ScreenReflections = _chosen["reflections"] == 1;
        _city.DynamicSky = _chosen["dynamic_sky"] == 1;
        _city.DayLength = Days[_chosen["day_length"]];
        Surround(_city, shade > 0, _chosen["bloom"] == 1, hdr);
    }

    private static void Surround(CityWorld city, bool occlusion, bool bloom, bool hdr)
    {
        const string name = "GraphicsEnvironment";
        var world = city.GetNodeOrNull<WorldEnvironment>(name);
        if (!occlusion && !bloom && !hdr)
        {
            if (world != null) world.Environment = null;
            return;
        }
        if (world == null) city.AddChild(world = new WorldEnvironment { Name = name });
        var environment = world.Environment ??= new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Disabled,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled, TonemapMode = Godot.Environment.ToneMapper.Linear,
            SsaoLightAffect = 1f, SsaoAOChannelAffect = 1f, SsaoRadius = 1.5f, SsaoIntensity = 2.5f,
            GlowIntensity = 0.8f, GlowStrength = 1f, GlowBloom = 0.03f, GlowHdrThreshold = 0.8f, GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen
        };
        environment.SsaoEnabled = occlusion;
        if (RenderingServer.GetCurrentRenderingMethod() == Compatibility) (environment.SsaoIntensity, environment.SsaoRadius) = (16f, 5f);
        environment.GlowEnabled = bloom;
        environment.BackgroundEnergyMultiplier = bloom && RenderingServer.GetCurrentRenderingMethod() == Compatibility ? 0.25f : 1f;
        if (hdr) environment.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
    }
}
