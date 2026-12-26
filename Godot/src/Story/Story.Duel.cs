using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const int Waypoint = 4, Preparing = 216, StormWon = 221, GateCell = 12, LostCell = 4, StartedCell = 3, CourseCell = 10, MarkersFrom = 18, TouchedField = 9, TrickedField = 26;
    private const float Beyond = 99f;
    private const int AskEvery = 20;
    private int _asks;
    private ScriptInstance? _last;
    private Course? _duel;
    private int _run, _ownGate, _winner;
    private readonly Dictionary<int, int> _mateGates = [];
    private bool _gone, _settled, _mateWon, _conceded;

    private bool OnStorm => On("LM_STORM_RACES");
    private bool Racing => OnStorm || On("TRICK_RACE");
    internal bool Duelling => _duel != null;
    internal Course? Duel => _duel;
    internal int GateOf(int number) => number == 0 ? _ownGate : _mateGates.GetValueOrDefault(number);
    public int[] Standings() => [_ownGate, _mateGates.Values.DefaultIfEmpty(0).First(), _settled ? 1 : 0, _mateWon ? 1 : 0];

    private float Shared(int cell) => BitConverter.Int32BitsToSingle(_machine.Shared.Cells[cell]);
    private int[]? RaceCells => _missions.Current?.Module is { } module && module.Statics.TryGetValue(module.File.Global, out var cells) && cells.Length > GateCell ? cells : null;

    private void AdvanceDuel()
    {
        if (!Racing || !_city.Mates.Any() || _city.Tokens is not { } tokens)
        {
            if (_duel != null) SayDuel(_duel = null);
            return;
        }
        if (_trackers.LastOrDefault(t => t is { Gone: false, Icon: Waypoint, Target.Valid: true }) is { } mark)
        {
            var place = GameSpace.ToGodot(mark.Target.Place);
            int gate = _duel == null ? 0 : TokenGame.GateAt(_duel, place);
            if (_duel == null || gate == 0 && _ownGate > 0)
            {
                _duel ??= tokens.CourseFrom(place, OnStorm);
                if (_duel == null) return;
                _run = (_run + 1) % 250;
                (_ownGate, _winner, _gone, _settled, _mateWon, _conceded) = (0, 0, false, false, false, false);
                _mateGates.Clear();
                _asks = 0;
                SayDuel(_duel);
            }
            else if (gate > _ownGate) _ownGate = gate;
        }
        if (_duel == null) return;
        if (!_gone && Shared(Preparing) == 0f && _hero.Player is { Frozen: false } && !SpiderMan.Deaf && (OnStorm || RaceCells is { } cells && BitConverter.Int32BitsToSingle(cells[StartedCell]) == 1f))
        {
            _gone = true;
            SayDuel(_duel);
        }
        if (_mateWon && !_conceded) _conceded = Concede();
        if (_settled || !_mateWon && !Won()) return;
        _settled = true;
        _city.Crown(_mateWon ? _winner : 0);
    }

    private bool Won()
    {
        if (OnStorm) return Shared(StormWon) == 1f;
        return _gone && RaceCells is { } cells && BitConverter.Int32BitsToSingle(cells[LostCell]) == 0f && BitConverter.Int32BitsToSingle(cells[GateCell]) >= _duel!.Gates.Length;
    }

    private bool Concede()
    {
        if (_missions.Current?.Module is not { } module) return true;
        if (OnStorm)
        {
            if (Shared(StormWon) == 1f) return true;
            if (_asks++ == 0) _machine.Invoke(module, "win_js_race(debug_menu_entry)", 0);
            if (_asks % AskEvery != 0) return false;
            foreach (var trigger in _triggers.Where(t => t is { Gone: false, Active: true } && t.Owner == module && TokenGame.GateAt(_duel!, GameSpace.ToGodot(t.Middle)) == _ownGate).ToArray())
            {
                trigger.Last = _hero;
                _machine.Raise("trigger::ENTER", trigger);
            }
            return false;
        }
        if (RaceCells is not { } cells || cells[LostCell] != 0) return true;
        float at = BitConverter.Int32BitsToSingle(cells[GateCell]);
        if (at > Beyond) return true;
        if (at < Beyond)
        {
            int slot = MarkersFrom + (int)at;
            _last = _machine.ThingOf(cells[CourseCell]) is ScriptInstance course && slot < course.Fields.Length ? _machine.ThingOf(course.Fields[slot]) as ScriptInstance : null;
            cells[GateCell] = BitConverter.SingleToInt32Bits(Beyond);
        }
        if (_last is not { } marker || marker.Fields.Length <= TrickedField) return false;
        marker.Fields[TouchedField] = marker.Fields[TrickedField] = BitConverter.SingleToInt32Bits(1f);
        return false;
    }

    internal void MatePassed(int who, int run, int gate)
    {
        if (_duel == null || run != _run || _settled) return;
        int now = _mateGates[who] = Math.Clamp(gate, GateOf(who), _duel.Gates.Length);
        if (now == _duel.Gates.Length && !_mateWon) (_mateWon, _winner) = (true, who);
    }

    private void SayDuel(Course? race, int? whom = null)
    {
        void Say(BinaryWriter to)
        {
            to.Write((short)(race?.Id ?? -1));
            to.Write(race?.Storm == true);
            to.Write((byte)_run);
            to.Write(_gone);
        }
        if (whom is { } one) _city.Out?.AddTo(one, News.Duel, Say);
        else _city.Out?.Add(News.Duel, Say);
    }
}
