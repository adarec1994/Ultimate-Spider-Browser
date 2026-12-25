using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed partial class CarryPose : SkeletonModifier3D
{
    private static readonly string[] Hands = ["bip01_l_prop_hand", "l_prop_hand", "bip01 l prophand", "l_prophand"];
    private const float Elbow = -0.13745117f;
    private readonly List<(int Bone, int Track)> _turns = [];
    private Animation? _clip;
    private float _time, _share;
    private bool _held;
    private Transform3D? _palm, _reach;
    private Transform3D _prop;
    private int _clavicle, _upper, _fore, _hand, _pelvis, _grip;

    public CarryPose() => (Name, Active) = ("CarryPose", false);

    public void Hold(Skeleton3D rig, Animation clip)
    {
        int Find(string name) => rig.FindBone(name);
        (_clavicle, _upper, _fore, _hand, _pelvis, _grip) = (Find("l_clavicle"), Find("l_upperarm"), Find("l_forearm"), Find("l_hand"), Find("pelvis"), Hand(rig));
        _turns.Clear();
        for (int track = 0; track < clip.GetTrackCount(); ++track)
        {
            if (clip.TrackGetType(track) != Animation.TrackType.Rotation3D) continue;
            int bone = rig.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames());
            if (bone >= 0 && _clavicle >= 0 && Under(rig, bone, _clavicle)) _turns.Add((bone, track));
        }
        (_clip, _time, _share, _held, Active, _palm, _reach) = (clip, 0f, 1f, true, true, null, null);
        if (_grip >= 0) _prop = Local(rig, clip, _grip);
        if (_clavicle < 0 || _upper < 0 || _fore < 0 || _hand < 0 || _pelvis < 0 || Local(rig, clip, _hand).Origin.Length() < 1.05f * rig.GetBoneRest(_hand).Origin.Length()) return;
        _turns.RemoveAll(t => t.Bone == _upper || t.Bone == _fore || t.Bone == _hand);
        var reach = Transform3D.Identity;
        for (int bone = _hand; bone >= 0 && bone != _pelvis; bone = rig.GetBoneParent(bone)) reach = Local(rig, clip, bone) * reach;
        _reach = reach;
    }

    private static Transform3D Local(Skeleton3D rig, Animation clip, int bone)
    {
        var pose = rig.GetBoneRest(bone);
        for (int track = 0; track < clip.GetTrackCount(); ++track)
        {
            if (rig.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames()) != bone) continue;
            if (clip.TrackGetType(track) == Animation.TrackType.Rotation3D) pose.Basis = new Basis(clip.RotationTrackInterpolate(track, 0.0).Normalized());
            else if (clip.TrackGetType(track) == Animation.TrackType.Position3D) pose.Origin = clip.PositionTrackInterpolate(track, 0.0);
        }
        return pose;
    }

    private static bool Under(Skeleton3D rig, int bone, int above)
    {
        for (; bone >= 0; bone = rig.GetBoneParent(bone)) if (bone == above) return true;
        return false;
    }

    public void LetGo() => _held = false;

    public static Transform3D? Palm(Skeleton3D rig, CarryPose? arm)
    {
        int hand = Hand(rig);
        if (hand < 0 || !rig.IsInsideTree()) return null;
        var pose = arm is { _held: true, _palm: { } held } ? held : rig.GetBoneGlobalPose(hand);
        return GameSpace.ToGodot((rig.GlobalTransform * pose).Orthonormalized());
    }

    private static int Hand(Skeleton3D rig)
    {
        foreach (string name in Hands)
            if (rig.FindBone(name) is >= 0 and var bone) return bone;
        return -1;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } rig || _clip == null) return;
        _time = (_time + (float)delta) % MathF.Max(0.01f, (float)_clip.Length);
        _share = Mathf.MoveToward(_share, _held ? 1f : 0f, (float)delta / 0.2f);
        if (_share <= 0f && !_held)
        {
            SetDeferred(PropertyName.Active, false);
            return;
        }
        foreach (var (bone, track) in _turns) Turn(rig, bone, _clip.RotationTrackInterpolate(track, _time));
        if (_reach is { } reach) Stretch(rig, rig.GetBoneGlobalPose(_pelvis) * reach);
        if (_grip < 0) return;
        rig.SetBonePosePosition(_grip, rig.GetBonePosePosition(_grip).Lerp(_prop.Origin, _share));
        _palm = rig.GetBoneGlobalPose(_grip);
    }

    private void Turn(Skeleton3D rig, int bone, Quaternion to) => rig.SetBonePoseRotation(bone, rig.GetBonePoseRotation(bone).Normalized().Slerp(to.Normalized(), _share));

    private void Stretch(Skeleton3D rig, Transform3D hand)
    {
        var clavicle = rig.GetBoneGlobalPose(_clavicle);
        float above = rig.GetBoneRest(_fore).Origin.Length(), below = rig.GetBoneRest(_hand).Origin.Length();
        var (upper, fore) = Solve(GameSpace.ToGodot(clavicle), GameSpace.ToGodot(rig.GetBoneRest(_upper).Origin), GameSpace.ToGodot(hand), above, below, Elbow);
        (upper, fore) = (GameSpace.ToGodot(upper), GameSpace.ToGodot(fore));
        Turn(rig, _upper, (clavicle.Basis.Inverse() * upper.Basis).GetRotationQuaternion());
        Turn(rig, _fore, (upper.Basis.Inverse() * fore.Basis).GetRotationQuaternion());
        var held = fore.AffineInverse() * hand;
        Turn(rig, _hand, held.Basis.GetRotationQuaternion());
        rig.SetBonePosePosition(_hand, rig.GetBonePosePosition(_hand).Lerp(held.Origin, _share));
    }

    internal static (Transform3D Upper, Transform3D Fore) Solve(Transform3D clavicle, Vector3 joint, Transform3D hand, float above, float below, float spin)
    {
        var shoulder = clavicle * joint;
        var way = hand.Origin - shoulder;
        float distance = MathF.Max(way.Length(), 1e-6f);
        var x = way / distance;
        float Bend(float near, float far) => Math.Clamp((distance * distance + near * near - far * far) / (2f * near * distance), -1f, 1f);
        float up = Bend(above, below), down = Bend(below, above), across = MathF.Sqrt(1f - up * up), back = MathF.Sqrt(1f - down * down);
        var (first, second, third) = (clavicle.Basis.X, clavicle.Basis.Y, clavicle.Basis.Z);
        float lean = x.Dot(second);
        var plane = x.Cross(second);
        plane = lean < 0f ? plane * (1f + lean) + (first + third) * lean : plane * (1f - lean) + (third - first) * lean;
        var z = x.Cross(plane).Normalized();
        var frame = new Basis(x, z.Cross(x), z);
        float sin = MathF.Sin(spin), cos = MathF.Cos(spin);
        var over = new Vector3(0f, -sin, cos);
        Basis Limb(Vector3 along, Vector3 side) => new(-(frame * along), -(frame * over), -(frame * side));
        var upper = Limb(new Vector3(up, across * cos, across * sin), new Vector3(-across, up * cos, up * sin));
        var fore = Limb(new Vector3(down, -back * cos, -back * sin), new Vector3(back, down * cos, down * sin));
        return (new Transform3D(upper, shoulder), new Transform3D(fore, shoulder + frame * (above * new Vector3(up, across * cos, across * sin))));
    }
}
