using Godot;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private const float Settles = 12f, SameGate = 3f, Beside = 6f;
    private int _mateGate, _duel = -1;
    private bool _told, _go;
    private float _waits;
    private bool? _champion;

    internal bool Duelling => _duel >= 0;
    internal Vector3? DuelGate => Duelling && _race is { } race ? race.Gates[Math.Min(_gate, race.Gates.Length - 1)].Center : null;
    public int MateGate => _mateGate;

    internal Course? CourseFrom(Vector3 gate, bool storm) =>
        (storm ? _storm : _tricks).Values.Where(c => c.Gates[0].Center.DistanceTo(gate) <= SameGate).MinBy(c => c.Gates[0].Center.DistanceTo(gate));

    internal static int GateAt(Course race, Vector3 place) => Array.FindIndex(race.Gates, g => g.Center.DistanceTo(place) <= SameGate);

    internal static float Along(Course race, int gate, Vector3 place)
    {
        if (gate >= race.Gates.Length) return 1f;
        Vector3 from = gate == 0 ? race.Spawn : race.Gates[gate - 1].Center, way = race.Gates[gate].Center - from;
        float part = way.IsZeroApprox() ? 0f : Math.Clamp((place - from).Dot(way) / way.LengthSquared(), 0f, 0.98f);
        return Math.Clamp((gate + part) / race.Gates.Length, 0f, 1f);
    }

    private float Racer(Course race, int who)
    {
        if (_shared?.Partner is not { Shown: true } ally) return (float)_gate / race.Gates.Length;
        return who == 0 ? Along(race, _gate, Center) : Along(race, _mateGate, ally.Place);
    }

    internal void MatePassed(int run, int gate)
    {
        if (_race is not { } race || _result || run != _races % 250) return;
        _mateGate = Math.Clamp(gate, _mateGate, race.Gates.Length);
        if (_mateGate < race.Gates.Length) return;
        _champion = true;
        Finish(true);
    }

    internal void LearnDuel(BinaryReader from)
    {
        if (!Follows) return;
        int id = from.ReadInt16();
        bool storm = from.ReadBoolean();
        int run = from.ReadByte();
        bool go = from.ReadBoolean();
        var race = id < 0 ? null : (storm ? _storm : _tricks).GetValueOrDefault(id);
        if (race == null)
        {
            StopRace();
            return;
        }
        if (_race != race || _duel != run)
        {
            ClearMarkers();
            (_near, _tracked) = (null, null);
            (_race, _duel, _gate, _mateGate, _go, _waits) = (race, run, 0, 0, false, Settles);
            (_result, _jumped, _countdown, _elapsed) = (false, false, 0f, 0f);
            if (_hero.GlobalPosition.DistanceTo(race.Spawn) > Beside) _hero.RaceStart(race.Spawn + (race.Gates[0].Center - race.Spawn).Cross(Vector3.Up).Normalized() * 1.5f, race.Gates[0].Center);
            _hero.RaceLocked = true;
            _previous = Center;
            Refresh();
            ShowGate();
        }
        if (go) Release();
    }

    private void Release()
    {
        if (_go) return;
        _go = true;
        _hero.RaceLocked = false;
    }

    private void RunOn(Course race, float dt)
    {
        var here = Center;
        var last = here.DistanceSquaredTo(_previous) > 100f ? here : _previous;
        _previous = here;
        if (Duelling && !_go && (_waits -= dt) <= 0f) Release();
        if (Duelling && !_go || _gate >= race.Gates.Length || !Passed(race.Gates[_gate], last, here, _hero)) return;
        _jumped = false;
        Burst(here, Guest ? WebPink : GateColor(race.Gates[_gate].Kind));
        if (_checkpoint.Stream != null) _checkpoint.Play();
        _shared?.Report(Duelling ? _duel : _races % 250, ++_gate);
        if (_gate < race.Gates.Length) ShowGate();
        else if (_marker != null)
        {
            _marker.QueueFree();
            _marker = null;
        }
    }
}
