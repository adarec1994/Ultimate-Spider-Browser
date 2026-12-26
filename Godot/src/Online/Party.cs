using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace SpiderBrowser.Online;

internal enum OnlineState
{
    Alone, Joining, Joined, Hosting,
}

internal sealed record Member(int Number, string Name, byte Plays = 0);

internal sealed record Listing(GameInfo Game, IPEndPoint At, int Ping, double Heard);

internal sealed class Party : IDisposable
{
    public const int FirstPort = 27640, Ports = 10, MostPlayers = 3;
    private const int LongestFromHost = 1 << 26;
    private const byte Roster = 0;
    private const int MostHosts = 200, MostSeekers = 60, PacketsAtOnce = 400;
    private const double AskEvery = 3, LookEvery = 20, WriteEvery = 300, Forgotten = 12, JoinPatience = 60, HelloEvery = 0.5;

    private readonly Func<bool> _inBook;
    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, EnableBroadcast = true, ReceiveBufferSize = 1 << 18 };
    private readonly byte[] _buffer = new byte[2048], _secret = RandomNumberGenerator.GetBytes(32);
    private readonly AddressBook _book;
    private readonly Dictionary<ulong, Listing> _listings = [];
    private readonly Dictionary<IPEndPoint, double> _hosts = [], _seekers = [];
    private readonly Dictionary<ulong, double> _queries = [];
    private Task<IPAddress[]>[] _doors = [];
    private IPAddress[] _everyone = [];
    private double _now, _asks, _looks, _writes;
    private bool _browsing;

    private readonly List<Link> _players = [];
    private string _id = "";
    private int _lastNumber;
    private Link? _host;
    private IPEndPoint? _direct, _joinAt;
    private byte[] _nonce = [], _key = [];
    private double _hello, _joinBegan;
    private byte[]? _join;

    public OnlineState State { get; private set; }
    public int Port { get; }
    public GameInfo? Game { get; private set; }
    public IReadOnlyList<Member> Members { get; private set; } = [];
    public IReadOnlyList<string> Players => [.. Members.Select(m => m.Name)];
    public int You { get; private set; }
    public string PlayerName { get; set; } = "";
    public byte[] Parts { get; init; } = [];
    public byte Wish { get; set; }
    public IEnumerable<Listing> Listings => _listings.Values.OrderBy(l => l.Ping).ThenBy(l => l.Game.Handle);
    public bool ReachesInternet => _book.Reached > 0;

    public event Action? Changed;
    public event Action<string>? Ended;
    public event Action<int, byte[]>? Said, Hinted;

    public Party(Func<bool> inBook, IPEndPoint[]? doors = null)
    {
        _inBook = inBook;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) _socket.IOControl(-1744830452, [0, 0, 0, 0], null);
        for (int port = FirstPort; !_socket.IsBound; port++)
            try { _socket.Bind(new IPEndPoint(IPAddress.Any, port < FirstPort + Ports ? port : 0)); }
            catch (SocketException) when (port < FirstPort + Ports) { }
        Port = ((IPEndPoint)_socket.LocalEndPoint!).Port;
        _book = new AddressBook(Send, doors != null);
        _book.Found += Found;
        if (doors != null) Array.ForEach(doors, _book.AddDoor);
        else _doorNames = [("router.bittorrent.com", 6881), ("dht.transmissionbt.com", 6881), ("router.utorrent.com", 6881), ("dht.libtorrent.org", 25401)];
    }

    private readonly (string Name, int Port)[] _doorNames = [];
    private bool _doorsAsked;

    public void Say(int to, byte[] message) => LinkOf(to)?.Send(message);
    public void Hint(int to, byte[] message) => LinkOf(to)?.SendLoose(message);
    public int Behind(int to) => LinkOf(to)?.Behind ?? 0;
    private Link? LinkOf(int number) => State == OnlineState.Hosting ? _players.Find(p => p.Number == number) : State == OnlineState.Joined ? _host : null;

    public void Browse(bool on)
    {
        if (_browsing == on) return;
        _browsing = on;
        _listings.Clear();
        _hosts.Clear();
        _asks = _looks = _writes = double.NegativeInfinity;
        if (!on) return;
        _everyone = Broadcasts();
    }

    public void Host(string title, Seen seen)
    {
        Leave();
        _id = GameId.Make();
        title = Packets.Clean(title, Packets.LongestName);
        Game = new(GameId.Handle(_id), _id, seen, title.Length == 0 ? PlayerName : title, PlayerName, "", "", 1, MostPlayers);
        State = OnlineState.Hosting;
        _looks = _writes = double.NegativeInfinity;
        Tell();
    }

    public void Describe(string campaign, string area)
    {
        if (State != OnlineState.Hosting || Game == null || Game.Campaign == campaign && Game.Area == area) return;
        Game = Game with { Campaign = campaign, Area = area };
        Tell();
    }

    public void Rename(string player, string title)
    {
        PlayerName = player;
        if (State != OnlineState.Hosting || Game == null || Game.Host == player && Game.Title == title) return;
        Game = Game with { Host = player, Title = title };
        Tell();
    }

    public void Kick(int number)
    {
        if (State != OnlineState.Hosting || _players.Find(p => p.Number == number) is not { } player) return;
        player.Leave(Farewell.Kicked);
        _players.Remove(player);
        Tell();
    }

    public void Join(Listing game) => Join(game.Game.Id, game.At);

    public void JoinById(string id) => Join(id, null);

    public void JoinAt(IPEndPoint at) => Join("", at);

    private void Join(string id, IPEndPoint? at)
    {
        Leave();
        (_id, _direct, State, _joinBegan) = (id, at, OnlineState.Joining, _now);
        (_joinAt, _join, _host, _hello) = (null, null, null, double.NegativeInfinity);
        _nonce = RandomNumberGenerator.GetBytes(Packets.NonceSize);
        if (at != null && id.Length != 0) _joinAt = at;
        _hosts.Clear();
        _asks = _looks = _writes = double.NegativeInfinity;
        _everyone = Broadcasts();
        Changed?.Invoke();
    }

    public void Leave()
    {
        if (State == OnlineState.Alone) return;
        foreach (var player in _players) player.Leave();
        _host?.Leave();
        if (_id.Length != 0) Array.ForEach([GameId.GameKey(_id), GameId.SeekerKey(_id)], _book.Forget);
        _players.Clear();
        _seekers.Clear();
        (_host, _id, Game, Members, You, State) = (null, "", null, [], 0, OnlineState.Alone);
        _asks = _looks = _writes = double.NegativeInfinity;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Leave();
        _socket.Dispose();
    }

    public void Update(double now)
    {
        _now = now;
        Read();
        bool book = _inBook() && (_browsing || State == OnlineState.Joining && _direct == null || State == OnlineState.Hosting && Game!.Seen != Seen.Lan);
        if (book) OpenDoors();
        if (_browsing || State == OnlineState.Joining) Seek(book);
        if (State == OnlineState.Hosting) Serve(book);
        if (State == OnlineState.Joined) Follow();
        _book.Update(now);
    }

    private void OpenDoors()
    {
        if (!_doorsAsked)
        {
            _doorsAsked = true;
            _doors = [.. _doorNames.Select(d => Dns.GetHostAddressesAsync(d.Name, AddressFamily.InterNetwork))];
        }
        for (int i = 0; i < _doors.Length; i++)
        {
            if (_doors[i] is not { IsCompleted: true } door) continue;
            if (door.IsCompletedSuccessfully && door.Result is [var ip, ..]) _book.AddDoor(new IPEndPoint(ip, _doorNames[i].Port));
            _ = door.Exception;
            _doors[i] = null!;
        }
    }

    private void Seek(bool book)
    {
        bool byId = State == OnlineState.Joining && _id.Length != 0;
        if (book && _now - _looks > LookEvery)
        {
            _looks = _now;
            bool writes = _now - _writes > WriteEvery;
            if (writes) _writes = _now;
            if (State != OnlineState.Joining || byId && _browsing) Look(GameId.Games, GameId.Seekers, writes);
            if (byId) Look(GameId.GameKey(_id), GameId.SeekerKey(_id), writes);
        }
        if (_now - _asks > AskEvery)
        {
            _asks = _now;
            ulong query = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
            foreach (var (old, at) in _queries.ToArray())
                if (_now - at > Forgotten) _queries.Remove(old);
            _queries[query] = _now;
            foreach (ulong wanted in byId ? _browsing ? (ulong[])[0, GameId.Handle(_id)] : [GameId.Handle(_id)] : [0])
            {
                byte[] packet = Packets.Make(PacketKind.Query, w =>
                {
                    w.Write(query);
                    w.Write(wanted);
                }, Packets.QuerySize);
                if (_direct != null) Send(packet, _direct);
                foreach (var ip in _everyone)
                    for (int port = FirstPort; port < FirstPort + Ports; port++) Send(packet, new IPEndPoint(ip, port));
                foreach (var at in _hosts.Keys) Send(packet, at);
            }
        }
        foreach (var (handle, listing) in _listings.ToArray())
        {
            if (_now - listing.Heard <= Forgotten) continue;
            _listings.Remove(handle);
            Changed?.Invoke();
        }
        if (State == OnlineState.Joining) KnockAtHost();
    }

    private void Look(byte[] theirs, byte[] ours, bool writes)
    {
        _book.Look(theirs, false);
        if (writes) _book.Look(ours, true);
    }

    private void KnockAtHost()
    {
        if (_now - _joinBegan > JoinPatience)
        {
            End(_joinAt == null && _direct == null ? "No game with that ID was found. The host may have closed it, or be behind a router that lets nobody in."
                : "The host didn't answer.");
            return;
        }
        if (_joinAt == null || _now - _hello < HelloEvery) return;
        _hello = _now;
        Send(_join ?? Packets.Make(PacketKind.Hello, w =>
        {
            w.Write(GameId.Handle(_id));
            w.Write(_nonce);
        }, Packets.QuerySize), _joinAt);
    }

    private void Serve(bool book)
    {
        if (book && _now - _looks > LookEvery)
        {
            _looks = _now;
            bool writes = _now - _writes > WriteEvery;
            if (writes) _writes = _now;
            Look(GameId.SeekerKey(_id), GameId.GameKey(_id), writes);
            if (Game!.Seen == Seen.Everyone) Look(GameId.Seekers, GameId.Games, writes);
        }
        foreach (var (at, knocked) in _seekers.ToArray())
        {
            if (_now - knocked < AskEvery) continue;
            _seekers.Remove(at);
            Send(Packets.Make(PacketKind.Knock), at);
        }
        foreach (var player in _players) player.Update(_now);
        if (_players.RemoveAll(p => p.Lost) != 0) Tell();
    }

    private void Follow()
    {
        _host!.Update(_now);
        if (_host.Lost) End("The connection to the host was lost.");
    }

    private void End(string why)
    {
        Leave();
        Ended?.Invoke(why);
    }

    private void Found(byte[] key, IPEndPoint at)
    {
        if (key.AsSpan().SequenceEqual(GameId.Games) || State == OnlineState.Joining && key.AsSpan().SequenceEqual(GameId.GameKey(_id)))
        {
            if (_hosts.Count < MostHosts && _hosts.TryAdd(at, _now)) _asks = Math.Min(_asks, _now - AskEvery + 0.2);
        }
        else if (State == OnlineState.Hosting && _seekers.Count < MostSeekers) _seekers.TryAdd(at, double.NegativeInfinity);
    }

    private void Send(byte[] packet, IPEndPoint to)
    {
        try { _socket.SendTo(packet, to); }
        catch (SocketException) { }
    }

    private void Read()
    {
        for (int i = 0; i < PacketsAtOnce; i++)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int length;
            try
            {
                if (_socket.Available == 0) return;
                length = _socket.ReceiveFrom(_buffer, ref from);
            }
            catch (SocketException) { continue; }
            byte[] packet = _buffer[..length];
            if (!Packets.IsOurs(packet)) _book.Receive(packet, (IPEndPoint)from);
            else
                try { Take(packet, (IPEndPoint)from); }
                catch (Exception e) when (e is EndOfStreamException or FormatException or ArgumentException or IOException) { }
        }
    }

    private void Take(byte[] packet, IPEndPoint from)
    {
        var (kind, version, body) = Packets.Open(packet);
        if (version != Packets.Version)
        {
            if (State == OnlineState.Hosting && kind == PacketKind.Query && packet.Length >= Packets.QuerySize) Refuse(Refusal.OtherVersion, from);
            else if (State == OnlineState.Joining && kind == PacketKind.Refused && _joinAt == null && (from.Equals(_direct) || _hosts.ContainsKey(from))) End("The host has another version of the game.");
            return;
        }
        switch (kind)
        {
            case PacketKind.Query when State == OnlineState.Hosting && packet.Length >= Packets.QuerySize: Answer(body, from); break;
            case PacketKind.Info: TakeInfo(body, from); break;
            case PacketKind.Hello when State == OnlineState.Hosting && packet.Length >= Packets.QuerySize: Challenge(body, from); break;
            case PacketKind.Challenge when State == OnlineState.Joining && from.Equals(_joinAt): TakeChallenge(body); break;
            case PacketKind.Join when State == OnlineState.Hosting: Admit(body, from); break;
            case PacketKind.Refused when State == OnlineState.Joining && from.Equals(_joinAt) && body.ReadBytes(Packets.NonceSize).AsSpan().SequenceEqual(_nonce):
                End((Refusal)body.ReadByte() switch
                {
                    Refusal.Full => "The game is full.",
                    Refusal.WrongId => "The host didn't accept the ID.",
                    _ => "The host has closed the game.",
                });
                break;
            case PacketKind.Data: TakeData(packet, from); break;
            case PacketKind.Loose:
                if ((State == OnlineState.Hosting ? _players.Find(p => p.At.Equals(from)) : _host is { } host && host.At.Equals(from) ? host : null) is { } link && link.ReceiveLoose(packet, _now) is { } hint)
                    Hinted?.Invoke(link.Number, hint);
                break;
            case PacketKind.Bye when State == OnlineState.Hosting:
                if (_players.RemoveAll(p => p.At.Equals(from) && p.IsBye(packet)) != 0) Tell();
                break;
            case PacketKind.Bye when _host != null && _host.At.Equals(from) && _host.IsBye(packet):
                End(Link.WhyBye(packet) == Farewell.Kicked ? "The host has removed you from the game." : "The host has closed the game.");
                break;
        }
    }

    private void Answer(BinaryReader query, IPEndPoint from)
    {
        ulong number = query.ReadUInt64(), wanted = query.ReadUInt64();
        if (wanted != 0 && wanted != Game!.Handle || wanted == 0 && Game!.Seen == Seen.ById || Game!.Seen == Seen.Lan && AddressBook.IsPublic(from.Address)) return;
        var shown = Game.Seen == Seen.ById ? Game with { Id = "" } : Game;
        Send(Packets.Make(PacketKind.Info, w =>
        {
            w.Write(number);
            Packets.Write(w, shown);
        }), from);
    }

    private byte[] Riddle(byte[] theirs, IPEndPoint from) =>
        HMACSHA256.HashData(_secret, (byte[])[.. theirs, .. from.Address.GetAddressBytes(), (byte)from.Port, (byte)(from.Port >> 8)])[..Packets.NonceSize];

    private void Challenge(BinaryReader hello, IPEndPoint from)
    {
        ulong wanted = hello.ReadUInt64();
        byte[] theirs = hello.ReadBytes(Packets.NonceSize);
        if (theirs.Length < Packets.NonceSize || wanted != Game!.Handle || Game.Seen == Seen.Lan && AddressBook.IsPublic(from.Address)) return;
        Send(Packets.Make(PacketKind.Challenge, w =>
        {
            w.Write(theirs);
            w.Write(Riddle(theirs, from));
        }), from);
    }

    private void Refuse(Refusal why, IPEndPoint to, byte[]? nonce = null) => Send(Packets.Make(PacketKind.Refused, w =>
    {
        w.Write(nonce ?? new byte[Packets.NonceSize]);
        w.Write((byte)why);
    }), to);

    private void Admit(BinaryReader join, IPEndPoint from)
    {
        byte[] theirs = join.ReadBytes(Packets.NonceSize), ours = join.ReadBytes(Packets.NonceSize), proof = join.ReadBytes(Packets.ProofSize);
        string name = Packets.Clean(join.ReadString(), Packets.LongestName);
        byte wish = join.ReadByte();
        if (!CryptographicOperations.FixedTimeEquals(ours, Riddle(theirs, from)) ) return;
        byte[] key = Packets.SharedKey(_id, theirs, ours);
        if (_players.Exists(p => p.At.Equals(from) && p.Has(key))) return;
        if (!CryptographicOperations.FixedTimeEquals(proof, Packets.Proof(key))) Refuse(Refusal.WrongId, from, theirs);
        else if (_players.Count(p => !p.At.Equals(from)) + 1 >= MostPlayers) Refuse(Refusal.Full, from, theirs);
        else
        {
            _players.RemoveAll(p => p.At.Equals(from));
            _players.Add(new Link(Send, from, key, true, _now) { Name = Other(name.Length == 0 ? "SPIDEY" : name), Number = ++_lastNumber, Plays = Part(wish) });
            Tell();
        }
    }

    private bool Taken(byte part, int but = -1) => _players.Exists(p => p.Number != but && p.Plays == part);

    private byte Part(byte wish) => Array.IndexOf(Parts, wish) >= 0 && !Taken(wish) ? wish : Parts.FirstOrDefault(p => !Taken(p));

    public void Cast(int number, byte part)
    {
        if (State != OnlineState.Hosting || _players.Find(p => p.Number == number) is not { } player) return;
        if (Array.IndexOf(Parts, part) >= 0 && !Taken(part, number)) player.Plays = part;
        Tell();
    }

    private string Other(string name)
    {
        string other = name;
        for (int i = 2; other == PlayerName || _players.Exists(p => p.Name == other); i++) other = $"{name} ({i})";
        return other;
    }

    private void Tell()
    {
        Members = [new(0, PlayerName), .. _players.Select(p => new Member(p.Number, p.Name, p.Plays))];
        Game = Game! with { Players = Members.Count };
        foreach (var player in _players)
        {
            var message = new MemoryStream();
            using (var to = new BinaryWriter(message))
            {
                to.Write(Roster);
                to.Write(player.Number);
                Packets.Write(to, Game);
                foreach (var (number, name, plays) in Members)
                {
                    to.Write(number);
                    to.Write(name);
                    to.Write(plays);
                }
            }
            player.Send(message.ToArray());
        }
        Changed?.Invoke();
    }

    private void TakeInfo(BinaryReader info, IPEndPoint from)
    {
        if (!_queries.TryGetValue(info.ReadUInt64(), out double asked)) return;
        var game = Packets.ReadInfo(info);
        if (game.Id.Length != 0 && GameId.Handle(game.Id) != game.Handle) return;
        if (State == OnlineState.Joining && _joinAt == null && (_id.Length != 0 ? game.Handle == GameId.Handle(_id) : from.Equals(_direct) && game.Id.Length != 0))
        {
            if (_id.Length == 0) _id = game.Id;
            _joinAt = from;
        }
        if (!_browsing || game.Id.Length == 0 || State == OnlineState.Hosting && game.Handle == Game!.Handle) return;
        if (_listings.TryGetValue(game.Handle, out var known) && !known.At.Equals(from) && _now - known.Heard < AskEvery * 2) return;
        _listings[game.Handle] = new Listing(game, from, Math.Max(1, (int)((_now - asked) * 1000)), _now);
        if (known?.Game != game) Changed?.Invoke();
    }

    private void TakeChallenge(BinaryReader challenge)
    {
        if (_join != null || !challenge.ReadBytes(Packets.NonceSize).AsSpan().SequenceEqual(_nonce)) return;
        byte[] theirs = challenge.ReadBytes(Packets.NonceSize);
        _key = Packets.SharedKey(_id, _nonce, theirs);
        _join = Packets.Make(PacketKind.Join, w =>
        {
            w.Write(_nonce);
            w.Write(theirs);
            w.Write(Packets.Proof(_key));
            w.Write(PlayerName);
            w.Write(Wish);
        });
        _hello = double.NegativeInfinity;
    }

    private void TakeData(byte[] packet, IPEndPoint from)
    {
        if (State == OnlineState.Hosting)
        {
            if (_players.Find(p => p.At.Equals(from)) is not { } player) return;
            foreach (byte[] message in player.Receive(packet, _now))
                if (message is [not Roster, ..]) Said?.Invoke(player.Number, message);
            return;
        }
        if (State == OnlineState.Joining && _join != null && from.Equals(_joinAt) && Packets.IsSealed(_key, packet, true))
        {
            _host = new Link(Send, from, _key, false, _now) { Longest = LongestFromHost };
            _hosts.Clear();
            State = OnlineState.Joined;
        }
        if (State != OnlineState.Joined || !_host!.At.Equals(from)) return;
        foreach (byte[] message in _host.Receive(packet, _now))
        {
            if (message is [not Roster, ..])
            {
                Said?.Invoke(0, message);
                if (State != OnlineState.Joined) return;
                continue;
            }
            if (message.Length == 0) continue;
            var reader = new BinaryReader(new MemoryStream(message, 1, message.Length - 1));
            You = reader.ReadInt32();
            Game = Packets.ReadInfo(reader);
            Members = [.. Enumerable.Range(0, Math.Min(Game.Players, MostPlayers)).Select(_ => new Member(reader.ReadInt32(), Packets.Clean(reader.ReadString(), Packets.LongestName + 4), reader.ReadByte()))];
            Changed?.Invoke();
        }
    }

    private static IPAddress[] Broadcasts()
    {
        HashSet<IPAddress> all = [IPAddress.Broadcast, IPAddress.Loopback];
        try
        {
            foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var own in network.GetIPProperties().UnicastAddresses)
                {
                    if (own.Address.AddressFamily != AddressFamily.InterNetwork || own.IPv4Mask.GetAddressBytes() is not { Length: 4 } mask) continue;
                    byte[] ip = own.Address.GetAddressBytes();
                    all.Add(new IPAddress([.. ip.Select((b, i) => (byte)(b | ~mask[i]))]));
                }
            }
        }
        catch (NetworkInformationException) { }
        return [.. all];
    }
}
