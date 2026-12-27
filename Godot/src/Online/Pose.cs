using Godot;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Online;

[Flags]
internal enum Posture : ushort { None = 0, Grounded = 1, Mounted = 2, Down = 4, Stricken = 8, Swings = 16, Clings = 32, Locked = 64, Holds = 128 }

internal sealed class Pose
{
    private const int MostBones = 200, MostWeb = 6, MostSounds = 12, Longest = 1100;
    private const float Reach = 20000f, Root2 = 0.70710678f;

    public float Sent;
    public bool Here, Rains;
    public byte Role, Sky;
    public uint Suit;
    public Vector3 Place;
    public Quaternion Turn = Quaternion.Identity;
    public Quaternion[] Bones = [];
    public List<(byte Bone, Vector3 At)> Moves = [];
    public Vector3[] Web = [];
    public List<(uint Group, float Volume)> Sounds = [];
    public Posture Posture;
    public float Points = 100f, Most = 100f, Unhurt;
    public uint Attack;
    public Vector3 Speed, Ahead = Vector3.Forward, Eye, Look = Vector3.Forward;

    public bool Is(Posture what) => (Posture & what) != 0;

    public byte[] Write(byte kind)
    {
        var to = new MemoryStream();
        using var writer = new BinaryWriter(to);
        writer.Write(kind);
        writer.Write(Sent);
        writer.Write((byte)((Here ? 1 : 0) | (Rains ? 2 : 0)));
        if (!Here) return to.ToArray();
        writer.Write(Role);
        writer.Write(Suit);
        writer.Write(Sky);
        Write(writer, Place);
        foreach (float part in (float[])[Turn.X, Turn.Y, Turn.Z, Turn.W]) writer.Write(part);
        writer.Write((ushort)Posture);
        foreach (float part in (float[])[Points, Most, Math.Min(Unhurt, 1000f)]) writer.Write((Half)part);
        writer.Write(Attack);
        Write(writer, Eye);
        foreach (var way in (Vector3[])[Speed, Ahead, Look])
            for (int k = 0; k < 3; k++) writer.Write((Half)way[k]);
        int bones = Math.Min(Bones.Length, MostBones);
        writer.Write((byte)bones);
        for (int i = 0; i < bones; i++) writer.Write(Pack(Bones[i]));
        writer.Write((byte)Math.Min(Web.Length, MostWeb));
        for (int i = 0; i < Web.Length && i < MostWeb; i++) Write(writer, Web[i]);
        int sounds = Math.Min(Sounds.Count, MostSounds);
        writer.Write((byte)sounds);
        for (int i = 0; i < sounds; i++)
        {
            writer.Write(Sounds[i].Group);
            writer.Write((byte)Math.Clamp(Sounds[i].Volume * 255f, 0f, 255f));
        }
        int moves = Math.Clamp((Longest - (int)to.Length) / 7, 0, Math.Min(Moves.Count, 255));
        writer.Write((byte)moves);
        for (int i = 0; i < moves; i++)
        {
            writer.Write(Moves[i].Bone);
            for (int k = 0; k < 3; k++) writer.Write((Half)Moves[i].At[k]);
        }
        return to.ToArray();
    }

    public static Pose Read(byte[] message)
    {
        using var from = new BinaryReader(new MemoryStream(message, 1, message.Length - 1));
        var pose = new Pose { Sent = from.ReadSingle() };
        byte flags = from.ReadByte();
        (pose.Here, pose.Rains) = ((flags & 1) != 0, (flags & 2) != 0);
        if (!float.IsFinite(pose.Sent)) throw new FormatException();
        if (!pose.Here) return pose;
        (pose.Role, pose.Suit, pose.Sky) = (from.ReadByte(), from.ReadUInt32(), from.ReadByte());
        pose.Place = Point(from);
        pose.Turn = new Quaternion(from.ReadSingle(), from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
        if (!pose.Turn.IsFinite() || pose.Turn.LengthSquared() is < 0.5f or > 2f) throw new FormatException();
        pose.Turn = pose.Turn.Normalized();
        pose.Posture = (Posture)from.ReadUInt16();
        (pose.Points, pose.Most, pose.Unhurt) = ((float)from.ReadHalf(), (float)from.ReadHalf(), (float)from.ReadHalf());
        if (!float.IsFinite(pose.Points) || !float.IsFinite(pose.Most) || !float.IsFinite(pose.Unhurt)) throw new FormatException();
        pose.Attack = from.ReadUInt32();
        pose.Eye = Point(from);
        (pose.Speed, pose.Ahead, pose.Look) = (Way(from), Way(from), Way(from));
        pose.Bones = new Quaternion[from.ReadByte()];
        for (int i = 0; i < pose.Bones.Length; i++) pose.Bones[i] = Unpack(from.ReadUInt32());
        int web = from.ReadByte();
        if (web > MostWeb) throw new FormatException();
        pose.Web = new Vector3[web];
        for (int i = 0; i < web; i++) pose.Web[i] = Point(from);
        int sounds = from.ReadByte();
        if (sounds > MostSounds) throw new FormatException();
        for (int i = 0; i < sounds; i++) pose.Sounds.Add((from.ReadUInt32(), from.ReadByte() / 255f));
        int moves = from.ReadByte();
        for (int i = 0; i < moves; i++)
        {
            byte bone = from.ReadByte();
            var at = new Vector3((float)from.ReadHalf(), (float)from.ReadHalf(), (float)from.ReadHalf());
            if (!at.IsFinite() || at.LengthSquared() > 100f) throw new FormatException();
            pose.Moves.Add((bone, at));
        }
        return pose;
    }

    private static Vector3 Way(BinaryReader from)
    {
        var way = new Vector3((float)from.ReadHalf(), (float)from.ReadHalf(), (float)from.ReadHalf());
        return way.IsFinite() ? way : throw new FormatException();
    }

    internal static void Write(BinaryWriter to, Vector3 point)
    {
        for (int k = 0; k < 3; k++) to.Write(point[k]);
    }

    internal static Vector3 Point(BinaryReader from)
    {
        var point = new Vector3(from.ReadSingle(), from.ReadSingle(), from.ReadSingle());
        return point.IsFinite() && point.LengthSquared() < Reach * Reach ? point : throw new FormatException();
    }

    internal static uint Pack(Quaternion turn)
    {
        turn = turn.IsFinite() && turn.LengthSquared() > 1e-6f ? turn.Normalized() : Quaternion.Identity;
        int most = 0;
        for (int k = 1; k < 4; k++)
            if (MathF.Abs(turn[k]) > MathF.Abs(turn[most])) most = k;
        float sign = turn[most] < 0f ? -1f : 1f;
        uint packed = (uint)most;
        for (int k = 0; k < 4; k++)
            if (k != most) packed = packed << 10 | (uint)Math.Clamp(MathF.Round((turn[k] * sign / Root2 + 1f) * 511.5f), 0f, 1023f);
        return packed;
    }

    internal static Quaternion Unpack(uint packed)
    {
        int most = (int)(packed >> 30);
        var turn = new Quaternion();
        float rest = 1f;
        for (int k = 3; k >= 0; k--)
        {
            if (k == most) continue;
            float part = ((packed & 1023) / 511.5f - 1f) * Root2;
            packed >>= 10;
            turn[k] = part;
            rest -= part * part;
        }
        turn[most] = MathF.Sqrt(MathF.Max(0f, rest));
        return turn.Normalized();
    }
}
