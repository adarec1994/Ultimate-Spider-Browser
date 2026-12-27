using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed class Fists
{
    private const float Rate = 30f, Least = 0.6f, Most = 1.25f;
    private readonly Skeleton3D _rig;
    private readonly List<(NodePath Path, Quaternion Turn)> _fingers = [];
    private readonly List<(int Hand, Vector3 Points)> _hands = [];

    internal Fists(Skeleton3D rig, Animation stance)
    {
        _rig = rig;
        for (int bone = 0; bone < rig.GetBoneCount(); ++bone)
            if (rig.GetBoneName(bone).Contains("_finger_") && stance.FindTrack(PathOf(bone), Animation.TrackType.Rotation3D) is >= 0 and var track)
                _fingers.Add((PathOf(bone), stance.RotationTrackInterpolate(track, 0)));
        foreach (string side in new[] { "l_", "r_" })
        {
            int hand = rig.FindBone(side + "hand"), knuckle = rig.FindBone(side + "finger_2_0");
            if (hand < 0 || knuckle < 0) continue;
            var rest = rig.GetBoneGlobalRest(hand);
            _hands.Add((hand, (rest.Basis.Inverse() * (rig.GetBoneGlobalRest(knuckle).Origin - rest.Origin)).Normalized()));
        }
    }

    private NodePath PathOf(int bone) => new($"{_rig.Name}:{_rig.GetBoneName(bone)}");

    private static void Rewrite(Animation clip, int track, Func<int, Quaternion> turn, int frames)
    {
        for (int key = clip.TrackGetKeyCount(track) - 1; key >= 0; --key) clip.TrackRemoveKey(track, key);
        for (int i = 0; i <= frames; ++i) clip.RotationTrackInsertKey(track, When(clip, i, frames), turn(i));
    }

    private static float When(Animation clip, int frame, int frames) => frame == frames ? (float)clip.Length : MathF.Min(frame / Rate, (float)clip.Length);

    internal void Close(Animation clip)
    {
        foreach (var (path, turn) in _fingers)
            if (clip.FindTrack(path, Animation.TrackType.Rotation3D) is >= 0 and var track) Rewrite(clip, track, _ => turn, 0);
    }

    internal void Dig(Animation clip)
    {
        int frames = Math.Max(1, (int)MathF.Round((float)clip.Length * Rate));
        foreach (var (hand, points) in _hands)
        {
            int track = clip.FindTrack(PathOf(hand), Animation.TrackType.Rotation3D);
            if (track < 0) continue;
            var straight = _rig.GetBoneRest(hand).Basis.GetRotationQuaternion();
            var turns = new Quaternion[frames + 1];
            for (int i = 0; i <= frames; ++i)
            {
                var arm = Carnage.Stance(clip, _rig, _rig.GetBoneParent(hand), When(clip, i, frames)).Basis.GetRotationQuaternion();
                var held = arm * straight;
                var way = held * points;
                var flat = way.Slide(Vector3.Up);
                flat = flat.LengthSquared() > 1e-4f ? flat.Normalized() : Vector3.Forward;
                float dips = Math.Clamp(MathF.Asin(Math.Clamp(-way.Y, -1f, 1f)), Least, Most);
                turns[i] = (arm.Inverse() * new Quaternion(way, flat * MathF.Cos(dips) + Vector3.Down * MathF.Sin(dips)) * held).Normalized();
            }
            Rewrite(clip, track, i => turns[i], frames);
        }
    }
}
