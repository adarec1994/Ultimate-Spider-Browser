using Godot;

namespace SpiderBrowser.Physics;

internal sealed partial class PoseFade : SkeletonModifier3D
{
    private Vector3[] _places = [];
    private Quaternion[] _turns = [];
    private float _time, _left;

    public PoseFade()
    {
        Name = "PoseFade";
        Active = false;
    }

    public void Start(Skeleton3D rig, float time)
    {
        int count = rig.GetBoneCount();
        float still = Active && _places.Length == count ? Influence : 0f;
        if (_places.Length != count) (_places, _turns) = (new Vector3[count], new Quaternion[count]);
        for (int i = 0; i < count; ++i)
        {
            Vector3 place = rig.GetBonePosePosition(i);
            var turn = rig.GetBonePoseRotation(i).Normalized();
            (_places[i], _turns[i]) = still > 0f ? (place.Lerp(_places[i], still), turn.Slerp(_turns[i], still).Normalized()) : (place, turn);
        }
        _time = _left = time;
        Influence = 1f;
        Active = time > 0f;
    }

    public void Stop() => Active = false;

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } rig || _places.Length != rig.GetBoneCount()) return;
        for (int i = 0; i < _places.Length; ++i)
        {
            rig.SetBonePosePosition(i, _places[i]);
            rig.SetBonePoseRotation(i, _turns[i]);
        }
        _left -= (float)delta;
        if (_left <= 0f) SetDeferred(PropertyName.Active, false);
        else Influence = _left / _time;
    }
}
