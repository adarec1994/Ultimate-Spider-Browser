using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Physics;

internal sealed partial class PoseAim : SkeletonModifier3D
{
    private const float Settling = 0.1f;

    private sealed class Corner
    {
        public readonly Animation Clip;
        public readonly int[] Turns, Places;

        public Corner(Animation clip, Skeleton3D rig)
        {
            Clip = clip;
            (Turns, Places) = (new int[rig.GetBoneCount()], new int[rig.GetBoneCount()]);
            Array.Fill(Turns, -1);
            Array.Fill(Places, -1);
            for (int track = 0; track < clip.GetTrackCount(); ++track)
            {
                if (rig.FindBone(clip.TrackGetPath(track).GetConcatenatedSubNames()) is not (>= 0 and var bone)) continue;
                if (clip.TrackGetType(track) == Animation.TrackType.Rotation3D) Turns[bone] = track;
                else if (clip.TrackGetType(track) == Animation.TrackType.Position3D) Places[bone] = track;
            }
        }
    }

    private readonly AnimationPlayer _player;
    private readonly Dictionary<AimedClip, Corner[]> _known = [];
    private AimedClip? _aim;
    private float _across, _up, _time, _share;
    private bool _fading;

    public PoseAim(AnimationPlayer player)
    {
        (_player, Name, Active) = (player, "PoseAim", false);
    }

    public void Follow(AimedClip? aim, float across, float up)
    {
        if (aim == null)
        {
            _fading = true;
            return;
        }
        if (_aim != aim || !Active) (_aim, _share, Influence) = (aim, 0f, 0f);
        (_across, _up, _fading, Active) = (across, up, false, true);
        _time = (float)_player.CurrentAnimationPosition;
    }

    public void Stop() => (_aim, Active) = (null, false);

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (_aim is not { } aim || GetSkeleton() is not { } rig) return;
        if (!_known.TryGetValue(aim, out var corners))
        {
            Corner Of(string clip) => new(_player.GetAnimation(clip), rig);
            Corner low = Of(aim.LowLeft), high = Of(aim.HighLeft);
            _known[aim] = corners = [low, aim.LowRight == aim.LowLeft ? low : Of(aim.LowRight), high, aim.HighRight == aim.HighLeft ? high : Of(aim.HighRight)];
        }
        for (int bone = 0; bone < corners[0].Turns.Length; ++bone)
        {
            if (Array.TrueForAll(corners, c => c.Turns[bone] >= 0))
                rig.SetBonePoseRotation(bone, Mixed(corners[0], corners[1], bone).Slerp(Mixed(corners[2], corners[3], bone), _up).Normalized());
            if (Array.TrueForAll(corners, c => c.Places[bone] >= 0))
                rig.SetBonePosePosition(bone, Placed(corners[0], corners[1], bone).Lerp(Placed(corners[2], corners[3], bone), _up));
        }
        _share = Mathf.MoveToward(_share, _fading ? 0f : 1f, (float)delta / Settling);
        if (_fading && _share <= 0f) SetDeferred(PropertyName.Active, false);
        SetDeferred(PropertyName.Influence, _share);
    }

    private Quaternion Mixed(Corner left, Corner right, int bone)
    {
        var from = Turned(left, bone);
        return left == right ? from : from.Slerp(Turned(right, bone), _across).Normalized();
    }

    private Quaternion Turned(Corner corner, int bone) => corner.Clip.RotationTrackInterpolate(corner.Turns[bone], _time).Normalized();

    private Vector3 Placed(Corner left, Corner right, int bone)
    {
        var from = left.Clip.PositionTrackInterpolate(left.Places[bone], _time);
        return left == right ? from : from.Lerp(right.Clip.PositionTrackInterpolate(right.Places[bone], _time), _across);
    }
}
