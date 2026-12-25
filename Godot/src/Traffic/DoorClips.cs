using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SpiderBrowser.Traffic;

internal sealed class DoorClips
{
    private const int Driver = 3, Passenger = 5, Bones = 6, Floats = 7;
    private readonly Dictionary<string, (Quaternion[] Driver, Quaternion[] Passenger, float Rate)> _clips = new(StringComparer.OrdinalIgnoreCase);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ClipSink(IntPtr name, int samples, int loop, float fps, IntPtr keys, int chainMask, IntPtr curves, IntPtr root, IntPtr eye);

    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_decode_clips_v4(byte[] data, int size, byte[] source, int sourceSize, uint hash,
        byte[] target, int targetSize, int count, int[] logical, int[] parents, float[] bind, ClipSink sink);

    public static DoorClips? Load(GameAssets assets, GameEntry car)
    {
        if (assets.Find(car, 2, car.Hash) is not { } skeleton || assets.Find(car, 1, GameAssets.Hash("CITY_ARENA")) is not { } container) return null;
        try
        {
            return new DoorClips(container.ReadBytes(16 << 20), skeleton.ReadBytes(1 << 20), car.Hash);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            GD.PushWarning($"[Traffic] Car doors: {e.Message}");
            return null;
        }
    }

    private DoorClips(byte[] data, byte[] skeleton, uint hash)
    {
        int[] logical = new int[Bones], parents = new int[Bones];
        float[] bind = new float[Bones * 16];
        for (int i = 0; i < Bones; ++i)
        {
            (logical[i], parents[i]) = (i, -1);
            for (int j = 0; j < 4; ++j) bind[i * 16 + j * 5] = 1f;
        }
        int Sink(IntPtr name, int samples, int loop, float fps, IntPtr keys, int chainMask, IntPtr curves, IntPtr root, IntPtr eye)
        {
            var key = new float[Floats];
            Quaternion[] Track(int bone)
            {
                var track = new Quaternion[samples];
                for (int t = 0; t < samples; ++t)
                {
                    Marshal.Copy(keys + (bone * samples + t) * Floats * sizeof(float), key, 0, Floats);
                    track[t] = GameSpace.ToGodot(new Quaternion(key[3], key[4], key[5], key[6])).Normalized();
                }
                return track;
            }
            if (Marshal.PtrToStringUTF8(name) is { } clip) _clips[clip] = (Track(Driver), Track(Passenger), fps);
            return 1;
        }
        if (usm_decode_clips_v4(data, data.Length, skeleton, skeleton.Length, hash, skeleton, skeleton.Length, Bones, logical, parents, bind, Sink) < 0)
            throw new InvalidDataException("the door clips can't be read");
    }

    public float Length(string clip) => _clips.TryGetValue(clip, out var found) ? (found.Driver.Length - 1) / found.Rate : 0f;

    public (Quaternion Driver, Quaternion Passenger) At(string clip, float time)
    {
        if (!_clips.TryGetValue(clip, out var found)) return (Quaternion.Identity, Quaternion.Identity);
        float frame = Math.Clamp(time * found.Rate, 0f, found.Driver.Length - 1);
        int i = Math.Min((int)frame, Math.Max(0, found.Driver.Length - 2)), next = Math.Min(i + 1, found.Driver.Length - 1);
        return (found.Driver[i].Slerp(found.Driver[next], frame - i), found.Passenger[i].Slerp(found.Passenger[next], frame - i));
    }
}
