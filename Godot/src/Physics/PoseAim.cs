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
    private readonly Func<float> _clock;
    private readonly Dictionary<AimedClip, Corner[]> _known = [];
    public int Above { get; init; } = -1;
    public float Legs { get; set; } = 1f;
    public Basis Further { get; set; } = Basis.Identity;
    public bool Seamless { get; init; }
    private bool[]? _part;
    private readonly Dictionary<int, Quaternion> _shown = [], _before = [];
    private float _over = 1f;
    private AimedClip? _aim;
    private float _across, _up, _time, _share;
    private bool _fading;
    private Quaternion[] _plain = [], _told = [];

    internal Quaternion[] Aiming => Active && _aim != null ? _told : [];

    public PoseAim(AnimationPlayer player, Func<float>? clock = null)
    {
        (_player, Name, Active) = (player, "PoseAim", false);
        _clock = clock ?? (() => (float)_player.CurrentAnimationPosition);
    }

    public void Follow(AimedClip? aim, float across, float up)
    {
        if (aim == null)
        {
            _fading = true;
            return;
        }
        if (Seamless && Active && _aim != null && _aim != aim)
        {
            _before.Clear();
            foreach (var (bone, turned) in _shown) _before[bone] = turned;
            (_aim, _over) = (aim, 0f);
        }
        else if (_aim != aim || !Active) (_aim, _share, _over, Influence) = (aim, 0f, 1f, 0f);
        (_across, _up, _fading, Active) = (across, up, false, true);
        _time = _clock();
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
        if (_plain.Length != rig.GetBoneCount()) (_plain, _told) = (new Quaternion[rig.GetBoneCount()], new Quaternion[rig.GetBoneCount()]);
        for (int bone = 0; bone < _plain.Length; ++bone) _plain[bone] = rig.GetBonePoseRotation(bone);
        for (int bone = 0; bone < corners[0].Turns.Length; ++bone)
        {
            float share = Above < 0 || Belongs(rig, bone) ? 1f : Legs;
            if (share <= 0f || bone == Above) continue;
            if (Aims(corners, bone) is { } turned) Turn(rig, bone, share >= 1f ? turned : rig.GetBonePoseRotation(bone).Slerp(turned, share).Normalized());
            if (!Array.TrueForAll(corners, c => c.Places[bone] >= 0)) continue;
            var place = Placed(corners[0], corners[1], bone).Lerp(Placed(corners[2], corners[3], bone), _up);
            rig.SetBonePosePosition(bone, share >= 1f ? place : rig.GetBonePosePosition(bone).Lerp(place, share));
        }
        if (Above >= 0 && Aims(corners, Above) is { } first)
        {
            var stands = Quaternion.Identity;
            int under = rig.GetBoneParent(Above);
            for (int bone = under; bone >= 0; bone = rig.GetBoneParent(bone)) stands = (Aims(corners, bone) ?? rig.GetBonePoseRotation(bone)) * stands;
            var now = under >= 0 ? rig.GetBoneGlobalPose(under).Basis.GetRotationQuaternion() : Quaternion.Identity;
            Turn(rig, Above, (now.Inverse() * Further.GetRotationQuaternion() * stands * first).Normalized());
        }
        for (int bone = 0; bone < _told.Length; ++bone) _told[bone] = _plain[bone].Slerp(rig.GetBonePoseRotation(bone), Influence).Normalized();
        _over = MathF.Min(1f, _over + (float)delta / Settling);
        _share = Mathf.MoveToward(_share, _fading ? 0f : 1f, (float)delta / Settling);
        if (_fading && _share <= 0f) SetDeferred(PropertyName.Active, false);
        SetDeferred(PropertyName.Influence, _share);
    }

    private void Turn(Skeleton3D rig, int bone, Quaternion turned)
    {
        if (Seamless)
        {
            if (_over < 1f && _before.TryGetValue(bone, out var before)) turned = before.Slerp(turned, _over).Normalized();
            _shown[bone] = turned;
        }
        rig.SetBonePoseRotation(bone, turned);
    }

    private Quaternion? Aims(Corner[] corners, int bone) =>
        Array.TrueForAll(corners, c => c.Turns[bone] >= 0) ? Mixed(corners[0], corners[1], bone).Slerp(Mixed(corners[2], corners[3], bone), _up).Normalized() : null;

    private bool Belongs(Skeleton3D rig, int bone)
    {
        if (_part == null)
        {
            _part = new bool[rig.GetBoneCount()];
            for (int i = 0; i < _part.Length; ++i)
                for (int on = i; on >= 0 && !_part[i]; on = rig.GetBoneParent(on)) _part[i] = on == Above;
        }
        return _part[bone];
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
