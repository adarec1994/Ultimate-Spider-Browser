using Godot;
using System;

namespace SpiderBrowser.Physics;

internal sealed partial class GunTwist : SkeletonModifier3D
{
    private static readonly string[] Back = ["spine", "spine1", "spine2"];
    private const float Follows = 7f, Furthest = 1.5f;
    private readonly int[] _bones = new int[Back.Length];
    private int _right, _left;
    private bool _known, _settled;
    private float _yaw, _pitch;

    internal Vector3 Barrel { get; init; } = Vector3.Down;
    internal Vector3 Way { get; set; } = Vector3.Forward;
    internal float Weight { get; set; }

    internal static Basis Held(Vector3 right, Vector3 left)
    {
        var y = (right - left).Normalized();
        var z = Vector3.Up.Slide(y).Normalized();
        if (z.IsZeroApprox()) z = Vector3.Forward.Slide(y).Normalized();
        return new Basis(y.Cross(z), y, z);
    }

    private static (float Yaw, float Pitch) Heading(Vector3 way) => (MathF.Atan2(-way.X, -way.Z), MathF.Asin(Math.Clamp(way.Y, -1f, 1f)));

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (Weight <= 0.001f || GetSkeleton() is not { } rig)
        {
            _settled = false;
            return;
        }
        if (!_known)
        {
            for (int i = 0; i < Back.Length; ++i) _bones[i] = rig.FindBone(Back[i]);
            (_right, _left, _known) = (rig.FindBone("r_hand"), rig.FindBone("l_hand"), true);
        }
        var (yaw, pitch) = Heading((Held(rig.GetBoneGlobalPose(_right).Origin, rig.GetBoneGlobalPose(_left).Origin) * Barrel).Normalized());
        float share = !_settled || Weight < 0.98f ? 1f : 1f - MathF.Exp(-Follows * (float)delta);
        (_yaw, _pitch, _settled) = (Mathf.LerpAngle(_yaw, yaw, share), Mathf.Lerp(_pitch, pitch, share), true);
        var (toYaw, toPitch) = Heading(Way.Normalized());
        float across = Math.Clamp(Mathf.AngleDifference(_yaw, toYaw), -Furthest, Furthest) * Weight, rise = (toPitch - _pitch) * Weight;
        Span<Quaternion> stood = stackalloc Quaternion[Back.Length];
        for (int i = 0; i < Back.Length; ++i) stood[i] = rig.GetBoneGlobalPose(_bones[i]).Basis.GetRotationQuaternion();
        for (int i = 0; i < Back.Length; ++i)
        {
            float part = (i + 1f) / Back.Length;
            var under = rig.GetBoneGlobalPose(rig.GetBoneParent(_bones[i])).Basis.GetRotationQuaternion();
            var turn = new Quaternion(Vector3.Up, _yaw + across * part) * new Quaternion(Vector3.Right, rise * part) * new Quaternion(Vector3.Up, -_yaw);
            rig.SetBonePoseRotation(_bones[i], (under.Inverse() * turn * stood[i]).Normalized());
        }
    }
}
