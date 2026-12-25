using Godot;
using System;
using System.Collections.Generic;
using System.IO;

namespace SpiderBrowser.Story;

internal sealed class InteractFile
{
    public const int Approach = 0, Grab = 1, Act = 2, Lower = 3, Win = 4, Lose = 5, Hold = 6, SetDown = 7;

    public readonly record struct Zone(float Centre, float Width, float Edge, float Fill, float Drain, float Start, float Next);

    public Transform3D? Spot { get; }
    public bool Strength { get; }
    public bool PutsBack { get; }
    public float Difficulty { get; }
    public uint Strain { get; }
    public Zone[] Zones { get; } = [];
    public (uint Sound, float Mark, float Slowest, float Fastest, bool Up)[] Cues { get; } = [];
    public string Bone { get; } = "";
    private readonly Dictionary<int, (uint Own, uint Other)> _clips = [];

    public (uint Own, uint Other) this[int part] => _clips.GetValueOrDefault(part);
    public bool Has(int part) => _clips.ContainsKey(part);

    public InteractFile(byte[] data)
    {
        if (data.Length < 96) throw new InvalidDataException("not an interaction");
        float F(int at) => BitConverter.ToSingle(data, at);
        uint U(int at) => BitConverter.ToUInt32(data, at);
        if (U(0) != 0xCDCDCDCD)
        {
            var turn = new Quaternion(F(12), F(16), F(20), F(24)).Normalized().Inverse();
            Spot = new Transform3D(new Basis(turn), new Vector3(F(0), F(4), F(8)));
        }
        (Strength, PutsBack, Difficulty, Strain) = (data[48] != 0, data[49] != 0, F(52), U(68));
        for (int at = 80; at + 24 <= data.Length; at += 4)
            if (U(at) == 0x92 && U(at + 4) == 0x1C001ACE) _clips[(int)U(at + 20)] = (U(at + 8), U(at + 12));
        int tail = data.Length;
        while (tail > 0 && data[tail - 1] is 0xA1 or 0) tail--;
        int head = tail;
        while (head > 80 && data[head - 1] is >= 0x20 and < 0x7F) head--;
        if (tail - head is >= 3 and < 40) Bone = System.Text.Encoding.ASCII.GetString(data, head, tail - head);
        uint zones = data.Length >= 160 ? U(152) : 0, cues = U(88);
        if (zones > 8 || cues > 256 || data.Length < 160 + 32 * zones + 24 * cues) return;
        Zones = new Zone[zones];
        Cues = new (uint, float, float, float, bool)[cues];
        int from = data.Length - 28 * (int)zones;
        for (int i = 0, at = from; i < zones; ++i, at += 28) Zones[i] = new Zone(F(at), F(at + 4), F(at + 8), F(at + 12), F(at + 16), F(at + 20), F(at + 24));
        for (int i = 0, at = from - 4 * (int)zones - 20 * (int)cues; i < cues; ++i, at += 20) Cues[i] = (U(at), F(at + 4), F(at + 8), F(at + 12), data[at + 17] != 0);
    }
}

internal sealed class Interaction
{
    public const int Generic = 0, Rescue = 1, Attach = 2, Throw = 3;
    public const int Pressed = 0, Forced = 4, Itself = 5, Held = 6;

    public required int Id { get; init; }
    public required int Kind { get; init; }
    public required InteractFile File { get; init; }
    public int Button, Side;
    public Traffic.CarCombat? Deck;
    public bool Once, AnyWay, Enabled = true;
    public readonly List<(bool Relative, Vector3 Centre, Vector3 Half, float Radius)> Spots = [];
    public readonly HashSet<StoryEntity> Only = [];

    public bool Reaches(StoryEntity owner, Vector3 point)
    {
        foreach (var (relative, centre, half, radius) in Spots)
        {
            if (radius > 0f)
            {
                if (point.DistanceSquaredTo(relative ? owner.Pose * centre : centre) <= radius * radius) return true;
                continue;
            }
            var local = (relative ? owner.Pose.AffineInverse() * point : point) - centre;
            if (MathF.Abs(local.X) <= half.X && MathF.Abs(local.Y) <= half.Y && MathF.Abs(local.Z) <= half.Z) return true;
        }
        return false;
    }
}

internal sealed class Interactable(StoryEntity owner)
{
    public StoryEntity Owner => owner;
    public readonly List<Interaction> Interactions = [];
    public Interaction? this[int id] => Interactions.Find(i => i.Id == id);
}
