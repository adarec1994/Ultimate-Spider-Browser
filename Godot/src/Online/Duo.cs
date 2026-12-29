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
    private const byte Posed = 1, Pictured = 2, Told = 3, Worded = 4, Passed = 5, Casts = 6;
    private const double Brisk = 1.0 / 20.0;
    private const double Beat = 1.0 / 30.0, Rest = 0.25, Late = 0.1, Lost = 10, Patience = 1.5, Settles = 5;
    private const int MostHeard = 12, Kept = 40;
    private static readonly HeroRole[] Fiends = [HeroRole.Carnage, HeroRole.Agent];

    private sealed class Peer(int number)
    {
        public readonly int Number = number;
        public string Name = "";
        public readonly List<Pose> Poses = [];
        public readonly HashSet<Pose> Sounded = [];
        public readonly Queue<(float When, News News, byte[] Body)> News = [];
        public double Arrived = double.NegativeInfinity, Behind;
        public Pose? Latest;
        public bool Invited;
        public int? Cats;
        public bool Here => Latest is { Here: true };

        public void Take(Pose pose)
        {
            double behind = Now - pose.Sent;
            bool fresh = Poses.Count == 0 || pose.Sent < Poses[^1].Sent || Now - Arrived > 2 || !pose.Here || !Poses[^1].Here;
            if (fresh)
            {
                Poses.Clear();
                Sounded.Clear();
                Behind = behind;
            }
            else Behind = behind < Behind ? behind : Behind + (behind - Behind) * 0.02;
            Arrived = Now;
            Poses.Add(pose);
            Latest = pose;
            if (Poses.Count <= Kept) return;
            Sounded.Remove(Poses[0]);
            Poses.RemoveAt(0);
        }

        public void Forget()
        {
            Poses.Clear();
            Sounded.Clear();
            News.Clear();
            (Latest, Arrived, Invited) = (null, double.NegativeInfinity, false);
        }
    }

    private readonly List<Peer> _peers = [];
    private readonly List<(uint Group, float Volume)> _heard = [];
    private readonly double _began = Now;
    private readonly List<byte[]> _pictures = [];
    private double _sent, _pictured, _told, _asked;
    private bool _met;
    private CityWorld? _shared;
    private byte _sky = byte.MaxValue, _wished;
    private bool _rains;
    private HeroSounds? _listened;
    private int _opened;
    private double _suited = double.NegativeInfinity, _swapped;

    internal Party Party { get; }
    internal event Action<string>? Joined, Left;
    internal ChatLog Chat { get; } = new();
    internal bool Paired => _peers.Count > 0;

    internal static double Now => Time.GetTicksUsec() / 1e6;
    internal bool Alone => Party.State == OnlineState.Alone;
    internal bool Hosting => Party.State == OnlineState.Hosting;
    internal bool Visiting => Party.State == OnlineState.Joined;
    internal string Other => string.Join(" + ", _peers.Select(p => p.Name));
    internal HeroRole Part => Visiting && Given is var given and > 0 && given < HeroRole.All.Length && HeroRole.All[given].Joins ? HeroRole.All[given] : HeroRole.Gwen;
    private byte Given => Party.Members.FirstOrDefault(m => m.Number == Party.You)?.Plays ?? 0;
    private IEnumerable<Peer> Direct => _peers.Where(p => Hosting || p.Number == 0);

    internal static byte PartOf(HeroRole role) => (byte)Array.IndexOf(HeroRole.All, role);

    internal Duo(string name)
    {
        Party = new Party(() => true) { PlayerName = name, Parts = [.. HeroRole.All.Where(r => r.Joins).Select(PartOf)] };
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

    private Peer? PeerOf(int number) => _peers.Find(p => p.Number == number);

    private void Forget()
    {
        if (GodotObject.IsInstanceValid(_shared)) _shared!.Share(false);
        _shared = null;
        _heard.Clear();
        _pictures.Clear();
        foreach (var peer in _peers) peer.Forget();
        (_met, _sky) = (false, byte.MaxValue);
    }

    private static byte[] Pass(int from, byte[] message) => [Passed, (byte)from, (byte)(from >> 8), .. message];

    private (int From, byte[] Message) Opened(int from, byte[] message) =>
        Visiting && message is [Passed, var low, var high, _, ..] ? (low | high << 8, message[3..]) : (from, message);

    private void Hinted(int by, byte[] message)
    {
        if (by == 0 && Visiting && message is [Pictured, ..])
        {
            if (_pictures.Count < 400) _pictures.Add(message);
            return;
        }
        var (from, body) = Opened(by, message);
        if (body is not [Posed, ..] || PeerOf(from) is not { } peer) return;
        Pose pose;
        try { pose = Pose.Read(body); }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException) { return; }
        peer.Take(pose);
        if (!Hosting) return;
        foreach (var other in _peers)
            if (other != peer) Party.Hint(other.Number, Pass(from, body));
    }

    private void Said(int by, byte[] message)
    {
        var (from, body) = Opened(by, message);
        if (PeerOf(from) is not { } peer) return;
        if (body is [Worded, ..])
        {
            Chat.Hear(peer.Name, body, Now);
            if (!Hosting) return;
            foreach (var other in _peers)
                if (other != peer) Party.Say(other.Number, Pass(from, body));
            return;
        }
        if (body is [Casts, var part] && Hosting)
        {
            Party.Cast(from, part);
            return;
        }
        if (from != by || body is not [Told, _, _, _, _, ..]) return;
        float when = BitConverter.ToSingle(body, 1);
        if (!float.IsFinite(when)) return;
        foreach (var (news, inside) in Outbox.Read(body)) peer.News.Enqueue((when, news, inside));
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
        double at = Now - (PeerOf(0)?.Behind ?? 0) - Late;
        foreach (var peer in Direct)
            while (peer.News.TryPeek(out var next) && (Hosting || next.When <= at || next.News == News.Smite))
            {
                peer.News.Dequeue();
                Try(() =>
                {
                    if (next.News == News.Smite) city.Urgent(next.News, next.Body);
                    else city.Learn(peer.Number, next.News, next.Body);
                });
            }
        foreach (var picture in _pictures) Try(() => city.Life?.Receive(picture));
        _pictures.Clear();
        if (Visiting) city.Show((float)at, dt);
        else if (Now - _pictured >= (playing ? Brisk : Rest))
        {
            _pictured = Now;
            foreach (var peer in _peers)
                if (peer.Invited) city.Depict(peer.Number, new Frames(Pictured, clock, message => Party.Hint(peer.Number, message)), clock);
        }
        if (Now - _told < Beat || city.Out == null) return;
        _told = Now;
        foreach (var peer in Direct)
            foreach (var message in city.Out.Take(peer.Number, Told, clock)) Party.Say(peer.Number, message);
    }

    internal bool Write(string text, string plays)
    {
        if (_peers.Count == 0 || Chat.Write(Worded, Party.PlayerName, plays, text, Now) is not { } message) return false;
        foreach (var peer in Direct) Party.Say(peer.Number, message);
        return true;
    }

    internal void Update(CityWorld? city, bool inside, bool playing, float dt)
    {
        Party.Update(Now);
        Meet(city);
        if (city != null) city.Hosts = Hosting;
        inside &= city?.Visiting == Visiting;
        if (_peers.Count == 0 || city is not { Loaded: true })
        {
            Listen(null);
            city?.FarewellPartners();
            city?.Share(false);
            _shared = null;
            foreach (var peer in _peers) peer.Invited = false;
            return;
        }
        (city.Seat, city.OwnTitle) = (Party.You, Party.PlayerName);
        city.Taken = [.. Party.Members.Where(m => m.Number != Party.You).Select(m => m.Plays)];
        if (!Visiting) city.Cast = city.Casts;
        else if (PeerOf(0) is { Latest: { Here: true } host }) city.Cast = (host.Sky & 128) != 0;
        if (Hosting && city.Cast && city.Role.Joins) city.ChooseHero(HeroRole.Spider);
        if (city.Cast && city.LeadsMission && city.Role == HeroRole.Carnage) city.ChooseHero(HeroRole.Venom);
        if (Visiting) KeepPart(city);
        Send(city, inside, playing);
        bool together = false;
        foreach (var peer in _peers)
        {
            Show(city, peer, inside, dt);
            if (!inside || !peer.Here) continue;
            together = true;
            if (peer.Invited || Visiting && peer.Number != 0) continue;
            if (_shared != city)
            {
                if (Visiting) peer.News.Clear();
                city.Share(true);
                _shared = city;
            }
            peer.Invited = true;
            city.Invite(peer.Number);
        }
        if (_shared != city) return;
        Combat.Coop.On = together || Combat.Coop.On && inside;
        Share(city, playing, dt);
    }

    private HeroRole? Suits(CityWorld city)
    {
        if (city.EchoedMission == "" || PeerOf(0) is not { Latest: { Here: true } host }) return null;
        if (host.Role < HeroRole.All.Length && HeroRole.All[host.Role].Symbiote)
        {
            _suited = Now;
            return Fiends.ElementAtOrDefault(Party.Members.Count(m => m.Number > 0 && m.Number < Party.You));
        }
        return Now - _suited < Settles ? city.Lent : null;
    }

    private void KeepPart(CityWorld city)
    {
        if (!city.Cast)
        {
            (city.Lent, _wished) = (null, 0);
            return;
        }
        var lent = Suits(city);
        if (lent != null || city.Lent != null)
        {
            if (lent != null) city.Lent = lent;
            var part = lent ?? (HeroRole.All[Given] is { Joins: true } own ? own : Part);
            if (city.Role == part || Now - _swapped > Patience && city.ChooseHero(part))
            {
                city.Lent = lent;
                _asked = Now;
                return;
            }
            if (Now - _swapped > Patience) _swapped = Now;
            return;
        }
        if (!city.Role.Joins)
        {
            if (Now - _swapped > Patience && !city.ChooseHero(Part)) _swapped = Now;
            return;
        }
        byte plays = PartOf(city.Role), given = Given;
        if (given == 0 || plays == given)
        {
            _wished = 0;
            return;
        }
        if (_wished != plays)
        {
            (_wished, _asked) = (plays, Now);
            Party.Say(0, [Casts, plays]);
        }
        else if (Now - _asked > Patience && Part is var part && city.ChooseHero(part)) _wished = 0;
    }

    private void Meet(CityWorld? city)
    {
        var members = Hosting || Visiting ? Party.Members.Where(m => m.Number != Party.You).ToArray() : [];
        bool had = _peers.Count > 0;
        foreach (var peer in _peers.Where(p => !Array.Exists(members, m => m.Number == p.Number)).ToArray())
        {
            _peers.Remove(peer);
            city?.Dismiss(peer.Number);
            Left?.Invoke(peer.Name);
        }
        if (had && _peers.Count == 0) Forget();
        foreach (var member in members)
        {
            var peer = PeerOf(member.Number);
            if (peer == null)
            {
                _peers.Add(peer = new Peer(member.Number) { Name = member.Name });
                city?.Unrefuse(member.Number);
                Joined?.Invoke(peer.Name);
            }
            peer.Name = member.Name;
        }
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
        byte[] message = pose.Write(Posed);
        foreach (var peer in Direct) Party.Hint(peer.Number, message);
    }

    private void Show(CityWorld city, Peer peer, bool inside, float dt)
    {
        var poses = peer.Poses;
        if (poses.Count == 0 || !poses[^1].Here || Now - peer.Arrived > Lost)
        {
            city.AllyOf(peer.Number)?.Hide();
            return;
        }
        var last = poses[^1];
        if (!city.Host(peer.Number, peer.Name, last.Role, last.Suit) || !inside || city.AllyOf(peer.Number) is not { } ally) return;
        if (Visiting && peer.Number == 0) Follow(city, last);
        if (Hosting)
        {
            int cats = last.Sky >> 2 & 3;
            if (peer.Cats is { } before) city.CallCats(before ^ cats);
            peer.Cats = cats;
        }
        double at = Now - peer.Behind - Late;
        int next = poses.FindIndex(p => p.Sent >= at);
        var (from, to) = next switch { -1 => (last, last), 0 => (poses[0], poses[0]), _ => (poses[next - 1], poses[next]) };
        float span = to.Sent - from.Sent;
        if (peer.Latest is { Here: true } latest) ally.Know(latest);
        ally.Take(from, to, span > 0f ? (float)Math.Clamp((at - from.Sent) / span, 0, 1) : 1f, dt);
        foreach (var pose in poses)
            if (pose.Sent <= at && pose.Sounds.Count > 0 && peer.Sounded.Add(pose)) ally.Hear(pose);
        while (poses.Count > 2 && poses[1].Sent < at)
        {
            peer.Sounded.Remove(poses[0]);
            poses.RemoveAt(0);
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
