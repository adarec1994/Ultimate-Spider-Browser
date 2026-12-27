using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Online;

internal enum News : byte
{
    Person = 1, Burst, Flash, Noise, Cue, Tracer, Explode, Door, Break,
    Smite = 20, Bring = 30,
    Stage = 40, Thing, Lost, Board, Scene, SceneOver, Film, Sound, Hush, Sites = 60, Race, Look, Might, Duel, Crown,
    Hit = 80, Hang, Walker, Car, Press, Reach, Command, Ready, Gate, Aid, Deed, Bowl
}

internal sealed class Outbox
{
    private const int Most = 60000;

    private sealed class Box
    {
        public readonly MemoryStream To = new();
        public readonly Queue<byte[]> Full = [];

        public void Seal()
        {
            if (To.Length == 0) return;
            Full.Enqueue(To.ToArray());
            To.SetLength(0);
            To.Position = 0;
        }
    }

    private readonly Dictionary<int, Box> _boxes = [];
    internal int? Only { get; set; }

    public void Open(int number) => _boxes.TryAdd(number, new Box());
    public void Close(int number) => _boxes.Remove(number);

    public void Add(News news, Action<BinaryWriter>? tell = null) => Put(number => Only is not { } only || only == number, news, tell);
    public void AddTo(int whom, News news, Action<BinaryWriter>? tell = null) => Put(number => number == whom, news, tell);
    public void AddBut(int whom, News news, Action<BinaryWriter>? tell = null) => Put(number => number != whom, news, tell);

    private void Put(Func<int, bool> to, News news, Action<BinaryWriter>? tell)
    {
        byte[]? body = null;
        foreach (var (number, box) in _boxes)
        {
            if (!to(number)) continue;
            if (body == null)
            {
                var made = new MemoryStream();
                using var writer = new BinaryWriter(made);
                tell?.Invoke(writer);
                writer.Flush();
                body = made.ToArray();
                if (body.Length > ushort.MaxValue) return;
            }
            box.To.WriteByte((byte)news);
            box.To.Write(BitConverter.GetBytes((ushort)body.Length));
            box.To.Write(body);
            if (box.To.Length > Most) box.Seal();
        }
    }

    public IEnumerable<byte[]> Take(int whom, byte kind, float clock)
    {
        if (!_boxes.TryGetValue(whom, out var box)) yield break;
        box.Seal();
        while (box.Full.TryDequeue(out var news))
        {
            var message = new byte[news.Length + 5];
            message[0] = kind;
            BitConverter.TryWriteBytes(message.AsSpan(1), clock);
            news.CopyTo(message, 5);
            yield return message;
        }
    }

    public static IEnumerable<(News News, byte[] Body)> Read(byte[] message)
    {
        for (int at = 5; at + 3 <= message.Length;)
        {
            int length = BitConverter.ToUInt16(message, at + 1);
            if (at + 3 + length > message.Length) yield break;
            yield return ((News)message[at], message[(at + 3)..(at + 3 + length)]);
            at += 3 + length;
        }
    }
}

internal sealed class Frames(byte kind, float clock, Action<byte[]> send)
{
    private const int Full = 740;
    private MemoryStream _to = new();
    private BinaryWriter? _writer;

    public BinaryWriter Record(byte what)
    {
        if (_writer != null && _to.Length > Full) Flush();
        if (_writer == null)
        {
            _writer = new BinaryWriter(_to = new MemoryStream());
            _writer.Write(kind);
            _writer.Write(clock);
        }
        _writer.Write(what);
        return _writer;
    }

    public void Flush()
    {
        if (_writer == null) return;
        send(_to.ToArray());
        _writer = null;
    }
}

internal static class Wire
{
    public static void Point(this BinaryWriter to, Vector3 at) => Pose.Write(to, at.IsFinite() ? at.Clamp(Vector3.One * -11000f, Vector3.One * 11000f) : Vector3.Zero);
    public static Vector3 Point(this BinaryReader from) => Pose.Point(from);

    public static void Way(this BinaryWriter to, Vector3 way)
    {
        for (int k = 0; k < 3; k++) to.Write((Half)(float.IsFinite(way[k]) ? way[k] : 0f));
    }

    public static Vector3 Way(this BinaryReader from)
    {
        var way = new Vector3((float)from.ReadHalf(), (float)from.ReadHalf(), (float)from.ReadHalf());
        return way.IsFinite() ? way : throw new FormatException();
    }

    public static void Small(this BinaryWriter to, float value) => to.Write((Half)value);
    public static float Small(this BinaryReader from) => (float)from.ReadHalf() is var value && float.IsFinite(value) ? value : throw new FormatException();
    public static void Share(this BinaryWriter to, float value) => to.Write((byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f));
    public static float Share(this BinaryReader from) => from.ReadByte() / 255f;
    public static void Turn(this BinaryWriter to, Quaternion turn) => to.Write(Pose.Pack(turn));
    public static Quaternion Turn(this BinaryReader from) => Pose.Unpack(from.ReadUInt32());

    public static void Pose3(this BinaryWriter to, Transform3D pose)
    {
        to.Point(pose.Origin);
        to.Turn(pose.Basis.GetRotationQuaternion());
    }

    public static Transform3D Pose3(this BinaryReader from)
    {
        var at = from.Point();
        return new Transform3D(new Basis(from.Turn()), at);
    }

    public static void Blow(this BinaryWriter to, in Blow blow)
    {
        to.Write(blow.Amount);
        to.Write((byte)blow.Kind);
        to.Way(blow.Way);
        to.Write(blow.Reaction);
        to.Write(blow.Dodge);
        to.Small(blow.Radius);
        to.Write((byte)((blow.ByHero ? 1 : 0) | (blow.Paired ? 2 : 0) | (blow.Spot != null ? 4 : 0)));
        if (blow.Spot is { } spot) to.Point(spot);
        to.Way(blow.Push);
        to.Small(blow.Binds);
        to.Write(blow.Count);
        to.Write(blow.By == null ? 0u : Models.GameAssets.Hash(blow.By.Name));
    }

    public static Blow Blow(this BinaryReader from, Func<uint, Attack?> find)
    {
        float amount = from.ReadSingle();
        if (!float.IsFinite(amount)) throw new FormatException();
        var kind = (Harm)from.ReadByte();
        var way = from.Way();
        string reaction = from.ReadString(), dodge = from.ReadString();
        float radius = from.Small();
        byte flags = from.ReadByte();
        Vector3? spot = (flags & 4) != 0 ? from.Point() : null;
        var push = from.Way();
        float binds = from.Small();
        int count = from.ReadInt32();
        uint by = from.ReadUInt32();
        return new Blow(amount, kind, way, reaction, dodge, radius, (flags & 1) != 0, by == 0 ? null : find(by), spot) { Push = push, Paired = (flags & 2) != 0, Binds = binds, Count = count };
    }
}
