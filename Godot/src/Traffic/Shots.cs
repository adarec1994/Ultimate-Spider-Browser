using Godot;
using SpiderBrowser.Online;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Traffic;

[Flags]
internal enum Looks : ushort
{
    None = 0, Shown = 1, Webbed = 2, Fights = 4, Armed = 8, Warns = 16, Marked = 32, Hidden = 64, Tied = 128, Rounds = 256, Limp = 512, Inside = 1024, Asleep = 2048,
    Hung = 4096, Overlooked = 8192, Aimed = 16384
}

internal abstract class Glimpse
{
    public float When;
    public Vector3 At;
    public Quaternion Turn = Quaternion.Identity;
}

internal sealed class PersonGlimpse : Glimpse
{
    public Looks Looks;
    public uint Clip;
    public float Time, Rate, Left, Most;
    public byte Plays, Stance;
    public Vector3 Aims, Perch, Rope;
    public Quaternion[] Limbs = [];
    public List<(byte Bone, Vector3 At)> Moves = [];

    public bool Is(Looks what) => (Looks & what) != 0;

    public void Write(BinaryWriter to)
    {
        to.Write((ushort)Looks);
        to.Point(At);
        to.Turn(Turn);
        to.Write(Clip);
        to.Small(Time);
        to.Small(Rate);
        to.Write(Plays);
        to.Write(Stance);
        to.Small(Left);
        to.Small(Most);
        if (Is(Looks.Aimed)) to.Way(Aims);
        if (Is(Looks.Hung))
        {
            to.Point(Perch);
            to.Point(Rope);
        }
        if (!Is(Looks.Limp)) return;
        to.Write((byte)Limbs.Length);
        foreach (var limb in Limbs) to.Turn(limb);
        to.Write((byte)Math.Min(Moves.Count, 8));
        for (int i = 0; i < Moves.Count && i < 8; i++)
        {
            to.Write(Moves[i].Bone);
            to.Way(Moves[i].At);
        }
    }

    public static PersonGlimpse Read(BinaryReader from, float when)
    {
        var seen = new PersonGlimpse
        {
            When = when, Looks = (Looks)from.ReadUInt16(), At = from.Point(), Turn = from.Turn(), Clip = from.ReadUInt32(), Time = from.Small(), Rate = from.Small(),
            Plays = from.ReadByte(), Stance = from.ReadByte(), Left = from.Small(), Most = from.Small()
        };
        if (seen.Is(Looks.Aimed)) seen.Aims = from.Way();
        if (seen.Is(Looks.Hung)) (seen.Perch, seen.Rope) = (from.Point(), from.Point());
        if (!seen.Is(Looks.Limp)) return seen;
        seen.Limbs = new Quaternion[from.ReadByte()];
        for (int i = 0; i < seen.Limbs.Length; i++) seen.Limbs[i] = from.Turn();
        int moves = from.ReadByte();
        for (int i = 0; i < moves; i++) seen.Moves.Add((from.ReadByte(), from.Way()));
        return seen;
    }
}

internal sealed class WalkerGlimpse : Glimpse
{
    public bool Female, Swallowed, Held;
    public byte Clip, Plays, Mood;
    public ushort Look;
    public float Speed;

    public void Write(BinaryWriter to)
    {
        to.Write((byte)((Female ? 1 : 0) | (Swallowed ? 2 : 0) | (Held ? 4 : 0)));
        to.Point(At);
        to.Turn(Turn);
        to.Write(Clip);
        to.Write(Plays);
        to.Write(Mood);
        to.Write(Look);
        to.Small(Speed);
    }

    public static WalkerGlimpse Read(BinaryReader from, float when)
    {
        byte flags = from.ReadByte();
        return new WalkerGlimpse
        {
            When = when, Female = (flags & 1) != 0, Swallowed = (flags & 2) != 0, Held = (flags & 4) != 0, At = from.Point(), Turn = from.Turn(), Clip = from.ReadByte(),
            Plays = from.ReadByte(), Mood = from.ReadByte(), Look = from.ReadUInt16(), Speed = from.Small()
        };
    }
}

[Flags]
internal enum CarLooks : byte { None = 0, Parked = 1, Siren = 2, Burning = 4, Loose = 8, Beacons = 16, Hidden = 32, Quiet = 64 }

internal sealed class CarGlimpse : Glimpse
{
    public CarLooks Looks;
    public CarStyle Style;
    public float Speed, Steer, Pitch, Roll;
    public byte Damage;
    public ushort Left, Most;

    public bool Is(CarLooks what) => (Looks & what) != 0;

    public void Write(BinaryWriter to)
    {
        to.Write((byte)Looks);
        to.Write((byte)(Style.Nose | Style.Tail << 2 | (Style.Police ? 16 : 0)));
        to.Write((byte)Style.Paint);
        to.Point(At);
        to.Turn(Turn);
        to.Small(Speed);
        to.Write((sbyte)Math.Clamp(Steer * 127f, -127f, 127f));
        to.Write((sbyte)Math.Clamp(Pitch * 200f, -127f, 127f));
        to.Write((sbyte)Math.Clamp(Roll * 200f, -127f, 127f));
        to.Write(Damage);
        to.Write(Left);
        to.Write(Most);
    }

    public static CarGlimpse Read(BinaryReader from, float when)
    {
        var looks = (CarLooks)from.ReadByte();
        byte style = from.ReadByte(), paint = from.ReadByte();
        return new CarGlimpse
        {
            When = when, Looks = looks, Style = new CarStyle(Math.Min(style & 3, 2), Math.Min(style >> 2 & 3, 2), Math.Min(paint, (byte)12), (style & 16) != 0), At = from.Point(), Turn = from.Turn(),
            Speed = from.Small(), Steer = from.ReadSByte() / 127f, Pitch = from.ReadSByte() / 200f, Roll = from.ReadSByte() / 200f, Damage = from.ReadByte(), Left = from.ReadUInt16(), Most = from.ReadUInt16()
        };
    }
}

internal sealed class ShotGlimpse : Glimpse
{
    public ushort By;
    public byte Arm;

    public void Write(BinaryWriter to)
    {
        to.Write(By);
        to.Write(Arm);
        to.Point(At);
        to.Turn(Turn);
    }

    public static ShotGlimpse Read(BinaryReader from, float when) => new() { When = when, By = from.ReadUInt16(), Arm = from.ReadByte(), At = from.Point(), Turn = from.Turn() };
}

internal sealed class Track<T> where T : Glimpse
{
    private const float Apart = 25f;
    private readonly List<T> _seen = [];
    public T? Last => _seen.Count > 0 ? _seen[^1] : null;
    public float Gone = float.PositiveInfinity;

    public void Add(T one)
    {
        if (one.When >= Gone) Gone = float.PositiveInfinity;
        int at = _seen.Count;
        while (at > 0 && _seen[at - 1].When > one.When) at--;
        if (at > 0 && _seen[at - 1].When == one.When) return;
        _seen.Insert(at, one);
        if (_seen.Count > 40) _seen.RemoveAt(0);
    }

    public (T From, T To, float Share)? At(float when, float patience)
    {
        while (_seen.Count > 1 && _seen[1].When <= when) _seen.RemoveAt(0);
        if (_seen.Count == 0 || when >= Gone) return null;
        var from = _seen[0];
        if (from.When > when) return _seen[0].When - when > 0.5f ? null : (from, from, 0f);
        if (_seen.Count == 1) return when - from.When > patience ? null : (from, from, 0f);
        var to = _seen[1];
        float span = to.When - from.When;
        if (from.At.DistanceSquaredTo(to.At) > Apart * Apart) return (from, from, 0f);
        return (from, to, span > 0f ? Math.Clamp((when - from.When) / span, 0f, 1f) : 0f);
    }
}
