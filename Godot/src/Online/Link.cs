using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace SpiderBrowser.Online;

internal sealed class Link(Action<byte[], IPEndPoint> send, IPEndPoint at, byte[] key, bool isHost, double now)
{
    private const double Again = 0.3, Quiet = 2, Silence = 45;
    private const int Window = 64, Header = 6;
    public const int Piece = 1100;

    private readonly SortedDictionary<uint, (byte[] Message, double Sent)> _waiting = [];
    private readonly Dictionary<uint, byte[]> _early = [];
    private uint _next = 1, _heard, _loose = 1, _looseHeard;
    private readonly MemoryStream _parts = new();
    private double _lastHeard = now, _lastSent;

    public IPEndPoint At => at;
    public string Name { get; set; } = "";
    public byte Plays { get; set; }
    public bool Lost { get; private set; }

    public int Number { get; init; }
    public int Longest { get; init; } = 1 << 16;
    public int Behind => _waiting.Count;

    public void Send(byte[] message)
    {
        int at = 0;
        do
        {
            int length = Math.Min(message.Length - at, Piece);
            bool more = at + length < message.Length;
            _waiting[_next++] = ([(byte)(more ? 1 : 0), .. message.AsSpan(at, length)], double.NegativeInfinity);
            at += length;
        } while (at < message.Length);
    }

    public void SendLoose(byte[] message) => send(Packets.Seal(key, Packets.Make(PacketKind.Loose, w =>
    {
        w.Write(_loose++);
        w.Write(message);
    }), isHost), at);

    public byte[]? ReceiveLoose(byte[] packet, double time)
    {
        if (!Packets.IsSealed(key, packet, !isHost) || packet.Length < Header + 4 + Packets.SealSize) return null;
        _lastHeard = time;
        uint number = BitConverter.ToUInt32(packet, Header);
        if (number <= _looseHeard) return null;
        _looseHeard = number;
        return packet[(Header + 4)..^Packets.SealSize];
    }

    public void Update(double time)
    {
        Lost |= time - _lastHeard > Silence;
        foreach (var (number, (message, sent)) in _waiting.Take(Window).ToArray())
        {
            if (time - sent < Again) continue;
            _waiting[number] = (message, time);
            Put(number, message, time);
        }
        if (time - _lastSent > Quiet) Put(0, [], time);
    }

    private void Put(uint number, byte[] message, double time)
    {
        _lastSent = time;
        send(Packets.Seal(key, Packets.Make(PacketKind.Data, w =>
        {
            w.Write(number);
            w.Write(_heard);
            w.Write(message);
        }), isHost), at);
    }

    public List<byte[]> Receive(byte[] packet, double time)
    {
        List<byte[]> ready = [];
        if (!Packets.IsSealed(key, packet, !isHost)) return ready;
        _lastHeard = time;
        if (packet.Length < Header + 8 + Packets.SealSize) return ready;
        uint number = BitConverter.ToUInt32(packet, Header), heard = BitConverter.ToUInt32(packet, Header + 4);
        while (_waiting.Count != 0 && _waiting.First().Key is var sent && sent <= heard) _waiting.Remove(sent);
        if (number == 0) return ready;
        if (number > _heard && number <= _heard + Window) _early[number] = packet[(Header + 8)..^Packets.SealSize];
        while (_early.Remove(_heard + 1, out byte[]? message))
        {
            _heard++;
            if (message.Length == 0) continue;
            if (_parts.Length + message.Length > Longest)
            {
                Lost = true;
                return ready;
            }
            _parts.Write(message, 1, message.Length - 1);
            if (message[0] != 0) continue;
            ready.Add(_parts.ToArray());
            _parts.SetLength(0);
        }
        Put(0, [], time);
        return ready;
    }

    public bool Has(byte[] other) => key.AsSpan().SequenceEqual(other);

    public bool IsBye(byte[] packet) => Packets.IsSealed(key, packet, !isHost);

    public static Farewell WhyBye(byte[] packet) => packet.Length > Header + Packets.SealSize ? (Farewell)packet[Header] : Farewell.Left;

    public void Leave(Farewell why = Farewell.Left)
    {
        for (int i = 0; i < 3; i++) send(Packets.Seal(key, Packets.Make(PacketKind.Bye, w => { if (why != Farewell.Left) w.Write((byte)why); }), isHost), at);
    }
}
