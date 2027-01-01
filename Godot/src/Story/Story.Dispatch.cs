using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const float FirstCall = 7f, NextCall = 16f, Nearby = 110f, Faraway = 620f, TooFar = 950f, Stale = 300f, Unheard = 20f;
    private Mission? _call;
    private float _quiet = FirstCall, _called, _blips;
    private bool _answers;

    internal Vector3? Calling => _call?.Place;
    internal int Rings => 4 + (int)(_blips * 4f) % 4;
    public string Call => _call?.Script ?? "";
    public bool Answering => _answers && _missions.Active;
    public Vector3 CallPlace => _call is { } call ? Models.GameSpace.ToGodot(call.Place) : Vector3.Zero;
    public void HurryCall() => _quiet = MathF.Min(_quiet, 0.1f);

    private void Dispatches(float step)
    {
        if (Echoes) return;
        if (_hero.Player is not Officer officer || Hunts)
        {
            (_call, _missions.Called, _quiet, _answers) = (null, false, FirstCall, false);
            return;
        }
        _blips = (_blips + step) % 1f;
        if (_missions.Active)
        {
            (_call, _quiet) = (null, NextCall);
            return;
        }
        if (_answers && !_missions.Loading)
        {
            (_answers, _missions.Called) = (false, false);
            officer.Radios(false);
        }
        if (_call is { } call)
        {
            _called += step;
            float gap = new Vector2(call.Place.X - _hero.Place.X, call.Place.Z - _hero.Place.Z).Length();
            if (gap <= Missions.Starts(call))
            {
                if (!_missions.Send(call)) return;
                (_call, _answers) = (null, true);
                return;
            }
            if (gap < TooFar && _called < Stale) return;
            (_call, _missions.Called, _quiet) = (null, false, Unheard);
            return;
        }
        if ((_quiet -= step) > 0f || _missions.Loading || _missions.Locked) return;
        _quiet = Unheard;
        if (_missions.Hear(Nearby, Faraway) is not { } found) return;
        (_call, _called, _missions.Called) = (found, 0f, true);
        int far = Mathf.RoundToInt(new Vector2(found.Place.X - _hero.Place.X, found.Place.Z - _hero.Place.Z).Length() / 10f) * 10;
        _city.Hud?.Say($"DISPATCH: {Missions.Words(found.Script)}, {far} M AWAY. FOLLOW THE ARROW.", 6f, own: true);
        officer.Radios(true);
    }
}
