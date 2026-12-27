using Godot;
using System;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal sealed class EyePath
{
    private const string Key = "eye";
    private const int Values = 14;
    private readonly float[] _keys;

    private EyePath(float[] keys) => _keys = keys;

    public static void Keep(Animation clip, IntPtr keys, int samples, float rate)
    {
        var kept = new float[samples * Values + 1];
        Marshal.Copy(keys, kept, 1, samples * Values);
        kept[0] = rate;
        clip.SetMeta(Key, kept);
    }

    public static void Copy(Animation from, Animation to, float speed = 1f)
    {
        if (!from.HasMeta(Key)) return;
        var kept = from.GetMeta(Key).AsFloat32Array();
        kept[0] *= speed;
        to.SetMeta(Key, kept);
    }

    public static EyePath? Of(Animation? clip) => clip != null && clip.HasMeta(Key) ? new(clip.GetMeta(Key).AsFloat32Array()) : null;

    private (Vector3 Place, Quaternion Turn) At(int frame, int node)
    {
        var key = _keys.AsSpan(1 + frame * Values + node * 7, 7);
        return (GameSpace.ToGodot(new Vector3(key[0], key[1], key[2])), GameSpace.ToGodot(new Quaternion(key[3], key[4], key[5], key[6])).Normalized());
    }

    private (Vector3 Place, Quaternion Turn) Between(float time, int node)
    {
        int last = (_keys.Length - 1) / Values - 1;
        float frame = Math.Clamp(time * _keys[0], 0f, last);
        int i = (int)frame;
        var (from, turned) = At(i, node);
        var (to, turn) = At(Math.Min(i + 1, last), node);
        return (from.Lerp(to, frame - i), turned.Slerp(turn, frame - i));
    }

    public Vector3 Jolt(float time) => Between(time, 0).Place;

    public Transform3D Root(float time)
    {
        var (place, turn) = Between(time, 1);
        return new Transform3D(new Basis(turn), place);
    }
}
