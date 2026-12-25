using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Story;

internal sealed record JointClip(Transform3D[][] Bones, float Rate)
{
    private const int Most = 16, Floats = 7;

    public float Length => (Bones[0].Length - 1) / Rate;

    public Transform3D At(int bone, float time)
    {
        var frames = Bones[Math.Min(bone, Bones.Length - 1)];
        float frame = Math.Clamp(time * Rate, 0f, frames.Length - 1);
        int i = Math.Min((int)frame, Math.Max(0, frames.Length - 2)), next = Math.Min(i + 1, frames.Length - 1);
        return frames[i].InterpolateWith(frames[next], frame - i);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Sink(IntPtr name, int samples, int loop, float fps, IntPtr keys, int chainMask, IntPtr curves, IntPtr root, IntPtr eye);

    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_decode_clips_v4(byte[] data, int size, byte[] source, int sourceSize, uint hash, byte[] target, int targetSize, int count, int[] logical, int[] parents, float[] bind, Sink sink);

    public static Dictionary<uint, JointClip> Read(GameAssets assets, byte[] bank, byte[] rig)
    {
        const int Rigs = 72, Each = 32, Named = 96;
        var clips = new Dictionary<uint, JointClip>();
        int count = BitConverter.ToInt32(bank, 12), bones = 1;
        for (int i = 0; i < count && Rigs + Each * i + 4 <= bank.Length; ++i)
        {
            uint hash = BitConverter.ToUInt32(bank, Rigs + Each * i);
            if (assets.Resources.FirstOrDefault(e => e.Type == 2 && e.Hash == hash) is not { } other || other.ReadBytes(1 << 16) is not { } same || same.Length != rig.Length || !same.AsSpan(Named).SequenceEqual(rig.AsSpan(Named))) continue;
            for (bones = Most; bones > 0 && !Decode(hash, bones); --bones) { }
            break;
        }
        return clips;

        bool Decode(uint hash, int bones)
        {
            int[] logical = [.. Enumerable.Range(0, bones)], parents = [.. Enumerable.Repeat(-1, bones)];
            var bind = new float[bones * 16];
            for (int i = 0; i < bones * 4; ++i) bind[i / 4 * 16 + i % 4 * 5] = 1f;
            int Take(IntPtr name, int samples, int loop, float fps, IntPtr keys, int chainMask, IntPtr curves, IntPtr root, IntPtr eye)
            {
                var values = new float[bones * samples * Floats];
                Marshal.Copy(keys, values, 0, values.Length);
                var tracks = new Transform3D[bones][];
                for (int bone = 0; bone < bones; ++bone)
                {
                    tracks[bone] = new Transform3D[samples];
                    for (int t = 0; t < samples; ++t)
                    {
                        int at = (bone * samples + t) * Floats;
                        tracks[bone][t] = new(new Basis(new Quaternion(values[at + 3], values[at + 4], values[at + 5], values[at + 6]).Normalized()), new(values[at], values[at + 1], values[at + 2]));
                    }
                }
                clips[GameAssets.Hash(Marshal.PtrToStringUTF8(name) ?? "")] = new(tracks, fps);
                return 1;
            }
            return usm_decode_clips_v4(bank, bank.Length, rig, rig.Length, hash, rig, rig.Length, bones, logical, parents, bind, Take) > 0;
        }
    }
}
