using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Carnage
{
    private const int Knots = 6;
    private const float Rate = 30f, Blends = 0.14f, Girth = 0.3f, Thick = 0.55f, Stabs = 0.2f;
    private static readonly string[] Arms = ["UpLeftTent", "UpRightTent", "LowLeftTent", "LowRightTent"];

    private sealed class Limb(SymbioteChain chain, (Vector3[] Path, float Width)[] sway, float side, bool upper)
    {
        public SymbioteChain Chain => chain;
        public (Vector3[] Path, float Width)[] Sway => sway;
        public float Side => side;
        public bool Upper => upper;
        public readonly Vector3[] Path = new Vector3[Knots];
        public float Width, Hold;
    }

    private readonly List<Limb> _arms = [];
    private readonly Vector3[] _shown = new Vector3[Knots], _aims = new Vector3[Knots];
    private HashSet<string> _bare = [];
    private int _back;

    internal void Limbs(Skeleton3D rig, Animation idle, HashSet<string> bare, RootPath? slam)
    {
        (_bare, _choreography, _back) = (bare, slam, rig.FindBone("spine2"));
        int frames = Math.Max(1, (int)MathF.Round((float)idle.Length * Rate));
        var backs = new Transform3D[frames];
        for (int i = 0; i < frames; ++i) backs[i] = Stance(idle, rig, _back, i / Rate).AffineInverse();
        for (int arm = 0; arm < Arms.Length; ++arm)
        {
            if (rig.GetNodeOrNull<SymbioteChain>(Arms[arm]) is not { } chain) continue;
            Vector3 Read(string what, float time) => idle.FindTrack(new NodePath($"{rig.Name}/{Arms[arm]}:{what}"), Animation.TrackType.Value) is >= 0 and var track ? idle.ValueTrackInterpolate(track, time).AsVector3() : Vector3.Zero;
            var sway = new (Vector3[], float)[frames];
            for (int i = 0; i < frames; ++i)
            {
                var path = new Vector3[Knots];
                for (int k = 0; k < Knots; ++k) path[k] = backs[i] * Read("Point" + (k + 1), i / Rate);
                sway[i] = (path, Read(nameof(SymbioteChain.Profile), i / Rate).X);
            }
            _arms.Add(new Limb(chain, sway, arm % 2 == 0 ? -1f : 1f, arm < 2));
        }
    }

    internal static Transform3D Stance(Animation clip, Skeleton3D rig, int bone, float time)
    {
        var whole = Transform3D.Identity;
        for (; bone >= 0; bone = rig.GetBoneParent(bone))
        {
            var path = new NodePath($"{rig.Name}:{rig.GetBoneName(bone)}");
            int turn = clip.FindTrack(path, Animation.TrackType.Rotation3D), place = clip.FindTrack(path, Animation.TrackType.Position3D);
            var rest = rig.GetBoneRest(bone);
            whole = new Transform3D(new Basis(turn >= 0 ? clip.RotationTrackInterpolate(turn, time) : rest.Basis.GetRotationQuaternion()), place >= 0 ? clip.PositionTrackInterpolate(place, time) : rest.Origin) * whole;
        }
        return whole;
    }

    private bool Bare => Motion.Clips.TryGetValue(Motion.Playback.GetCurrentNode().ToString(), out var clip) && _bare.Contains(clip.AsString());

    private void Writhes(float dt)
    {
        if (_arms.Count == 0) return;
        var inside = Rig.GlobalTransform.AffineInverse();
        var back = Rig.GetBoneGlobalPose(_back);
        bool bare = Bare;
        var car = Heaved;
        foreach (var arm in _arms)
        {
            var chain = arm.Chain;
            float width = chain.Profile.X, frame = _clock * Rate % arm.Sway.Length;
            for (int k = 0; k < Knots; ++k) _shown[k] = Point(chain, k);
            var (here, thick) = arm.Sway[(int)frame];
            var next = arm.Sway[((int)frame + 1) % arm.Sway.Length].Path;
            bool sways = bare || width < 0.01f;
            var root = Rig.GlobalTransform * (sways ? back * here[0].Lerp(next[0], frame % 1f) : _shown[0]);
            bool wants = true;
            if (car is var (load, state, time, mark, _)) Lifted(arm, root, load, state.StartsWith("Prep", StringComparison.Ordinal) ? Math.Clamp(time / MathF.Max(mark, 0.05f), 0f, 1f) : 1f);
            else if (_hold == Hold.Casts && _sought is { } sought && (arm.Upper || !_far)) Cast(arm, root, Place(sought), Math.Clamp(_time / (_far ? HooksFar : HooksNear), 0f, 1f));
            else if (_prey?.Held is { } held && _hold != Hold.Slams && (arm.Upper || _hold == Hold.Drains))
            {
                if (arm.Upper) Coil(arm, root, held);
                else thick = Stab(arm, root, held);
            }
            else if (bare)
                for (int k = 0; k < Knots; ++k) _aims[k] = Rig.GlobalTransform * (back * here[k].Lerp(next[k], frame % 1f));
            else wants = false;
            arm.Hold = Mathf.MoveToward(arm.Hold, wants ? 1f : 0f, dt / Blends);
            if (wants)
            {
                for (int k = 0; k < Knots; ++k) arm.Path[k] = inside * _aims[k];
                arm.Width = MathF.Max(thick, width);
            }
            if (arm.Hold <= 0f) continue;
            float share = arm.Hold * arm.Hold * (3f - 2f * arm.Hold);
            bool grows = width < 0.01f;
            for (int k = 0; k < Knots; ++k) _shown[k] = grows ? arm.Path[k] : _shown[k].Lerp(arm.Path[k], share);
            chain.Lay(Transform3D.Identity, _shown, grows ? arm.Width * share : Mathf.Lerp(width, arm.Width, share));
        }
    }

    private static Vector3 Point(SymbioteChain chain, int knot) => knot switch { 0 => chain.Point1, 1 => chain.Point2, 2 => chain.Point3, 3 => chain.Point4, 4 => chain.Point5, _ => chain.Point6 };

    private void Cast(Limb arm, Vector3 root, Vector3 goal, float grown)
    {
        var way = goal - root;
        var side = way.Cross(Up).Normalized() * arm.Side;
        float length = way.Length(), bow = MathF.Min(0.9f, 0.22f * length) * (arm.Upper ? 1f : 0.6f);
        for (int k = 0; k < Knots; ++k)
        {
            float along = k / (Knots - 1f) * grown, arch = MathF.Sin(along * Mathf.Pi);
            _aims[k] = root + way * along + side * (bow * arch) + Up * (bow * 0.7f * arch * (arm.Upper ? 1f : -0.3f));
        }
    }

    private void Coil(Limb arm, Vector3 root, Transform3D body)
    {
        var axis = body.Basis.Y.Normalized();
        var near = (root - body.Origin).Slide(axis);
        near = near.LengthSquared() > 1e-4f ? near.Normalized() : body.Basis.Z.Normalized();
        float high = arm.Side < 0f ? Thick * 0.62f : Thick * 0.18f;
        for (int k = 2; k < Knots; ++k)
            _aims[k] = body.Origin + axis * (high - 0.075f * (k - 2)) + near.Rotated(axis, arm.Side * (0.5f + 1.85f * (k - 2))) * Girth;
        var away = _aims[2] - root;
        _aims[0] = root;
        _aims[1] = root + away * 0.42f + Up * (0.22f + 0.1f * away.Length()) + away.Cross(Up).Normalized() * (arm.Side * 0.3f);
    }

    private float Stab(Limb arm, Vector3 root, Transform3D body)
    {
        var chest = body.Origin + body.Basis.Y.Normalized() * (0.34f + 0.1f * arm.Side);
        var aside = Level.Cross(Up) * arm.Side;
        float grown = Math.Clamp(_time / Sinks, 0f, 1f), pulse = MathF.Sin(_clock * 19f + arm.Side);
        var tip = root.Lerp(chest, grown);
        for (int k = 0; k < Knots; ++k)
        {
            float along = k / (Knots - 1f), arch = MathF.Sin(along * Mathf.Pi);
            _aims[k] = root.Lerp(tip, along) + aside * (0.62f * arch) - Up * (0.25f * arch) + (Up * MathF.Sin(along * 9f - _clock * 16f) + aside * MathF.Cos(along * 8f - _clock * 13f)) * (0.05f * arch);
        }
        return Stabs * (1f + 0.35f * pulse);
    }

    private void Lifted(Limb arm, Vector3 root, ILoad load, float grown)
    {
        var pose = GameSpace.ToGodot(load.Pose);
        var middle = GameSpace.ToGodot(load.Middle);
        Vector3 far = pose.Basis.Z.Normalized(), wide = pose.Basis.X.Normalized(), tall = pose.Basis.Y.Normalized();
        if (load.Half.X > load.Half.Z) (far, wide) = (wide, far);
        float length = MathF.Max(load.Half.X, load.Half.Z), width = MathF.Min(load.Half.X, load.Half.Z);
        var to = middle - root;
        float end = MathF.Abs(far.Dot(Level)) > 0.7f ? 0f : 1f;
        var side = Level.Cross(Up) * arm.Side;
        var along = side.Dot(far) >= 0f ? far : -far;
        var across = side.Dot(wide) >= 0f ? wide : -wide;
        float spread = arm.Upper ? 0.55f : 0.25f;
        var edge = end > 0f ? middle + along * (length * spread) - wide * (MathF.Sign(wide.Dot(to)) * width) : middle + across * width - far * (MathF.Sign(far.Dot(to)) * length * (spread - 0.2f));
        var under = edge.Lerp(middle, 0.55f) - tall * (load.Half.Y + 0.06f);
        _aims[0] = root;
        _aims[1] = root + (edge - root) * 0.3f + side * (arm.Upper ? 0.55f : 0.8f) + Up * (arm.Upper ? 0.35f : -0.1f);
        _aims[2] = root + (edge - root) * 0.68f + side * 0.35f;
        _aims[3] = edge + (edge - middle).Slide(tall).Normalized() * 0.1f;
        _aims[4] = edge.Lerp(under, 0.5f) - tall * (load.Half.Y * 0.4f);
        _aims[5] = under;
        if (grown >= 1f) return;
        for (int k = Knots - 1; k > 0; --k)
        {
            float place = k * grown;
            int from = Math.Min((int)place, Knots - 2);
            _aims[k] = _aims[from].Lerp(_aims[from + 1], place - from);
        }
    }
}
