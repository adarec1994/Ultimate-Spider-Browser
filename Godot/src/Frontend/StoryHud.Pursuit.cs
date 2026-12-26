using Godot;
using System;

namespace SpiderBrowser.Frontend;

public partial class StoryHud
{
    private const int MostPoints = 9999999;
    private const float HeatStep = 0.2f, CountRate = 4f;
    private static readonly Color ScoreColor = Color.Color8(200, 200, 200);
    private readonly Sheet _pursuit = new(), _tally = new();
    private int _counted, _points, _countedFrom, _heat;

    public bool ScoreShown
    {
        get => _tally.On;
        set
        {
            if (value == _tally.On) return;
            _tally.Panel ??= Panel("HIGHSCORETRACKING");
            _tally.On = value;
            if (value) (_counted, _points, _countedFrom) = (0, 0, 0);
        }
    }

    public float Score
    {
        get => _points;
        set
        {
            if (_tally.On && value is >= 0f and <= MostPoints && (int)value != _points) (_points, _countedFrom) = ((int)value, _counted);
        }
    }

    private void Count(float dt)
    {
        int step = Math.Max(1, (int)(dt * CountRate * Math.Abs(_points - _countedFrom)));
        _counted = _counted < _points ? Math.Min(_points, _counted + step) : Math.Max(_points, _counted - step);
        _pursuit.On = _story.Heat > 0;
        if (!_pursuit.On) return;
        _pursuit.Panel ??= Panel("MG_HOTPURSUIT_INDICATOR");
        _heat = _story.Heat - 1;
    }

    private void DrawPursuit(Transform2D page)
    {
        if (_pursuit.Shown) _pursuit.Panel!.Draw(this, page, 0, _pursuit.Time, "mg_hp_indicator_bar_use", MathF.Min(HeatStep * _heat, 1f));
        if (_tally.Shown) _tally.Panel!.Write(0, _tally.Time, (_, at, scale, alpha) => Text(_digits, page, $"{_counted}", at, scale.X, new Color(ScoreColor, alpha)));
    }
}
