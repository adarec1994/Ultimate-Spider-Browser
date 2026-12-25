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
    private Label? _weatherLabel;
    private double _noticeTime;
    private int _textureFrame = -1;

    public enum RainMode { FollowSky, On, Off }
    private CityRain? _rain;
    private bool IsRaining => Rain == RainMode.On || (Rain == RainMode.FollowSky && Sky == SkyType.Rainy);

    public override void _PhysicsProcess(double delta)
    {
        if (!Loaded || _cityAssets == null) return;
        if (!IsRaining)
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
        _rain.Follow(Tale?.Eye ?? camera.GlobalPosition, BuildCollision ? GetWorld3D().DirectSpaceState : null);
        _rain.Visible = true;
    }

    internal void RainAt(Vector3 eye)
    {
        if (_rain is { Visible: true }) _rain.Follow(eye, BuildCollision ? GetWorld3D().DirectSpaceState : null);
    }

    internal void LookDown(bool on)
    {
        _cityAssets?.Materials.Clear(on);
        _sea?.SetShaderParameter("clear_air", on ? 1f : 0f);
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
        UpdateSky(delta);
        int frame = (int)(_clock * 30);
        if (frame != _textureFrame)
        {
            materials.AdvanceTimeOfDay(frame);
            _textureFrame = frame;
        }
        if (_weatherLabel != null && (_noticeTime -= delta) <= 0)
        {
            _weatherLabel.QueueFree();
            _weatherLabel = null;
        }
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (Engine.IsEditorHint() || Player.Binds.Keys(@event) is not InputEventKey { Pressed: true, Echo: false } key ||
            key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        var code = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        if (code == Key.R)
            Rain = IsRaining ? RainMode.Off : RainMode.On;
        else
        {
            int index = (int)code - (int)Key.Key1;
            if (index < 0 || index >= Times.Length) return;
            Sky = Times[index];
            Rain = RainMode.FollowSky;
        }
        GetViewport().SetInputAsHandled();
        if (_weatherLabel == null)
        {
            _weatherLabel = new Label { Position = new Vector2(24, 20), MouseFilter = Control.MouseFilterEnum.Ignore };
            _weatherLabel.AddThemeConstantOverride("outline_size", 5);
            AddChild(_weatherLabel);
        }
        _weatherLabel.Text = code == Key.R ? (IsRaining ? "Rain on" : "Rain off") : Sky.ToString();
        _noticeTime = 1.5;
    }
}
