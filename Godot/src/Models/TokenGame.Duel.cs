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
    private int _duel = -1;
    private readonly Dictionary<int, int> _mateGates = [];
    private bool _told, _go;
    private float _waits;
    private int? _champion;

    internal bool Duelling => _duel >= 0;
    internal Vector3? DuelGate => Duelling && _race is { } race ? race.Gates[Math.Min(_gate, race.Gates.Length - 1)].Center : null;
    public int MateGate => _mateGates.Values.DefaultIfEmpty(0).Max();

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

    private float Racer(Course race) => _shared?.PartnerShown == true ? Along(race, _gate, Center) : (float)_gate / race.Gates.Length;

    private (HeroRole Role, float At)[] Racers(Course race) => _shared == null ? [] : [.. _shared.Others.Select(a => (a.Role, Along(race, _mateGates.GetValueOrDefault(a.Number), a.Place)))];

    internal void MatePassed(int who, int run, int gate)
    {
        if (_race is not { } race || _result || run != _races % 250) return;
        int now = _mateGates[who] = Math.Clamp(gate, _mateGates.GetValueOrDefault(who), race.Gates.Length);
        if (now < race.Gates.Length) return;
        _champion = who;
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
            (_race, _duel, _gate, _go, _waits) = (race, run, 0, false, Settles);
            _mateGates.Clear();
            (_result, _jumped, _countdown, _elapsed) = (false, false, 0f, 0f);
            var target = race.Gates[0].Center;
            if (_hero.GlobalPosition.DistanceTo(race.Spawn) > Beside)
                _hero.RaceStart(race.Spawn + (target - race.Spawn).Cross(Vector3.Up).Normalized() * 1.5f, target);
            else
                _hero.FaceGate(target);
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
        Burst(here, Look?.Flare ?? GateColor(race.Gates[_gate].Kind));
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
