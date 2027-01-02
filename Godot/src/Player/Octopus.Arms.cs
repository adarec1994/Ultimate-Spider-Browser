using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Octopus
{
    private const int Links = 13, Fine = 28;
    private const float Natural = 3.75f, Wrist = 0.32f;
    private const int UpperRight = 0, UpperLeft = 1, LowerRight = 2, LowerLeft = 3;

    private sealed class Limb
    {
        public int[] Chain = [], Claws = [];
        public Quaternion[] Rests = [], Shut = [], Open = [];
        public Vector3 Straight;
        public Vector3 Tip, From, To, Way = Vector3.Down, Goal;
        public float Weight, Wants, Step = 1f, Lasts = 0.2f, Grips, Left;
        public bool Set;
    }

    private readonly Limb[] _limbs = new Limb[4];
    private int _pelvis = -1;
    private (int Left, int Right) _palms = (-1, -1);

    internal void Equip(Skeleton3D rig)
    {
        _pelvis = rig.FindBone("pelvis");
        _palms = (rig.FindBone("l_hand"), rig.FindBone("r_hand"));
        int[] firsts = [3, 4, 27, 28], ends = [51, 52, 53, 54];
        int[][] claws = [[55, 61, 57, 59], [56, 62, 58, 60], [67, 73, 69, 71], [68, 74, 70, 72]];
        int Bone(int which) => rig.FindBone($"ock_{which:000}");
        Quaternion[] Claws(string clip, float time, int[] bones) => [.. bones.Select(b => Turned(OctopusData.Clip(clip), rig.GetBoneName(b), time))];
        for (int i = 0; i < 4; ++i)
        {
            var limb = _limbs[i] = new Limb();
            limb.Chain = [.. Enumerable.Range(0, Links - 1).Select(k => Bone(firsts[i] + 2 * k)), Bone(ends[i])];
            limb.Claws = [.. claws[i].Select(Bone)];
            limb.Rests = [.. limb.Chain.Select(b => rig.GetBoneGlobalRest(b).Basis.GetRotationQuaternion())];
            limb.Straight = (rig.GetBoneGlobalRest(limb.Chain[^2]).Origin - rig.GetBoneGlobalRest(limb.Chain[0]).Origin).Normalized();
            int[] feet = [.. claws[2 + i % 2].Select(Bone)], hands = [.. claws[i % 2].Select(Bone)];
            limb.Open = Claws("idle", 0f, i < 2 ? feet : limb.Claws);
            limb.Shut = Claws("jump", 0.5f, i < 2 ? feet : limb.Claws);
        }

        static Quaternion Turned(Animation? clip, string bone, float time) =>
            clip?.FindTrack("Skeleton3D:" + bone, Animation.TrackType.Rotation3D) is >= 0 and var track ? clip.RotationTrackInterpolate(track, time).Normalized() : Quaternion.Identity;
    }

    private Vector3 Claw(int arm) => (Rig.GlobalTransform * Rig.GetBoneGlobalPose(_limbs[arm].Chain[^1])).Origin;
    private Vector3 Hand(bool left) => (left ? _palms.Left : _palms.Right) is >= 0 and var bone ? (Rig.GlobalTransform * Rig.GetBoneGlobalPose(bone)).Origin : Middle;

    private void Reaches(int arm, Vector3 tip, Vector3 way, float strong = 1f, float grips = 0f)
    {
        var limb = _limbs[arm];
        (limb.Wants, limb.Way, limb.Grips) = (strong, way.IsZeroApprox() ? Vector3.Down : way.Normalized(), grips);
        limb.Tip = limb.Weight < 0.02f || !limb.Set ? tip : limb.Tip.Lerp(tip, 0.75f);
        limb.Set = true;
        limb.Step = 1f;
        limb.Left = 0.1f;
    }

    private static Quaternion Least(Vector3 from, Vector3 to)
    {
        float dot = from.Dot(to);
        if (dot > 0.99999f) return Quaternion.Identity;
        if (dot < -0.9999f) return new Quaternion((MathF.Abs(from.X) < 0.9f ? Vector3.Right : Vector3.Up).Cross(from).Normalized(), MathF.PI);
        return new Quaternion(from.Cross(to).Normalized(), MathF.Acos(Math.Clamp(dot, -1f, 1f)));
    }

    private readonly Vector3[] _curve = new Vector3[Fine + 1];
    private readonly float[] _along = new float[Fine + 1];

    private void Bends(float dt)
    {
        if (_pelvis < 0 || _limbs[0] == null) return;
        var rig = Rig;
        var world = rig.GlobalTransform;
        var back = world.AffineInverse();
        var hips = rig.GetBoneGlobalPose(_pelvis);
        var leans = (hips.Basis * rig.GetBoneGlobalRest(_pelvis).Basis.Inverse()).Orthonormalized();
        foreach (var limb in _limbs)
        {
            if ((limb.Left -= dt) < 0f) limb.Wants = 0f;
            limb.Weight = Mathf.MoveToward(limb.Weight, limb.Wants, dt * (limb.Wants > limb.Weight ? 9f : 5f));
            if (limb.Weight <= 0.001f)
            {
                limb.Set = false;
                continue;
            }
            float strong = limb.Weight * limb.Weight * (3f - 2f * limb.Weight);
            var start = rig.GetBoneGlobalPose(limb.Chain[0]).Origin;
            Vector3 end = back * (limb.Tip - limb.Way * Wrist), way = (back.Basis * limb.Way).Normalized(), outward = leans * limb.Straight;
            float far = start.DistanceTo(end), loose = MathF.Max(0f, Natural - far), pull = 0.36f * far + 0.5f * loose;
            Vector3 one = start + outward * pull, two = end - way * (0.34f * far + 0.42f * loose);
            _curve[0] = start;
            for (int i = 1; i <= Fine; ++i)
            {
                float u = (float)i / Fine, v = 1f - u;
                _curve[i] = v * v * v * start + 3f * v * v * u * one + 3f * v * u * u * two + u * u * u * end;
                _along[i] = _along[i - 1] + _curve[i].DistanceTo(_curve[i - 1]);
            }
            var before = outward;
            var turn = leans.GetRotationQuaternion();
            var parent = hips;
            int at = 1;
            for (int k = 0; k < Links; ++k)
            {
                float want = _along[Fine] * k / (Links - 1);
                while (at < Fine && _along[at] < want) ++at;
                float span = _along[at] - _along[at - 1];
                var spot = span > 1e-5f ? _curve[at - 1].Lerp(_curve[at], (want - _along[at - 1]) / span) : _curve[at];
                var heads = k == Links - 1 ? way : (_curve[at] - _curve[at - 1]).Normalized();
                turn = (Least(before, heads) * turn).Normalized();
                before = heads;
                int bone = limb.Chain[k];
                var posed = rig.GetBoneGlobalPose(bone);
                var goal = new Transform3D(new Basis(posed.Basis.GetRotationQuaternion().Slerp((turn * limb.Rests[k]).Normalized(), strong)), k == 0 ? posed.Origin : posed.Origin.Lerp(spot, strong));
                _posed[k] = goal;
            }
            for (int k = 0; k < Links; ++k)
            {
                var local = (k == 0 ? parent : _posed[k - 1]).AffineInverse() * _posed[k];
                rig.SetBonePosePosition(limb.Chain[k], local.Origin);
                rig.SetBonePoseRotation(limb.Chain[k], local.Basis.GetRotationQuaternion());
            }
            for (int k = 0; k < limb.Claws.Length; ++k)
                rig.SetBonePoseRotation(limb.Claws[k], rig.GetBonePoseRotation(limb.Claws[k]).Slerp(limb.Open[k].Slerp(limb.Shut[k], limb.Grips), strong));
        }
    }

    private readonly Transform3D[] _posed = new Transform3D[Links];

    private static readonly Vector2[] Stances = [new(2.5f, 2.6f), new(-2.5f, 2.6f), new(2.7f, -2.3f), new(-2.7f, -2.3f)];

    private void Walks(float dt, Vector3 up, Vector3 ahead, float high, float wide, bool all)
    {
        var side = ahead.Cross(up).Normalized();
        var body = Visual.GlobalPosition;
        var pace = Velocity.Slide(up);
        float quick = pace.Length();
        int busy = 0;
        for (int i = 0; i < 4; ++i) if (_limbs[i].Set && _limbs[i].Step < 1f) ++busy;
        for (int i = all ? 0 : 2; i < 4; ++i)
        {
            var limb = _limbs[i];
            var home = body + (side * Stances[i].X + ahead * Stances[i].Y) * wide + pace * 0.16f;
            var under = Ray(body + (home - body) * 0.25f + up * 0.6f, home - up * (high * 1.9f + 1f), BoxWorld.Solid);
            var (spot, normal) = under is { } ground ? (ground.Position, ground.Normal) : (home - up * high, up);
            limb.Left = 0.1f;
            limb.Wants = 1f;
            limb.Grips = 0f;
            if (!limb.Set || limb.Weight < 0.05f && limb.Step >= 1f)
            {
                (limb.Set, limb.Tip, limb.From, limb.To, limb.Step) = (true, limb.Set ? limb.Tip : spot, spot, spot, 1f);
                limb.Tip = spot;
            }
            float off = limb.To.DistanceTo(spot), slack = 1.1f * wide;
            if (limb.Step >= 1f)
            {
                int other = i switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };
                if (off > slack && (_limbs[other].Step >= 1f || off > slack * 2.2f) && (busy < 2 || off > slack * 2f))
                {
                    (limb.From, limb.To, limb.Step, limb.Lasts) = (limb.Tip, spot, 0f, Math.Clamp(0.3f - 0.011f * quick, 0.11f, 0.28f));
                    limb.Goal = normal;
                    ++busy;
                }
            }
            if (limb.Step < 1f)
            {
                limb.To = limb.To.Lerp(spot, 0.3f);
                limb.Step = MathF.Min(1f, limb.Step + dt / limb.Lasts);
                float u = limb.Step * limb.Step * (3f - 2f * limb.Step);
                limb.Tip = limb.From.Lerp(limb.To, u) + up * (MathF.Sin(u * MathF.PI) * 1.1f * wide);
                if (limb.Step >= 1f) Plants(limb.To, normal);
            }
            limb.Way = limb.Way.Lerp(-normal, 1f - MathF.Exp(-10f * dt)).Normalized();
        }
    }

    private int _planted;

    private void Plants(Vector3 at, Vector3 normal)
    {
        ++_planted;
        float near = City?.ActiveHero is { } me ? Math.Clamp(1.1f - me.GlobalPosition.DistanceTo(at) / 50f, 0f, 1f) : 1f;
        Sounds?.Play(_tall ? "ock_stomp" : "ock_step", near * (_tall ? 0.8f : 0.7f), 3);
        if ((_planted & 1) == 0) Sounds?.Play("ock_iron", near * 0.5f, 2);
        if (_tall && StormFx.Make("puff") is { } puff && GetParent() is { } world)
        {
            puff.Size = 1.2f;
            world.AddChild(puff);
            puff.GlobalTransform = new Transform3D(Basis.Identity, at + normal * 0.1f);
        }
    }
}
