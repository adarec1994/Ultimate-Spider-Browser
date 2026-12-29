using Godot;
using SpiderBrowser.Frontend;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float CatHeight = 0.30f;
    private static readonly Vector3 PaintedSun = new Vector3(0.945f, 0.31f, -0.145f).Normalized();
    private MeshInstance3D? _cat;
    private ShaderMaterial? _catFace;
    private float _catShown, _catTurn;
    private bool _catCalled, _catMeowed, _catSkyMeowed;
    private AudioStreamPlayer? _meow;
    public string LastMeow { get; private set; } = "";
    private int _catHeard = CheatWord.Cats, _skyHeard = CheatWord.Skies;
    private MeshInstance3D? _catSky;
    private ShaderMaterial? _catSkyFace;
    private bool _catSkyCalled;
    private float _catJump;
    private bool _catLeapt;
    private Weather _beforeCat;
    private int WeatherAsked => _catSkyCalled && !Visiting ? (int)Weather.Storm + 1 : WeatherChoice;
    private Vector3 _catSkyTone = Vector3.One;

    public bool CatShines => _cat is { Visible: true };
    public bool CatSky => _catSky is { Visible: true };

    public override void _Input(InputEvent input)
    {
        if (Engine.IsEditorHint() || !_playing || ChatBox.Writes || input is not InputEventKey key) return;
        CheatWord.Hear(key);
    }

    private int CatsTold => Visiting ? (CheatWord.Cats & 1) | (CheatWord.Skies & 1) << 1 : (_catCalled ? 1 : 0) | (_catSkyCalled ? 2 : 0);

    internal void CallCats(int which)
    {
        _catCalled ^= (which & 1) != 0;
        _catSkyCalled ^= (which & 2) != 0;
    }

    private void LeapWithCat(float dt)
    {
        _catJump = Mathf.Max(0f, _catJump - dt);
        if (_catLeapt == _catSkyCalled) return;
        (_catLeapt, _catJump) = (_catSkyCalled, 0.8f);
        if (_catSkyCalled) _beforeCat = _weather.Now;
        else if (!Visiting) _weather.Be(_beforeCat);
        if (_catSkyCalled && Story is not { MustAbort: true } && !_fromAbove) _weather.Strike();
    }

    private void ShowCat(float dt)
    {
        if (_playing && !Visiting) CallCats((CheatWord.Cats - _catHeard & 1) | (CheatWord.Skies - _skyHeard & 1) << 1);
        (_catHeard, _skyHeard) = (CheatWord.Cats, CheatWord.Skies);
        Meow();
        ShowCatSky(dt);
        if (!_catCalled && _catShown <= 0f || _domes[0] == null) return;
        _catShown = Mathf.MoveToward(_catShown, _catCalled ? 1f : 0f, dt / 0.6f);
        if (_cat == null)
        {
            _catFace = new ShaderMaterial { ResourceName = "WetCat", Shader = GD.Load<Shader>("res://src/World/WetCat.gdshader"), RenderPriority = -110 };
            _catFace.SetShaderParameter("face", GD.Load<Texture2D>("res://src/World/WetCat.png"));
            _cat = Heaven("WetCat", _catFace);
        }
        var (way, shine) = _movingSky is { } moving ? (moving.Sun, moving.SunShine) : Sky switch
        {
            SkyType.Day => (DaySun(), 1f),
            SkyType.Sunset => (PaintedSun, 1f),
            _ => (Vector3.Up, 0f)
        };
        shine *= (1f - _weather.Veil) * Mathf.SmoothStep(0f, 1f, _catShown);
        _cat.Visible = shine > 0.002f && !_fromAbove;
        if (!_cat.Visible) return;
        _catTurn = (_catTurn + dt * 0.12f) % Mathf.Tau;
        _catFace!.SetShaderParameter("body", way);
        _catFace.SetShaderParameter("there", shine);
        _catFace.SetShaderParameter("turn", _catTurn);
    }

    private MeshInstance3D Heaven(string name, ShaderMaterial paint)
    {
        var dome = new MeshInstance3D
        {
            Name = name, Mesh = new BoxMesh { Size = Vector3.One * 20f, Material = paint }, Layers = Scenes.ScenePage.Sky,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true, ExtraCullMargin = 16384,
            CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f)
        };
        _domes[0].GetParent<Node3D>().AddChild(dome);
        return dome;
    }

    private void ShowCatSky(float dt)
    {
        if (!_catSkyCalled && _catSky == null || _domes[0] == null) return;
        var tone = Sky switch { SkyType.Sunset => new Vector3(1.05f, 0.80f, 0.62f), SkyType.Night => new Vector3(0.34f, 0.40f, 0.62f), SkyType.Rainy => new Vector3(0.62f, 0.64f, 0.72f), _ => Vector3.One };
        if (_catSky == null)
        {
            _catSkyFace = new ShaderMaterial { ResourceName = "WetCatSky", Shader = GD.Load<Shader>("res://src/World/WetCatSky.gdshader"), RenderPriority = -112 };
            _catSkyFace.SetShaderParameter("picture", GD.Load<Texture2D>("res://src/World/WetCatSky.jpg"));
            _catSky = Heaven("WetCatSky", _catSkyFace);
            _catSkyTone = tone;
        }
        _catSkyTone = _catJump > 0f ? tone : _catSkyTone.Lerp(tone, 1f - Mathf.Exp(-dt * 1.5f));
        _catSky.Visible = _catSkyCalled && !_fromAbove;
        _catSkyFace!.SetShaderParameter("there", 1f);
        _catSkyFace.SetShaderParameter("tone", _catSkyTone + new Vector3(0.60f, 0.62f, 0.75f) * (_weather.Flash * _weather.Storm));
    }

    private void Meow()
    {
        bool sun = _catMeowed != _catCalled, sky = _catSkyMeowed != _catSkyCalled;
        (_catMeowed, _catSkyMeowed) = (_catCalled, _catSkyCalled);
        if (!_playing || !sun && !sky) return;
        if (IsInstanceValid(_meow)) _meow!.QueueFree();
        LastMeow = sky ? "WetCatSky" : "WetCat";
        _meow = SpiderBrowser.Story.Mixer.Join(new AudioStreamPlayer
        {
            Name = "Meow", Stream = GD.Load<AudioStream>($"res://src/World/{LastMeow}.wav"), Bus = SpiderBrowser.Story.Mixer.For("AMBIENT"),
            VolumeLinear = Mathf.Max(_effectsGain * (sky ? 1.4f : 0.75f), 0.00001f)
        });
        var player = _meow;
        player.Finished += player.QueueFree;
        AddChild(player);
        player.Play();
        if (!sky) return;
        ReadyWeatherSounds();
        _weatherSounds?.Clap(0f, 2f);
        _weatherSounds?.Clap(2.2f, 1.6f);
    }

    private static Vector3 DaySun()
    {
        var way = CityLamps.Lit?.SunOf(SkyType.Day)?.Normalized() ?? new Vector3(0.6f, 0.6f, 0.5f);
        var flat = new Vector3(way.X, 0f, way.Z);
        flat = flat.LengthSquared() < 0.0001f ? Vector3.Right : flat.Normalized();
        float height = Mathf.Clamp(way.Y, CatHeight, 0.62f);
        return flat * Mathf.Sqrt(1f - height * height) + Vector3.Up * height;
    }
}
