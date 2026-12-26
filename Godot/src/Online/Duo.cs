using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Online;

internal sealed class Duo : IDisposable
{
    private const byte Posed = 1, Pictured = 2, Told = 3, Worded = 4;
    private const double Brisk = 1.0 / 20.0;
    private const double Beat = 1.0 / 30.0, Rest = 0.25, Late = 0.1, Lost = 10;
    private const int MostHeard = 12, Kept = 40;

    private readonly List<Pose> _poses = [];
    private readonly List<(uint Group, float Volume)> _heard = [];
    private readonly HashSet<Pose> _sounded = [];
    private readonly double _began = Now;
    private readonly Queue<(float When, News News, byte[] Body)> _news = [];
    private readonly List<byte[]> _pictures = [];
    private double _sent, _pictured, _told, _arrived = double.NegativeInfinity, _behind;
    private int _peer = -1;
    private bool _met;
    private Pose? _latest;
    private CityWorld? _shared;
    private byte _sky = byte.MaxValue;
    private bool _rains;
    private HeroSounds? _listened;
    private int _opened;

    internal Party Party { get; }
    internal event Action<string>? Joined, Left;
    internal ChatLog Chat { get; } = new();
    internal bool Paired => _peer >= 0;
    private string _peerName = "";

    internal static double Now => Time.GetTicksUsec() / 1e6;
    internal bool Alone => Party.State == OnlineState.Alone;
    internal bool Hosting => Party.State == OnlineState.Hosting;
    internal bool Visiting => Party.State == OnlineState.Joined;
    internal string Other => _peerName;

    internal Duo(string name)
    {
        Party = new Party(() => true) { PlayerName = name };
        Party.Hinted += Hinted;
        Party.Said += Said;
    }

    internal void Host(string title, Seen seen)
    {
        Party.Host(title, seen);
        if (seen != Seen.Lan) Router.Open(_opened = Party.Port);
    }

    internal void Leave()
    {
        CloseRouter();
        Party.Leave();
        Forget();
    }

    public void Dispose()
    {
        CloseRouter();
        Listen(null);
        Party.Dispose();
    }

    private void CloseRouter()
    {
        if (_opened != 0) Router.Close(_opened);
        _opened = 0;
    }

    private int Peer => Party.State switch
    {
        OnlineState.Joined => 0,
        OnlineState.Hosting => Party.Members.FirstOrDefault(m => m.Number != 0)?.Number ?? -1,
        _ => -1
    };

    private void Forget()
    {
        if (GodotObject.IsInstanceValid(_shared)) _shared!.Share(false);
        _shared = null;
        _poses.Clear();
        _sounded.Clear();
        _heard.Clear();
        _news.Clear();
        _pictures.Clear();
        _latest = null;
        (_arrived, _met, _sky) = (double.NegativeInfinity, false, byte.MaxValue);
    }

    private void Hinted(int from, byte[] message)
    {
        if (from == _peer && message is [Pictured, ..] && _pictures.Count < 400) _pictures.Add(message);
        if (from != _peer || message is not [Posed, ..]) return;
        Pose pose;
        try { pose = Pose.Read(message); }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException) { return; }
        double behind = Now - pose.Sent;
        bool fresh = _poses.Count == 0 || pose.Sent < _poses[^1].Sent || Now - _arrived > 2 || !pose.Here || !_poses[^1].Here;
        if (fresh)
        {
            _poses.Clear();
            _sounded.Clear();
            _behind = behind;
        }
        else _behind = behind < _behind ? behind : _behind + (behind - _behind) * 0.02;
        _arrived = Now;
        _poses.Add(pose);
        _latest = pose;
        if (_poses.Count <= Kept) return;
        _sounded.Remove(_poses[0]);
        _poses.RemoveAt(0);
    }

    private void Said(int from, byte[] message)
    {
        if (from == _peer && message is [Worded, ..])
        {
            Chat.Hear(_peerName, message, Now);
            return;
        }
        if (from != _peer || message is not [Told, _, _, _, _, ..]) return;
        float when = BitConverter.ToSingle(message, 1);
        if (!float.IsFinite(when)) return;
        foreach (var (news, body) in Outbox.Read(message)) _news.Enqueue((when, news, body));
    }

    private static void Try(Action does)
    {
        try { does(); }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            GD.PushWarning($"[Online] {e.Message}");
        }
    }

    private void Share(CityWorld city, bool playing, float dt)
    {
        float clock = (float)(Now - _began);
        double at = Now - _behind - Late;
        while (_news.TryPeek(out var next) && (Hosting || next.When <= at || next.News == News.Smite))
        {
            _news.Dequeue();
            Try(() =>
            {
                if (next.News == News.Smite) city.Urgent(next.News, next.Body);
                else city.Learn(next.News, next.Body);
            });
        }
        foreach (var picture in _pictures) Try(() => city.Life?.Receive(picture));
        _pictures.Clear();
        if (Visiting) city.Show((float)at, dt);
        else if (Now - _pictured >= (playing ? Brisk : Rest))
        {
            _pictured = Now;
            city.Depict(new Frames(Pictured, clock, message => Party.Hint(_peer, message)), clock);
        }
        if (Now - _told < Beat || city.Out == null) return;
        _told = Now;
        foreach (var message in city.Out.Take(Told, clock)) Party.Say(_peer, message);
    }

    internal bool Write(string text, string plays)
    {
        if (_peer < 0 || Chat.Write(Worded, Party.PlayerName, plays, text, Now) is not { } message) return false;
        Party.Say(_peer, message);
        return true;
    }

    internal void Update(CityWorld? city, bool inside, bool playing, float dt)
    {
        Party.Update(Now);
        Meet(city);
        inside &= city?.Visiting == Visiting;
        if (_peer < 0 || city is not { Loaded: true })
        {
            Listen(null);
            city?.FarewellPartner();
            city?.Share(false);
            return;
        }
        Send(city, inside, playing);
        Show(city, inside, dt);
        bool together = inside && _latest is { Here: true };
        if (_shared != city && city.Loaded && together)
        {
            if (Visiting) _news.Clear();
            city.Share(true);
            _shared = city;
        }
        if (_shared != city) return;
        (city.MateTitle, city.OwnTitle) = (_peerName, Party.PlayerName);
        Combat.Coop.On = together || Combat.Coop.On && inside;
        Share(city, playing, dt);
    }

    private void Meet(CityWorld? city)
    {
        int peer = Peer;
        if (peer == _peer) return;
        string before = _peerName;
        bool had = _peer >= 0;
        Forget();
        city?.Unrefuse();
        (_peer, _peerName) = (peer, peer < 0 ? "" : Party.Members.FirstOrDefault(m => m.Number == peer)?.Name ?? "");
        if (had) Left?.Invoke(before);
        if (peer >= 0) Joined?.Invoke(_peerName);
    }

    private void Listen(HeroSounds? to)
    {
        if (to == _listened) return;
        if (GodotObject.IsInstanceValid(_listened)) _listened!.Heard -= Note;
        _listened = to;
        if (to != null) to.Heard += Note;
        _heard.Clear();
    }

    private void Note(uint group, float volume)
    {
        if (_heard.Count < MostHeard) _heard.Add((group, volume));
    }

    private void Send(CityWorld city, bool inside, bool playing)
    {
        Listen(inside ? city.Hero?.Sounds : null);
        double wait = playing ? Beat : Rest;
        if (Now - _sent < wait) return;
        _sent = Math.Max(_sent + wait, Now - wait);
        float clock = (float)(Now - _began);
        var pose = inside ? city.Strike(clock, _heard) : new Pose { Sent = clock };
        _heard.Clear();
        Party.Hint(_peer, pose.Write(Posed));
    }

    private void Show(CityWorld city, bool inside, float dt)
    {
        if (_poses.Count == 0 || !_poses[^1].Here || Now - _arrived > Lost)
        {
            city.Partner?.Hide();
            return;
        }
        var last = _poses[^1];
        if (!city.Host(last.Role, last.Suit) || !inside || city.Partner is not { } ally) return;
        if (Visiting) Follow(city, last);
        double at = Now - _behind - Late;
        int next = _poses.FindIndex(p => p.Sent >= at);
        var (from, to) = next switch { -1 => (last, last), 0 => (_poses[0], _poses[0]), _ => (_poses[next - 1], _poses[next]) };
        float span = to.Sent - from.Sent;
        if (_latest is { Here: true } latest) ally.Know(latest);
        ally.Take(from, to, span > 0f ? (float)Math.Clamp((at - from.Sent) / span, 0, 1) : 1f, dt);
        foreach (var pose in _poses)
            if (pose.Sent <= at && pose.Sounds.Count > 0 && _sounded.Add(pose)) ally.Hear(pose);
        while (_poses.Count > 2 && _poses[1].Sent < at)
        {
            _sounded.Remove(_poses[0]);
            _poses.RemoveAt(0);
        }
    }

    private void Follow(CityWorld city, Pose host)
    {
        if (!_met)
        {
            _met = true;
            city.MeetAt(host.Place);
        }
        if (host.Sky == _sky && host.Rains == _rains) return;
        (_sky, _rains) = (host.Sky, host.Rains);
        city.MatchSky(host.Sky, host.Rains);
    }
}
