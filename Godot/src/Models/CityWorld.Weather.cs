using Godot;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private static readonly SkyType[] Times = [SkyType.Day, SkyType.Night, SkyType.Rainy, SkyType.Sunset];
    private readonly Node3D[] _domes = new Node3D[4];
    private GameAssets? _cityAssets;
    private PcmReader? _ocean;
    private int _textureFrame = -1;

    public enum RainMode { FollowSky, On, Off }
    private CityRain? _rain;
    private readonly CityWeather _weather = new();
    private WeatherSounds? _weatherSounds;
    private MeshInstance3D? _overcast;
    private MeshInstance3D? _damp;
    private ShaderMaterial? _clouds, _sheen;
    private Texture2D? _bolt;
    private Vector2 _roll;
    private Vector3 _flashWay = Vector3.Up;
    private Weather? _toldWeather;
    private bool _airy;

    public int WeatherChoice { get; set; }
    public bool RealisticRain { get; set; }
    public string WeatherNow => _weather.Now.ToString();
    internal CityWeather Weathers => _weather;
    private bool Soaks => _weather.Rain > 0f && !_fromAbove;
    private bool IsRaining => (Rain == RainMode.On || (Rain == RainMode.FollowSky && Sky == SkyType.Rainy && (DynamicSky || Engine.IsEditorHint()))) && Tale is not { Raining: true };

    public override void _PhysicsProcess(double delta)
    {
        if (!Loaded || _cityAssets == null) return;
        if (_playing) AdvanceAid((float)delta);
        bool pours = IsRaining, falls = !_fromAbove && (_weather.Rain > 0f || _weather.Snow > 0f || _weather.Wet > 0f);
        if (!pours && !falls)
        {
            if (_rain != null) _rain.Visible = false;
            return;
        }
        var camera = GetViewport().GetCamera3D();
#if TOOLS
        if (Engine.IsEditorHint())
            camera = EditorInterface.Singleton.GetEditorViewport3D(0)?.GetCamera3D() ?? camera;
#endif
        if (camera == null) return;
        if (_rain == null)
        {
            var root = new Node3D { Name = "RainEffects" };
            AddChild(root);
            _layers.Add(root);
            _rain = new CityRain(root, _cityAssets);
        }
        bool wet = _weather.Wet > 0f && !_fromAbove && !RealisticRain;
        if (wet) _rain.Reach(DetailScale);
        _rain.Follow(Tale?.Eye ?? camera.GlobalPosition, BuildCollision ? GetWorld3D().DirectSpaceState : null, wet);
        _rain.Set(pours ? 1f : _weather.Rain, _weather.Snow, wet ? _weather.Wet : 0f, _weather.Wind, _weather.Light * (1f + 0.5f * _weather.Flash), _weather.Gloom);
    }

    private void StepWeather(float dt)
    {
        if (Engine.IsEditorHint() || !_playing) return;
        if (_toldWeather != null && !Visiting) _toldWeather = null;
        bool cut = Tale is { MayLookDown: false }, may = Story is not { MustAbort: true } && !cut;
        _weather.Strikes ??= Strike;
        _weather.Step(dt, WeatherAsked, Visiting ? _toldWeather ?? Weather.Clear : null, may, cut, Sky);
        if (_catJump > 0f && may) _weather.Settle(Sky);
        if (_weather.Shows) ReadyWeatherSounds();
        if (_audioStarted) _weatherSounds?.Step(_weather, _within, cut, _effectsGain, dt);
        ShowWeather(dt);
    }

    private void ReadyWeatherSounds()
    {
        if (_weatherSounds != null || _runtime == null) return;
        var root = new Node3D { Name = "WeatherAudio" };
        AddChild(root);
        root.AddChild(_weatherSounds = new WeatherSounds(_runtime.Mount));
        _layers.Add(root);
    }

    private void ShowWeather(float dt)
    {
        if (!_weather.Shows)
        {
            if (!_airy) return;
            _airy = false;
            Air.Clear();
            if (_overcast != null) _overcast.Visible = false;
            if (_damp != null) _damp.Visible = false;
            return;
        }
        _airy = true;
        bool painted = PaintedCity && _movingSky == null;
        var mist = _weather.Mist;
        bool open = !_fromAbove && !_within;
        if (!open) mist.W = 0f;
        var light = painted ? _weather.Light : _weather.Light.Lerp(Vector3.One, 0.6f);
        var white = new Vector3(0.93f, 0.95f, 1f) * (painted ? light * 0.95f : light);
        Air.Show(mist, open ? _weather.Gloom : Vector3.One, new Vector4(white.X, white.Y, white.Z, open ? 0.74f * _weather.Cover : 0f), open ? RealisticRain ? _weather.Wet : -_weather.Wet : 0f, open ? _weather.Flash * _weather.Storm : 0f);
        if (_overcast == null)
        {
            _clouds = new ShaderMaterial { ResourceName = "Overcast", Shader = GD.Load<Shader>("res://src/World/Overcast.gdshader"), RenderPriority = -120 };
            _clouds.SetShaderParameter("clouds", Picture("NAT_CLOUDS_RAINY") ?? new Variant());
            _overcast = new MeshInstance3D
            {
                Name = "Overcast", Mesh = new BoxMesh { Size = Vector3.One * 20f, Material = _clouds }, Layers = Scenes.ScenePage.Sky,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true, ExtraCullMargin = 16384,
                CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f)
            };
            _domes[0].GetParent<Node3D>().AddChild(_overcast);
        }
        Dampen(open);
        _overcast.Visible = _weather.Veil > 0f && !_fromAbove;
        _roll += (new Vector2(0.0035f, 0.0014f) + _weather.Wind * 0.0014f) * dt;
        _roll = new Vector2(Mathf.PosMod(_roll.X, 100f), Mathf.PosMod(_roll.Y, 100f));
        _clouds!.SetShaderParameter("high", _weather.High);
        _clouds.SetShaderParameter("low", _weather.Low);
        _clouds.SetShaderParameter("there", _weather.Veil);
        _clouds.SetShaderParameter("roll", _roll);
        _clouds.SetShaderParameter("flash", new Vector4(_flashWay.X, _flashWay.Y, _flashWay.Z, _weather.Flash * _weather.Storm));
    }

    private void Dampen(bool open)
    {
        float wet = open && RealisticRain ? _weather.Wet * (1f - _weather.Cover) : 0f;
        if (wet <= 0f)
        {
            if (_damp != null) _damp.Visible = false;
            return;
        }
        if (_damp == null)
        {
            _sheen = new ShaderMaterial { ResourceName = "Damp", Shader = GD.Load<Shader>("res://src/World/Damp.gdshader"), RenderPriority = 0 };
            _damp = new MeshInstance3D
            {
                Name = "Damp", Mesh = new QuadMesh { Material = _sheen }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true,
                CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f), SortingOffset = -100000f, SortingUseAabbCenter = false
            };
            AddChild(_damp);
            _layers.Add(_damp);
        }
        _damp.Visible = true;
        _sheen!.SetShaderParameter("wet", wet);
        _sheen.SetShaderParameter("rain", _weather.Rain);
        _sheen.SetShaderParameter("reach", MathF.Min(600f, 150f * MathF.Max(1f, DetailScale)));
        _sheen.SetShaderParameter("high", _weather.Veil > 0f ? _weather.High : _weather.Light * 0.6f);
        _sheen.SetShaderParameter("low", _weather.Veil > 0f ? _weather.Low : _weather.Light * 0.4f);
    }

    private void Strike()
    {
        const float near = 200f, high = 150f;
        if (_within || _fromAbove || (GetViewport()?.GetCamera3D() ?? _hero?.Camera) is not { } camera || _cityAssets is not { } assets) return;
        var eye = camera.GlobalPosition;
        var ahead = (-camera.GlobalBasis.Z).Slide(Vector3.Up);
        ahead = (ahead.IsZeroApprox() ? Vector3.Forward : ahead.Normalized()).Rotated(Vector3.Up, _weather.Roll(-0.5f, 0.5f));
        var foot = new Vector3(eye.X, 0f, eye.Z) + ahead * near + new Vector3(_weather.Roll(-70f, 70f), 0f, _weather.Roll(-70f, 70f));
        var from = foot + new Vector3(_weather.Roll(-30f, 30f), MathF.Max(eye.Y, 0f) + high, _weather.Roll(-30f, 30f));
        _flashWay = (from - eye).Normalized();
        _bolt ??= assets.Resources.FirstOrDefault(e => e.Type == 6 && e.Hash == GameAssets.Hash("fx_bolt_core")) is { } entry ? assets.Texture(entry) : null;
        var bolt = new Lightning(from, foot, _bolt, _weather);
        AddChild(bolt);
        _weatherSounds?.Clap(0.1f * (5 + _weather.Roll(16)), 1f);
    }

    private void ForgetWeather()
    {
        (_rain, _weatherSounds, _overcast, _damp, _clouds, _sheen, _bolt, _airy) = (null, null, null, null, null, null, null, false);
        if (!Engine.IsEditorHint()) Air.Clear();
    }

    internal void RainAt(Vector3 eye)
    {
        if (_rain is { Visible: true }) _rain.Follow(eye, BuildCollision ? GetWorld3D().DirectSpaceState : null);
    }

    internal void LookDown(bool on)
    {
        _fromAbove = on;
        _cityAssets?.Materials.Clear(on);
        foreach (var level in new[] { _sea, _ground }) level?.SetShaderParameter("clear_air", on ? 1f : 0f);
        if (!_airy) return;
        ShowWeather(0f);
        if (on && _rain != null) _rain.Visible = false;
    }

    private void BuildSkies(WorldIndex world, GameAssets assets)
    {
        var root = Layer("Skybox");
        var selected = assets.Materials.Sky;
        for (int i = 0; i < Times.Length; ++i)
        {
            assets.Materials.Sky = Times[i];
            string key = "SKY_" + Times[i].ToString().ToUpperInvariant();
            var dome = new Node3D { Name = key, Visible = selected == Times[i] };
            root.AddChild(dome);
            _domes[i] = dome;
            AddGeometry(dome, world.Shared[key], key, 0);
            foreach (var part in dome.FindChildren("*", nameof(VisualInstance3D), true, false).Cast<VisualInstance3D>()) part.Layers = Scenes.ScenePage.Sky;
        }
        assets.Materials.Sky = selected;
        if (!Engine.IsEditorHint()) RenderingServer.SetDefaultClearColor(assets.Materials.Void);
    }

    private void UpdateWeather(double delta)
    {
        if (!Loaded || _cityAssets == null) return;
        UpdateCityAudio(delta);
        var materials = _cityAssets.Materials;
        UpdateHour(delta);
        LeapWithCat((float)delta);
        HoldHour();
        if (materials.Sky != Sky)
        {
            var light = materials.Strength();
            KeepSea();
            materials.ChangeSky(_cityAssets, Sky, _street, _upper);
            TurnFrom(light);
            ShowDomes();
            if (_sea != null) _ocean?.UpdateOceanSky(_sea);
            if (!Engine.IsEditorHint()) RenderingServer.SetDefaultClearColor(materials.Void);
            _textureFrame = -1;
        }
        StepWeather((float)delta);
        ShowLights((float)delta);
        UpdateSky(delta);
        ShowCat((float)delta);
        int frame = (int)(_clock * 30);
        if (frame != _textureFrame)
        {
            materials.AdvanceTimeOfDay(frame);
            _textureFrame = frame;
        }
    }
}
