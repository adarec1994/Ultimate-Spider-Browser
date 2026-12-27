using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

internal static class ClipWork
{
    private const float Frame = 1f / 30f, Edge = 0.001f;
    private static readonly string[] Turned = ["head", "neck", "hand", "finger", "foot", "toe"];

    internal static Animation Cut(Animation from, float start, float end, bool round = false, float speed = 1f)
    {
        float whole = (float)from.Length;
        (start, end) = (Math.Clamp(start, 0f, whole), Math.Clamp(end, 0f, whole));
        bool pose = end - start < 0.5f * Frame;
        var cut = Blank(from, pose ? 4f * Frame : (end - start) / speed, round);
        for (int track = 0; track < from.GetTrackCount(); ++track)
            if (Alike(from, track, cut) is var made and >= 0) Paste(from, track, cut, made, start, pose ? start : end, 0f, speed);
        RootPath.Copy(from, cut, start, pose ? start : end, speed);
        if (from.HasMeta("forward_distance") && start == 0f && end == whole) cut.SetMeta("forward_distance", from.GetMeta("forward_distance"));
        return cut;
    }

    internal static Animation Join(bool round, params Animation[] parts)
    {
        var joined = Blank(parts[0], parts.Sum(p => (float)p.Length), round);
        for (int track = 0; track < parts[0].GetTrackCount(); ++track)
        {
            int made = Alike(parts[0], track, joined);
            if (made < 0) continue;
            float at = 0f;
            foreach (var part in parts)
            {
                int same = part.FindTrack(parts[0].TrackGetPath(track), parts[0].TrackGetType(track));
                if (same >= 0) Paste(part, same, joined, made, 0f, (float)part.Length, at, 1f);
                at += (float)part.Length;
            }
        }
        RootPath.Join(joined, parts);
        return joined;
    }

    internal static Animation Sway(Animation from, float start, float end, float speed = 1f)
    {
        var there = Cut(from, start, end, false, speed);
        var back = Blank(there, (float)there.Length, false);
        for (int track = 0; track < there.GetTrackCount(); ++track)
        {
            int made = Alike(there, track, back);
            for (int key = there.TrackGetKeyCount(track) - 1; key >= 0; --key) back.TrackInsertKey(made, there.Length - there.TrackGetKeyTime(track, key), there.TrackGetKeyValue(track, key));
        }
        return Join(true, there, back);
    }

    private static Animation Blank(Animation like, float length, bool round) =>
        new() { Length = length, Step = like.Step, LoopMode = round ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };

    private static int Alike(Animation from, int track, Animation to)
    {
        var kind = from.TrackGetType(track);
        if (kind is not (Animation.TrackType.Position3D or Animation.TrackType.Rotation3D or Animation.TrackType.Scale3D or Animation.TrackType.Value)) return -1;
        int made = to.AddTrack(kind);
        to.TrackSetPath(made, from.TrackGetPath(track));
        to.TrackSetInterpolationType(made, from.TrackGetInterpolationType(track));
        if (kind == Animation.TrackType.Value) to.ValueTrackSetUpdateMode(made, from.ValueTrackGetUpdateMode(track));
        return made;
    }

    private static void Paste(Animation from, int track, Animation to, int made, float start, float end, float at, float speed)
    {
        Key(start, at);
        if (end - start < 0.5f * Frame) return;
        for (int key = 0; key < from.TrackGetKeyCount(track); ++key)
            if ((float)from.TrackGetKeyTime(track, key) is var time && time > start + Edge && time < end - Edge) Key(time, at + (time - start) / speed);
        Key(end, at + (end - start) / speed);

        void Key(float time, float place)
        {
            switch (from.TrackGetType(track))
            {
                case Animation.TrackType.Position3D: to.PositionTrackInsertKey(made, place, from.PositionTrackInterpolate(track, time)); break;
                case Animation.TrackType.Rotation3D: to.RotationTrackInsertKey(made, place, from.RotationTrackInterpolate(track, time)); break;
                case Animation.TrackType.Scale3D: to.ScaleTrackInsertKey(made, place, from.ScaleTrackInterpolate(track, time)); break;
                default: to.TrackInsertKey(made, place, from.ValueTrackInterpolate(track, time)); break;
            }
        }
    }

    internal sealed class Lesson
    {
        private readonly record struct Bone(int From, NodePath Path, Vector3 Place, Vector3 Reference, Quaternion Before, Quaternion After, bool Moves);

        private readonly List<Bone> _bones = [];

        internal Lesson(Skeleton3D teacher, Skeleton3D pupil)
        {
            var turns = new Quaternion[pupil.GetBoneCount()];
            for (int i = 0; i < turns.Length; ++i)
            {
                string name = pupil.GetBoneName(i);
                int from = teacher.FindBone(name), parent = pupil.GetBoneParent(i);
                bool turned = from >= 0 && Turned.Any(name.Contains);
                turns[i] = turned ? (Whole(teacher, from).Inverse() * Whole(pupil, i)).Normalized() : Quaternion.Identity;
                var before = parent >= 0 ? turns[parent].Inverse() : Quaternion.Identity;
                var rest = pupil.GetBoneRest(i);
                _bones.Add(from < 0 ? new(-1, new($"{pupil.Name}:{name}"), rest.Origin, Vector3.Zero, Quaternion.Identity, rest.Basis.GetRotationQuaternion(), false)
                    : new(from, new($"{pupil.Name}:{name}"), rest.Origin, teacher.GetBoneRest(from).Origin, before, turns[i], parent < 0));
            }
        }

        private static Quaternion Whole(Skeleton3D rig, int bone) => rig.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion().Normalized();

        internal Animation Learn(Animation taught, float speed = 1f)
        {
            var learned = new Animation { Length = taught.Length / speed, Step = taught.Step, LoopMode = taught.LoopMode };
            foreach (var bone in _bones)
            {
                int place = learned.AddTrack(Animation.TrackType.Position3D), turn = learned.AddTrack(Animation.TrackType.Rotation3D);
                learned.TrackSetPath(place, bone.Path);
                learned.TrackSetPath(turn, bone.Path);
                if (bone.From < 0 || !bone.Moves) learned.PositionTrackInsertKey(place, 0, bone.Place);
                else
                    for (int key = 0; key < taught.TrackGetKeyCount(2 * bone.From); ++key)
                        learned.PositionTrackInsertKey(place, taught.TrackGetKeyTime(2 * bone.From, key) / speed, bone.Place + taught.TrackGetKeyValue(2 * bone.From, key).AsVector3() - bone.Reference);
                if (bone.From < 0) learned.RotationTrackInsertKey(turn, 0, bone.After);
                else
                    for (int key = 0; key < taught.TrackGetKeyCount(2 * bone.From + 1); ++key)
                        learned.RotationTrackInsertKey(turn, taught.TrackGetKeyTime(2 * bone.From + 1, key) / speed, (bone.Before * taught.TrackGetKeyValue(2 * bone.From + 1, key).AsQuaternion() * bone.After).Normalized());
            }
            RootPath.Copy(taught, learned, 0f, (float)taught.Length, speed);
            EyePath.Copy(taught, learned, speed);
            return learned;
        }
    }
}
