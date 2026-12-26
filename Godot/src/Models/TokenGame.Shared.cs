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
    internal const byte Paces = 22;
    private const float Nearby = 60f, Aside = 1.3f;
    private byte[] _toldSites = [], _toldRace = [];
    private Vector3? _mateBefore;
    private CityWorld? _shared;
    internal bool Follows { get; private set; }

    private SpiderMan? Mate => _shared?.Mate;

    internal void Share(CityWorld? city)
    {
        bool followed = Follows;
        (_shared, Follows) = (city, city is { Visiting: true });
        (_mateBefore, _inside) = (null, null);
        Introduce();
        if (!followed && !Follows) return;
        StopRace();
        _near = null;
        Refresh();
    }

    internal void Introduce() => (_toldSites, _toldRace) = ([], []);

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var to = new MemoryStream();
        using var writer = new BinaryWriter(to);
        write(writer);
        return to.ToArray();
    }

    internal void Depict(Frames frames, Outbox news)
    {
        byte[] sites = Bytes(to =>
        {
            foreach (int count in _counts) to.Write((ushort)count);
            to.Write((byte)_wins);
            to.Write((ushort)_sites.Length);
            for (int i = 0; i < _sites.Length; i += 8)
            {
                int bits = 0;
                for (int k = 0; k < 8 && i + k < _sites.Length; k++)
                    if (_sites[i + k].Icon.Visible) bits |= 1 << k;
                to.Write((byte)bits);
            }
        });
        if (!sites.AsSpan().SequenceEqual(_toldSites)) news.Add(News.Sites, to => to.Write(_toldSites = sites));
        byte[] race = Bytes(to =>
        {
            to.Write((short)(_race?.Id ?? -1));
            to.Write(_race?.Storm == true);
            to.Write(_champion == null ? (byte)0 : _champion == true ? (byte)2 : (byte)1);
            to.Write(_result);
            to.Write((byte)_grade);
            to.Write(_newBest);
            to.Write((byte)(_race == null ? 0 : _races % 250));
        });
        if (!race.AsSpan().SequenceEqual(_toldRace)) news.Add(News.Race, to => to.Write(_toldRace = race));
        if (_race == null) return;
        var pace = frames.Record(Paces);
        pace.Write(_elapsed);
        pace.Write(_countdown);
        pace.Write(_rivalDistance);
        pace.Write((byte)_gate);
        frames.Flush();
    }

    internal void Receive(BinaryReader from)
    {
        float elapsed = from.ReadSingle(), countdown = from.ReadSingle(), rival = from.ReadSingle();
        int ahead = from.ReadByte();
        if (_race is not { } race || _result || !float.IsFinite(elapsed + countdown + rival)) return;
        _mateGate = ahead;
        if (MathF.Abs(elapsed - _elapsed) > 0.3f) _elapsed = elapsed;
        if (MathF.Abs(countdown - _countdown) > 0.3f) _countdown = countdown;
        if (race.Storm && _rival != null && race.RivalSpeed > 0f && rival - _rivalDistance > 2f) AdvanceRival(race, (rival - _rivalDistance) / race.RivalSpeed);
    }

    internal void Learn(News news, BinaryReader from)
    {
        if (!Follows) return;
        if (news == News.Sites)
        {
            for (int i = 0; i < 3; i++) _counts[i] = from.ReadUInt16();
            _wins = from.ReadByte();
            int count = from.ReadUInt16();
            for (int i = 0; i < count; i += 8)
            {
                int bits = from.ReadByte();
                for (int k = 0; k < 8 && i + k < Math.Min(count, _sites.Length); k++)
                {
                    var site = _sites[i + k];
                    bool on = (bits & 1 << k) != 0;
                    if (site.Icon.Visible && !on && site.Pickup && _playing && site.Position.DistanceTo(Center) < Nearby)
                    {
                        if (_pickup.Stream != null) _pickup.Play();
                        Burst(site.Icon.Position, new Color("ffe580"));
                        (_category, _notice) = (site.Type, 1.5f);
                    }
                    site.Icon.Visible = on;
                }
            }
            return;
        }
        int id = from.ReadInt16();
        bool storm = from.ReadBoolean();
        byte winner = from.ReadByte();
        bool result = from.ReadBoolean();
        int grade = from.ReadByte();
        bool best = from.ReadBoolean();
        int number = from.ReadByte();
        var race = id < 0 ? null : (storm ? _storm : _tricks).GetValueOrDefault(id);
        if (race == null)
        {
            if (!Duelling) StopRace();
            return;
        }
        if (_race != race || number != _races)
        {
            Start(race);
            _races = number;
        }
        (_grade, _newBest) = (grade, best);
        if (!result || _result) return;
        _result = true;
        _champion = winner == 0 ? null : winner == 1;
        _hero.RaceLocked = true;
        _hero.ClearInput();
        ClearMarkers();
        if (grade > 0 && !_best.ContainsKey(id)) _best[id] = _elapsed;
    }

    internal void Ordered(string input, int site)
    {
        if (!_playing || Script != null) return;
        if (_race == null)
        {
            if (input == "accept" && _sites.FirstOrDefault(s => s.Id == site) is { Icon.Visible: true, Pickup: false } at && At(at) is { } race) Start(race);
        }
        else if (input == "cancel" || input == "decline" && _result) StopRace();
        else if (input == "retry" || input == "accept" && _result) Start(_race);
    }

    private void FollowOn(float dt)
    {
        var here = Center;
        if (_race == null) _previous = here;
        _notice = Math.Max(0f, _notice - dt);
        _angle = (_angle + Mathf.Tau * dt) % Mathf.Tau;
        _near = null;
        if (_race == null)
            foreach (var site in _sites)
            {
                if (!site.Icon.Visible || site.Icon.Position.DistanceSquaredTo(here) is var gap && gap > Turning * Turning) continue;
                site.Icon.Rotation = new Vector3(0f, _angle, 0f);
                if (!site.Pickup && gap <= Touch * Touch && _shared?.Echo == null) _near = site;
            }
        if (_race is not { } race || _result) return;
        if (Duelling)
        {
            RunOn(race, dt);
            return;
        }
        if (_countdown > 0f)
        {
            float old = _countdown;
            _countdown = Math.Max(0f, _countdown - dt);
            if ((int)Math.Ceiling(old) != (int)Math.Ceiling(_countdown) && _beep.Stream != null) _beep.Play();
            if (_countdown <= 0f) _hero.RaceLocked = false;
            return;
        }
        _elapsed += dt;
        if (race.Storm) AdvanceRival(race, dt);
        RunOn(race, dt);
    }

    private (Vector3 Last, Vector3 Here)? MateMoves()
    {
        if (Mate is not { } mate)
        {
            _mateBefore = null;
            return null;
        }
        var here = mate.GlobalPosition + Vector3.Up * 0.81f;
        var last = _mateBefore is { } before && before.DistanceSquaredTo(here) <= 400f ? before : here;
        _mateBefore = here;
        return (last, here);
    }
}
