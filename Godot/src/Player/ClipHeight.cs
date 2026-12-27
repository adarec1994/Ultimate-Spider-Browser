using Godot;
using SpiderBrowser.Models;
using System;

namespace SpiderBrowser.Player;

internal sealed class ClipHeight
{
    internal enum Rule { Keeps, Treads, Rests }

    private const float Rate = 30f;
    private readonly (NodePath Path, int Parent, Vector3 Place, Quaternion Turn)[] _bones;
    private readonly Transform3D[] _whole;
    private readonly float _stature;

    internal ClipHeight(Skeleton3D rig, float stature)
    {
        _stature = stature;
        _bones = new (NodePath, int, Vector3, Quaternion)[rig.GetBoneCount()];
        _whole = new Transform3D[_bones.Length];
        for (int i = 0; i < _bones.Length; ++i)
        {
            var rest = rig.GetBoneRest(i);
            _bones[i] = (new NodePath($"{rig.Name}:{rig.GetBoneName(i)}"), rig.GetBoneParent(i), rest.Origin, rest.Basis.GetRotationQuaternion());
        }
    }

    internal void Level(Animation clip, Rule rule)
    {
        if (rule == Rule.Keeps) return;
        var places = Array.ConvertAll(_bones, b => clip.FindTrack(b.Path, Animation.TrackType.Position3D));
        var turns = Array.ConvertAll(_bones, b => clip.FindTrack(b.Path, Animation.TrackType.Rotation3D));
        int top = Array.FindIndex(_bones, b => b.Parent < 0), track = places[top], frames = Math.Max(1, (int)MathF.Round((float)clip.Length * Rate));
        if (track < 0) return;
        var path = RootPath.Of(clip);
        var raised = new float[frames + 1];
        var moved = new Vector3[frames + 1];
        for (int i = 0; i <= frames; ++i)
        {
            float time = When(i), under = -_stature - Lowest(clip, places, turns, time);
            raised[i] = rule == Rule.Rests ? under : MathF.Max((path?.Floor(time) ?? _stature) - _stature, under);
            moved[i] = clip.PositionTrackInterpolate(track, time) + Vector3.Up * raised[i];
        }
        for (int key = clip.TrackGetKeyCount(track) - 1; key >= 0; --key) clip.TrackRemoveKey(track, key);
        for (int i = 0; i <= frames; ++i) clip.PositionTrackInsertKey(track, When(i), moved[i]);
        RootPath.Flatten(clip, _stature, raised, Rate);

        float When(int frame) => frame == frames ? (float)clip.Length : MathF.Min(frame / Rate, (float)clip.Length);
    }

    private float Lowest(Animation clip, int[] places, int[] turns, float time)
    {
        float least = float.MaxValue;
        for (int i = 0; i < _bones.Length; ++i)
        {
            var (_, parent, place, turn) = _bones[i];
            var own = new Transform3D(new Basis(turns[i] < 0 ? turn : clip.RotationTrackInterpolate(turns[i], time)), places[i] < 0 ? place : clip.PositionTrackInterpolate(places[i], time));
            _whole[i] = parent < 0 ? own : _whole[parent] * own;
            least = MathF.Min(least, _whole[i].Origin.Y);
        }
        return least;
    }
}
