using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Models;

internal sealed record PathClip(string Name, Transform3D[] Frames, float Rate, bool Loops)
{
    public float Length => (Frames.Length - 1) / Rate;

    public Transform3D At(float time)
    {
        float frame = Math.Clamp(time * Rate, 0f, Frames.Length - 1);
        int i = Math.Min((int)frame, Math.Max(0, Frames.Length - 2)), next = Math.Min(i + 1, Frames.Length - 1);
        return Frames[i].InterpolateWith(Frames[next], frame - i);
    }

    private const string Rig = "ENTITY";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Sink(IntPtr name, int frames, int loop, float fps, IntPtr keys);

    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_decode_paths_v1(byte[] data, int size, byte[] rig, int rigSize, uint hash, Sink sink);

    public static Dictionary<uint, PathClip> Read(GameAssets assets, GameEntry pack)
    {
        var clips = new Dictionary<uint, PathClip>();
        uint rig = GameAssets.Hash(Rig);
        if (assets.Resources.FirstOrDefault(e => e.Type == 2 && e.Hash == rig) is not { } bones) return clips;
        byte[] skeleton = bones.ReadBytes(1 << 16);
        foreach (var container in pack.Children.Where(e => e.Type == 1))
        {
            int Take(IntPtr name, int frames, int loop, float fps, IntPtr keys)
            {
                var values = new float[frames * 7];
                Marshal.Copy(keys, values, 0, values.Length);
                var path = new Transform3D[frames];
                for (int i = 0; i < frames; ++i)
                {
                    int at = i * 7;
                    var turn = new Quaternion(values[at + 3], values[at + 4], values[at + 5], values[at + 6]).Normalized().Inverse();
                    path[i] = new Transform3D(new Basis(turn), new Vector3(values[at], values[at + 1], values[at + 2]));
                }
                string clip = Marshal.PtrToStringUTF8(name) ?? "";
                clips[GameAssets.Hash(clip)] = new PathClip(clip, path, fps, loop != 0);
                return 1;
            }
            byte[] data = container.ReadBytes(32 << 20);
            try { usm_decode_paths_v1(data, data.Length, skeleton, skeleton.Length, rig, Take); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { GD.PushWarning($"[Story] Clips of things: {e.Message}"); }
        }
        return clips;
    }
}
