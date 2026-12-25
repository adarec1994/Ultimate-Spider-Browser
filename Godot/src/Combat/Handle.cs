using Godot;
using System;

namespace SpiderBrowser.Combat;

internal sealed record Handle(Vector3 Low, Vector3 High, float Apart)
{
    private const uint Interaction = 0x223, Box = 0x221;
    private const int Throw = 3;

    public static Handle? Of(ReadOnlySpan<byte> entity)
    {
        for (int at = 0; at + 104 <= entity.Length; at += 4)
        {
            if (BitConverter.ToUInt32(entity[at..]) != Interaction || BitConverter.ToInt32(entity[(at + 40)..]) != Throw || entity[at + 68] != 1) continue;
            if (BitConverter.ToUInt32(entity[(at + 76)..]) != Box) return null;
            Span<float> box = stackalloc float[6];
            for (int i = 0; i < 6; ++i) box[i] = BitConverter.ToSingle(entity[(at + 80 + 4 * i)..]);
            return new Handle(new Vector3(box[3], box[4], box[5]), new Vector3(box[0], box[1], box[2]), BitConverter.ToSingle(entity[(at + 48)..]));
        }
        return null;
    }

    public bool Reaches(Transform3D pose, Vector3 point)
    {
        var local = pose.AffineInverse() * point;
        return local.X >= Low.X && local.Y >= Low.Y && local.Z >= Low.Z && local.X <= High.X && local.Y <= High.Y && local.Z <= High.Z;
    }

    public static (Vector3 Place, Vector3 Out) Grasp(ILoad load, Vector3 spot, float girth, float apart)
    {
        var pose = load.Pose;
        var half = load.Half;
        int up = MathF.Abs(pose.Basis.X.Normalized().Y) > 0.5f ? 0 : MathF.Abs(pose.Basis.Z.Normalized().Y) > 0.5f ? 2 : 1;
        int one = up == 0 ? 1 : 0, two = up == 2 ? 1 : 2;
        Vector3 above = pose.Basis[up].Normalized(), way = (spot - load.Middle).Slide(above).Normalized();
        if (way.IsZeroApprox()) way = pose.Basis[one].Normalized();
        if (MathF.Abs(way.Dot(pose.Basis[one].Normalized())) < MathF.Sqrt(0.5f)) (one, two) = (two, one);
        Vector3 axis = pose.Basis[one].Normalized(), along = pose.Basis[two].Normalized();
        if (axis.Dot(way) < 0f) axis = -axis;
        float room = MathF.Max(0f, half[two] - 2f * girth), slide = Math.Clamp((spot - load.Middle).Dot(along), -room, room);
        return (load.Middle + axis * (half[one] + apart) + along * slide, axis);
    }
}
