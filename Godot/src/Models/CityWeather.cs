using Godot;
using System;

namespace SpiderBrowser.Models;

internal enum Weather : byte { Clear, Rain, Storm, Fog, Snow }

internal sealed class CityWeather
{
    private readonly record struct Mood(Vector3 Gloom, Vector3 Mist, float Thick, Vector3 High, Vector3 Low, float Cover, Vector2 Wind);

    private const int Kinds = 5;
    private const float Rolls = 11f, Clears = 9f, Settles = 80f, Melts = 55f, Soaks = 14f, Dries = 40f;
    private static readonly Mood[] Moods =
    [
        new(Vector3.One, Vector3.Zero, 0f, Vector3.Zero, Vector3.Zero, 0f, Vector2.Zero),
        new(new(0.70f, 0.66f, 0.83f), new(0.47f, 0.45f, 0.57f), 0.0014f, new(0.56f, 0.53f, 0.68f), new(0.34f, 0.31f, 0.45f), 1f, new(1.2f, 0.4f)),
        new(new(0.60f, 0.55f, 0.75f), new(0.31f, 0.28f, 0.42f), 0.0021f, new(0.40f, 0.36f, 0.53f), new(0.19f, 0.16f, 0.29f), 1f, new(6.5f, 2.2f)),
        new(new(0.90f, 0.91f, 0.95f), new(0.74f, 0.77f, 0.83f), 0.0092f, new(0.78f, 0.81f, 0.87f), new(0.66f, 0.69f, 0.77f), 0.8f, new(0.3f, 0.1f)),
        new(new(0.88f, 0.92f, 1.00f), new(0.76f, 0.80f, 0.90f), 0.0050f, new(0.84f, 0.87f, 0.95f), new(0.64f, 0.68f, 0.80f), 1f, new(1.1f, 0.5f))
    ];

    private readonly Random _dice = new();
    private readonly float[] _share = new float[Kinds];
    private Vector3 _light = Vector3.One;
    private float _easing = 1f;
    private float _left = -1f, _strike = 4f, _flash = 9f;
    private bool _drawn, _fresh = true;

    internal Weather Now { get; private set; }
    internal float Rain => Math.Min(1f, _share[(int)Weather.Rain] * 0.75f + _share[(int)Weather.Storm]);
    internal float Storm => _share[(int)Weather.Storm];
    internal float Fog => _share[(int)Weather.Fog];
    internal float Snow => _share[(int)Weather.Snow];
    internal float Cover { get; private set; }
    internal float Wet { get; private set; }
    internal float Veil { get; private set; }
    internal float Flash => _flash < 0.09f ? 1f : _flash < 0.14f ? 0.2f : MathF.Max(0f, 0.8f - (_flash - 0.14f) / 0.4f);
    internal Vector2 Wind { get; private set; }
    internal Vector3 High { get; private set; }
    internal Vector3 Low { get; private set; }
    internal Vector3 Light => _light;
    internal Vector4 Mist { get; private set; }
    internal bool Shows => _drawn;
    internal Action? Strikes;

    internal static Vector3 LightOf(CityWorld.SkyType sky) => sky switch
    {
        CityWorld.SkyType.Night => new(0.25f, 0.27f, 0.42f),
        CityWorld.SkyType.Rainy => new(0.50f, 0.45f, 0.64f),
        CityWorld.SkyType.Sunset => new(0.98f, 0.78f, 0.68f),
        _ => Vector3.One
    };

    private static float Eased(CityWorld.SkyType sky) => sky switch { CityWorld.SkyType.Night => 0.3f, CityWorld.SkyType.Rainy => 0.15f, CityWorld.SkyType.Sunset => 0.8f, _ => 1f };

    private float Between(float least, float most) => least + (most - least) * _dice.NextSingle();

    private void Turn(bool dark)
    {
        var last = Now;
        float draw = _dice.NextSingle();
        if (Now != Weather.Clear && draw < 0.7f) Now = Weather.Clear;
        else if (Now == Weather.Clear && !_fresh && draw < 0.15f) Now = Weather.Clear;
        else
        {
            draw = _dice.NextSingle();
            Now = dark ? draw < 0.6f ? Weather.Rain : Weather.Storm : draw switch { < 0.32f => Weather.Rain, < 0.52f => Weather.Storm, < 0.76f => Weather.Fog, _ => Weather.Snow };
            if (Now == last) Now = last switch { Weather.Rain => Weather.Storm, Weather.Storm => Weather.Rain, _ => Weather.Clear };
        }
        _fresh = false;
        _left = Now switch { Weather.Clear => Between(100f, 300f), Weather.Storm => Between(90f, 210f), _ => Between(120f, 280f) };
    }

    internal void Step(float dt, int choice, Weather? told, bool may, bool cut, CityWorld.SkyType sky)
    {
        if (told is { } same) Now = same;
        else if (choice <= 0)
        {
            (Now, _left, _fresh) = (Weather.Clear, -1f, true);
        }
        else if (choice > 1) (Now, _left) = ((Weather)Math.Min(choice - 1, Kinds - 1), -1f);
        else if (may)
        {
            if (_left < 0f) (Now, _left) = (_fresh ? Weather.Clear : Now, Between(15f, 45f));
            else if ((_left -= dt) <= 0f) Turn(sky == CityWorld.SkyType.Rainy);
        }
        Weather wanted = may ? Now : Weather.Clear;
        for (int i = 1; i < Kinds; ++i)
            _share[i] = cut ? 0f : Mathf.MoveToward(_share[i], i == (int)wanted ? 1f : 0f, dt / (i == (int)wanted ? Rolls : Clears));
        Cover = cut || told == null && choice <= 0 && Snow <= 0f && Cover < 0.02f ? 0f : Mathf.MoveToward(Cover, Snow > 0.35f ? 1f : 0f, dt / (Snow > 0.35f ? Settles : Rain > 0.2f ? Melts * 0.5f : Melts));
        Wet = cut ? 0f : Mathf.MoveToward(Wet, Rain > 0.15f ? 1f : 0f, dt / (Rain > 0.15f ? Soaks : Dries));
        _light = _light.Lerp(LightOf(sky), 1f - MathF.Exp(-1.2f * dt));
        _easing = Mathf.Lerp(_easing, Eased(sky), 1f - MathF.Exp(-1.2f * dt));
        Mix();
        Thunder(dt);
        _drawn = Veil > 0f || Cover > 0f || Wet > 0f;
    }

    internal void Be(Weather now) => Now = now;

    internal void Settle(CityWorld.SkyType sky)
    {
        for (int i = 1; i < Kinds; ++i) _share[i] = i == (int)Now ? 1f : 0f;
        (Cover, Wet, _light, _easing) = (Now == Weather.Snow ? 1f : 0f, Rain > 0f ? 1f : 0f, LightOf(sky), Eased(sky));
        Mix();
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private void Mix()
    {
        Vector3 gloom = Vector3.One, tone = Vector3.Zero, high = Vector3.Zero, low = Vector3.Zero;
        float thick = 0f, all = 0f, veil = 0f;
        var wind = Vector2.Zero;
        for (int i = 1; i < Kinds; ++i)
        {
            float share = Ease(_share[i]);
            if (share <= 0f) continue;
            var mood = Moods[i];
            gloom *= Vector3.One.Lerp(mood.Gloom, share * _easing);
            (thick, tone) = (thick + share * mood.Thick, tone + mood.Mist * (share * mood.Thick));
            (high, low, all) = (high + mood.High * share, low + mood.Low * share, all + share);
            veil = 1f - (1f - veil) * (1f - share * mood.Cover);
            wind += mood.Wind * share;
        }
        (Gloom, Veil, Wind) = (gloom, veil, wind);
        if (all > 0f) (High, Low) = (high / all * _light, low / all * _light);
        tone = thick > 0f ? tone / thick * _light : Vector3.Zero;
        Mist = new Vector4(tone.X, tone.Y, tone.Z, thick);
    }

    internal Vector3 Gloom { get; private set; } = Vector3.One;

    private void Thunder(float dt)
    {
        _flash += dt;
        if (Storm < 0.6f) return;
        if ((_strike -= dt) > 0f) return;
        _strike = MathF.Max(2.5f, Between(1f, 15f));
        Strike();
    }

    internal void Strike()
    {
        _flash = 0f;
        Strikes?.Invoke();
    }

    internal float Roll(float least, float most) => Between(least, most);
    internal int Roll(int count) => _dice.Next(count);
}
