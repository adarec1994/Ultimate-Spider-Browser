using Godot;
using System;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const double Swing = 1500.0;
    private static readonly NodePath SunPath = "Sun";
    private static readonly StringName TurnSlot = "usm_turn", GlassSlot = "usm_turn_glass", FarSlot = "usm_turn_far";
    private static readonly StringName ComingSlot = "coming", HorizonSlot = "horizon", MirroredSlot = "mirrored";
    private StylizedSky? _movingSky;
    private (Basis Pose, float Opacity)? _stillSun;
    private float _hour = 11f;
    private SkyType _shownSky;
    private SkyType? _asked, _told;
    private double _askedFor, _swing;
    private bool _flowing, _byHand;
    private Vector3 _turn = Vector3.One, _turnGlass = Vector3.One, _turnFar = Vector3.One;
    private float _turned = 1f, _turning = 3f;
    private Node3D? _oldSea;
    private ShaderMaterial? _oldWater;

    internal bool DynamicSky { get; set; }
    internal float DayLength { get; set; }

    internal SkyType? ChosenHour { get; set; }
    private bool _holding;
    private SkyType? HeldHour => _catSkyCalled && !Visiting ? SkyType.Night : ChosenHour;
    private bool Holds => HeldHour != null && !Visiting && Story is not { MustAbort: true };

    private void HoldHour()
    {
        bool holds = Holds;
        if (holds)
        {
            if (!_holding && (_told == null || DynamicSky && DayLength > 0f)) _told = Sky;
            Sky = HeldHour!.Value;
        }
        else if (_holding && _told is { } own) Sky = own;
        _holding = holds;
    }

    private bool Flows => HeldHour == null && DynamicSky && DayLength > 0f && !Engine.IsEditorHint();
    private bool Engaged => Story is { } story && (story.Missions.Active || story.Missions.Loading || !story.MayLookDown);

    private static float HourOf(SkyType sky) => sky switch { SkyType.Sunset => 18.3f, SkyType.Night => 22.5f, SkyType.Rainy => 12f, _ => 11f };
    private static SkyType SkyAt(float hour) => hour switch { < 5.3f or >= 19.4f => SkyType.Night, < 7.3f or >= 17.3f => SkyType.Sunset, _ => SkyType.Day };

    internal void SetTimeOfDay(SkyType sky, bool openCity = false)
    {
        _told = sky;
        if (Flows && openCity || Holds) return;
        (_asked, _askedFor, _byHand) = (sky, 0, false);
        Sky = sky;
        Rain = RainMode.FollowSky;
    }

    private void UpdateHour(double delta)
    {
        _swing += delta;
        if (!Flows)
        {
            if (_flowing) Sky = _told ?? Sky;
            if (Sky != _shownSky) _swing = 0;
            (_flowing, _shownSky) = (false, Sky);
            return;
        }
        if (!_flowing)
        {
            _flowing = true;
            (_asked, _askedFor) = (Sky, 0);
        }
        else if (Sky != _shownSky && _asked != Sky) (_asked, _askedFor, _byHand) = (Sky, 0, Sky == SkyType.Rainy);
        if (_asked is { } wanted)
        {
            if (_askedFor == 0)
            {
                _swing = 0;
                if (wanted != SkyType.Rainy) _hour = HourOf(wanted);
            }
            _askedFor += delta;
            Sky = wanted;
            if (!_byHand && _askedFor > 2 && !Engaged) _asked = null;
        }
        else
        {
            float pace = _hour is < 4.7f or > 20.3f ? 1.7f : 0.85f;
            _hour = (_hour + (float)delta * pace * 24f / (DayLength * 60f)) % 24f;
            Sky = SkyAt(_hour);
        }
        _shownSky = Sky;
    }

    private void UpdateSky(double delta)
    {
        if (_cityAssets == null) return;
        if (Engine.IsEditorHint())
        {
            if (_sunned?.Sky != Sky) PaintedLight.Show(true, _cityAssets.Materials.SkyIndex, Sky is SkyType.Day or SkyType.Sunset);
            _sunned = (Sky, true, true, false);
            return;
        }
        var sun = GetNodeOrNull<DirectionalLight3D>(SunPath);
        if (!DynamicSky)
        {
            if (_movingSky == null)
            {
                if (sun == null) return;
                if (_sunned != (Sky, PaintedCity, sun.ShadowEnabled, _within)) PlaceSun(sun);
                sun.ShadowOpacity = _sunOpacity * (_within ? 1f : 1f - 0.65f * _weather.Veil);
                return;
            }
            ForgetSky();
            _sunned = null;
            if (CityLamps.Lit is { } lamps) lamps.Turned = null;
            if (sun != null && _stillSun is { } still) (sun.Basis, sun.ShadowOpacity) = still;
            ShowDomes();
            Haze(null);
            return;
        }
        float hour = _hour;
        if (!Flows || _asked != null)
            hour = (Flows ? _hour : HourOf(Sky)) + (Sky switch { SkyType.Sunset => 0.3f, SkyType.Rainy => 0f, _ => 1.4f }) * (float)Math.Sin(_swing * Math.Tau / Swing);
        bool cut = _catJump > 0f || Story is { MayLookDown: false }, fresh = _movingSky == null;
        if (_movingSky == null)
        {
            _movingSky = new StylizedSky(_domes[0].GetParent<Node3D>(), hour, Sky == SkyType.Rainy);
            if (sun != null) _stillSun ??= (sun.Basis, sun.ShadowOpacity);
            ShowDomes();
        }
        var before = _movingSky.Horizon;
        _movingSky.Veiled = _weather.Veil;
        _movingSky.Step(delta, hour, Sky == SkyType.Rainy, cut);
        if (fresh || before != _movingSky.Horizon) Haze(_movingSky.Horizon);
        if (_turned < 1f || fresh) Turn(cut ? 1f : _turned + (float)delta / _turning);
        if (CityLamps.Lit is { } lit) (lit.Turned, lit.Sunward, lit.Dark) = (_movingSky.ToLight, _movingSky.ToLight, sun?.ShadowEnabled == true ? PaintedLight.Shade * _movingSky.ShadowOpacity : 0f);
        if (sun == null) return;
        if (_within)
        {
            if (_sunned != (Sky, PaintedCity, sun.ShadowEnabled, true)) PlaceSun(sun);
            return;
        }
        if (fresh || _sunned != null)
        {
            _sunned = null;
            PaintedLight.Show(false, _cityAssets.Materials.SkyIndex);
            sun.ShadowCasterMask = uint.MaxValue;
        }
        sun.Basis = Basis.LookingAt(-_movingSky.ToLight, Vector3.Up);
        sun.ShadowOpacity = _movingSky.ShadowOpacity;
    }

    internal bool PaintedCity { get; set; } = true;
    private float _sunOpacity = 1f;
    private (SkyType Sky, bool Painted, bool Shadows, bool Within)? _sunned;

    private void PlaceSun(DirectionalLight3D sun)
    {
        if (CityLamps.Lit is not { } lamps || (lamps.SunOf(Sky) ?? lamps.SunOf(SkyType.Day)) is not { } way) return;
        _sunned = (Sky, PaintedCity, sun.ShadowEnabled, _within);
        bool painted = PaintedCity || _within, shines = lamps.SunOf(Sky) != null, above = painted && (_within || !shines);
        var (pose, opacity) = _stillSun ??= (sun.Basis, sun.ShadowOpacity);
        PaintedLight.Show(painted, _cityAssets!.Materials.SkyIndex, sun.ShadowEnabled, above);
        way = way.Normalized();
        if (painted) way = above ? PaintedLight.Above(way) : PaintedLight.Falls(way);
        else
        {
            var flat = new Vector3(way.X, 0f, way.Z).Normalized();
            float height = Math.Clamp(pose.Z.Normalized().Y, 0f, 0.99f);
            way = flat * MathF.Sqrt(1f - height * height) + Vector3.Up * height;
        }
        sun.Basis = Basis.LookingAt(-way, Vector3.Up);
        sun.ShadowOpacity = _sunOpacity = painted ? 1f : opacity;
        sun.ShadowCasterMask = above ? PaintedLight.Casts : uint.MaxValue;
        if (_movingSky == null) (lamps.Sunward, lamps.Dark) = (way, shines && !above && sun.ShadowEnabled ? PaintedLight.Shade : 0f);
    }

    private void TurnFrom((Vector3 Near, Vector3 Glass, Vector3 Far) old)
    {
        if (_movingSky == null || _cityAssets == null) return;
        var (near, glass, far) = _cityAssets.Materials.Strength();
        Vector3 Ratio(Vector3 a, Vector3 b) => (a / b.Max(Vector3.One * 0.01f)).Clamp(Vector3.One * 0.15f, Vector3.One * 6f);
        Vector3 Now(Vector3 turn) => Vector3.One.Lerp(turn, 1f - Mathf.SmoothStep(0f, 1f, _turned));
        (_turn, _turnGlass, _turnFar) = (Ratio(old.Near * Now(_turn), near), Ratio(old.Glass * Now(_turnGlass), glass), Ratio(old.Far * Now(_turnFar), far));
        _turning = Flows && _asked == null ? DayLength * 60f / 40f : 3f;
        Turn(0f);
    }

    private void Turn(float to)
    {
        _turned = MathF.Min(1f, to);
        float t = 1f - Mathf.SmoothStep(0f, 1f, _turned);
        RenderingServer.GlobalShaderParameterSet(TurnSlot, Vector3.One.Lerp(_turn, t));
        RenderingServer.GlobalShaderParameterSet(GlassSlot, Vector3.One.Lerp(_turnGlass, t));
        RenderingServer.GlobalShaderParameterSet(FarSlot, Vector3.One.Lerp(_turnFar, t));
        _sea?.SetShaderParameter(ComingSlot, 1f - t);
        if (_turned >= 1f) ForgetSea();
    }

    private void KeepSea()
    {
        ForgetSea();
        if (_movingSky == null || _sea == null) return;
        var water = GetNode<Node3D>("Water");
        if (water.GetChildCount() == 0 || water.GetChild(water.GetChildCount() - 1) is not Node3D mounted || mounted.GetChildCount() == 0 || mounted.GetChild(0) is not MeshInstance3D now) return;
        _oldWater = (ShaderMaterial)_sea.Duplicate();
        _oldWater.RenderPriority = _sea.RenderPriority - 1;
        _oldWater.SetShaderParameter(ComingSlot, 1f);
        var old = (MeshInstance3D)now.Duplicate();
        old.Name = "OldSea";
        old.MaterialOverride = _oldWater;
        mounted.AddChild(old);
        _oldSea = old;
    }

    private void ForgetSea()
    {
        if (_oldSea != null && IsInstanceValid(_oldSea)) _oldSea.QueueFree();
        (_oldSea, _oldWater) = (null, null);
    }

    private void ShowDomes()
    {
        for (int i = 0; i < Times.Length; ++i) _domes[i].Visible = Times[i] == Sky && _movingSky == null;
    }

    private void Haze(Vector3? color)
    {
        _cityAssets!.Materials.Haze(color);
        Tint(_sea);
        Tint(_oldWater);

        void Tint(ShaderMaterial? water)
        {
            water?.SetShaderParameter(HorizonSlot, _cityAssets.Materials.Horizon);
            water?.SetShaderParameter(MirroredSlot, _movingSky?.Water ?? Vector3.Zero);
        }
    }

    private void ForgetSky()
    {
        _movingSky?.Leave();
        _movingSky = null;
        Turn(1f);
    }
}
