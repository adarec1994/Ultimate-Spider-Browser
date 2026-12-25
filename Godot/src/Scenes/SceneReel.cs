using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace SpiderBrowser.Scenes;

internal sealed record SceneTrack(string Name, uint Rig, int Kind, byte[] Data);

internal sealed record SceneBlock(float Length, SceneTrack[] Tracks);

internal sealed class SceneReel
{
    public const int Eye = 0x10000, Panel = 0x300, Thing = 0x10200, Body = 0x10003;
    private readonly byte[] _head;

    public SceneBlock[] Blocks { get; }

    private SceneReel(byte[] head, SceneBlock[] blocks) => (_head, Blocks) = (head, blocks);

    public static SceneReel Read(GameEntry entry)
    {
        var data = entry.ReadBytes(64 << 20);
        int I(int at) => at >= 0 && at + 4 <= data.Length ? BitConverter.ToInt32(data, at) : throw new InvalidDataException($"{entry.Name} is cut short");
        int rigs = I(12), block = I(52);
        if (I(0) != 0x10101 || rigs is < 1 or > 256) throw new InvalidDataException($"{entry.Name} is not a scene");
        var head = new byte[64 + rigs * 32];
        Array.Copy(data, head, 64);
        for (int i = 0; i < rigs; ++i) Array.Copy(data, 80 + i * 32, head, 72 + i * 32, 24);
        BitConverter.TryWriteBytes(head.AsSpan(52), head.Length);
        BitConverter.TryWriteBytes(head.AsSpan(48), 1);
        var blocks = new List<SceneBlock>();
        for (int next = -1; next != 0; block += next)
        {
            next = I(block);
            int end = next == 0 ? data.Length : block + next;
            var tracks = new SceneTrack[I(block + 4)];
            for (int i = 0, at = block + I(block + 8), size; i < tracks.Length; ++i, at += size)
            {
                size = I(at + 4);
                int stop = size == 0 ? end : at + size, rig = I(at + 40);
                if (stop > data.Length || stop <= at || rig < 0 || rig >= rigs) throw new InvalidDataException($"{entry.Name} is damaged");
                string name = Encoding.ASCII.GetString(data, at + 12, 28);
                tracks[i] = new SceneTrack(name[..Math.Max(0, name.IndexOf('\0'))].Trim(), BitConverter.ToUInt32(data, 80 + rig * 32), I(at + 44), data[at..stop]);
            }
            if (tracks.Length > 0) blocks.Add(new SceneBlock(BitConverter.ToSingle(tracks[0].Data, 56), tracks));
        }
        return new SceneReel(head, [.. blocks]);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void EyeSink(int frames, IntPtr keys);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PoseSink(int frames, int stride, IntPtr poses, IntPtr records, int size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PanelSink(IntPtr about, IntPtr names, IntPtr poses);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ClipSink(IntPtr name, int samples, int loop, float fps, IntPtr keys, int chains, IntPtr curves, IntPtr root, IntPtr eye);

    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_scene_eye_v1(byte[] track, int size, EyeSink sink);
    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_scene_poses_v1(byte[] track, int size, byte[] rig, int rigSize, PoseSink sink);
    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_scene_panel_v1(byte[] track, int size, PanelSink sink);
    [DllImport("SpiderNal", CallingConvention = CallingConvention.Cdecl)]
    private static extern int usm_decode_clips_v4(byte[] data, int size, byte[] source, int sourceSize, uint hash, byte[] target, int targetSize, int count,
        int[] logical, int[] parents, float[] bind, ClipSink sink);

    public static EyeKeys? ReadEye(SceneTrack track)
    {
        EyeKeys? found = null;
        usm_scene_eye_v1(track.Data, track.Data.Length, (frames, keys) =>
        {
            var values = new float[frames * EyeKeys.Stride];
            Marshal.Copy(keys, values, 0, values.Length);
            found = new EyeKeys(values);
        });
        return found;
    }

    public static ThingKeys? ReadThing(SceneTrack track, byte[] rig)
    {
        ThingKeys? found = null;
        usm_scene_poses_v1(track.Data, track.Data.Length, rig, rig.Length, (frames, stride, poses, records, size) =>
        {
            var (values, signals) = (new byte[frames * stride], new byte[size]);
            Marshal.Copy(poses, values, 0, values.Length);
            if (size > 0) Marshal.Copy(records, signals, 0, size);
            found = new ThingKeys(values, stride, signals);
        });
        return found;
    }

    public static PanelKeys? ReadPanel(SceneTrack track)
    {
        PanelKeys? found = null;
        usm_scene_panel_v1(track.Data, track.Data.Length, (about, names, poses) =>
        {
            var facts = new int[4 + 2 * PanelKeys.Kinds];
            Marshal.Copy(about, facts, 0, facts.Length);
            var words = new int[facts[0] * PanelKeys.Stride];
            Marshal.Copy(poses, words, 0, words.Length);
            found = new PanelKeys(track.Name, facts, [.. (Marshal.PtrToStringAnsi(names) ?? "").Split('\t').Select(n => n.Split('\n', StringSplitOptions.RemoveEmptyEntries))], words);
        });
        return found;
    }

    public BodyKeys? ReadBody(SceneTrack track, byte[] source, SceneFigure figure)
    {
        var packet = new byte[_head.Length + track.Data.Length];
        _head.CopyTo(packet, 0);
        track.Data.CopyTo(packet, _head.Length);
        BodyKeys? found = null;
        byte[] rig = figure.Rig ?? source;
        usm_decode_clips_v4(packet, packet.Length, source, source.Length, track.Rig, rig, rig.Length, figure.Logical.Length, figure.Logical, figure.Parents, figure.Bind,
            (_, samples, loop, _, keys, chains, curves, _, _) =>
            {
                var values = new float[figure.Logical.Length * samples * 7];
                Marshal.Copy(keys, values, 0, values.Length);
                float[]? bent = null;
                if (chains != 0)
                {
                    bent = new float[SymbioteChain.Names.Length * SymbioteChain.Properties.Length * samples * 3];
                    Marshal.Copy(curves, bent, 0, bent.Length);
                }
                found = new BodyKeys(values, samples, loop != 0 ? samples - 1 : samples, chains, bent);
                return 0;
            });
        return found;
    }
}

internal readonly struct Between
{
    public readonly int From, To;
    public readonly float Way;

    public Between(int frames, float share)
    {
        float at = Math.Clamp(share, 0f, 1f) * (frames - 1);
        From = Math.Clamp((int)at, 0, frames - 1);
        To = Math.Min(From + 1, frames - 1);
        Way = at - From;
    }
}

internal sealed class EyeKeys(float[] keys)
{
    public const int Stride = 9;

    public (Transform3D Pose, float Width) At(float share)
    {
        var at = new Between(keys.Length / Stride, share);
        int a = at.From * Stride, b = at.To * Stride;
        Quaternion Q(int i) => new Quaternion(keys[i], keys[i + 1], keys[i + 2], keys[i + 3]).Normalized();
        Vector3 V(int i) => new(keys[i + 4], keys[i + 5], keys[i + 6]);
        var pose = new Transform3D(new Basis(Q(a).Slerp(Q(b), at.Way).Inverse()), V(a).Lerp(V(b), at.Way));
        return (GameSpace.ToGodot(pose), Mathf.Lerp(keys[a + 7], keys[b + 7], at.Way));
    }
}

internal sealed class ThingKeys
{
    private readonly byte[] _poses;
    private readonly int _stride;

    public int Frames => _poses.Length / _stride;
    public (int Frame, uint Name)[] Signals { get; }

    public ThingKeys(byte[] poses, int stride, byte[] records)
    {
        (_poses, _stride) = (poses, stride);
        int count = records.Length < 4 ? 0 : BitConverter.ToUInt16(records, 2);
        var found = new List<(int, uint)>();
        for (int at = 4; found.Count < count && at + 12 <= records.Length; at += 12 + 4 * records[at + 3])
            found.Add((BitConverter.ToUInt16(records, at), BitConverter.ToUInt32(records, at + 4)));
        Signals = [.. found];
    }

    public float Value(int frame, int offset) => BitConverter.ToSingle(_poses, frame * _stride + offset);
    public byte Byte(int frame, int offset) => _poses[frame * _stride + offset];

    public Transform3D Pose(float share)
    {
        var at = new Between(Frames, share);
        Quaternion Q(int f) => new Quaternion(Value(f, 0), Value(f, 4), Value(f, 8), Value(f, 12)).Normalized();
        Vector3 V(int f) => new(Value(f, 16), Value(f, 20), Value(f, 24));
        return new Transform3D(new Basis(Q(at.From).Slerp(Q(at.To), at.Way).Inverse()), V(at.From).Lerp(V(at.To), at.Way));
    }
}

internal sealed record BodyKeys(float[] Keys, int Samples, int Frames, int Chains, float[]? Curves);
