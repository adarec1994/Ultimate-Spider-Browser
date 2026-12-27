using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Frontend;

internal sealed class ComicPage
{
    private const int Base = 0, Scissor = 1, Gutter = 2, Texture = 3, Kinds = 12;
    private const float Step = 1f / 256f;
    private static readonly Color Border = Color.Color8(0x96, 0x96, 0x96);

    private readonly record struct Pose(Vector2 At, Vector2 Size, float Angle, float Alpha, Rect2 Lies, Rect2 Crop);

    private sealed record Panel(Texture2D Art, float Depth, float Border, Pose[] Poses);

    private readonly List<Panel> _panels = [];
    public float Length { get; }

    public static ComicPage? Load(GameAssets assets, string pack, string name)
    {
        if (!assets.TryGet($"game://packs/pc/{pack}.PCPACK", out var file)) return null;
        uint hash = GameAssets.Hash(name);
        if (file.Children.FirstOrDefault(e => e.Type == 26 && e.Hash == hash) is not { } entry) return null;
        try { return new ComicPage(assets, entry); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[HUD] {name}: {e.Message}");
            return null;
        }
    }

    private ComicPage(GameAssets assets, GameEntry entry)
    {
        var data = entry.ReadBytes(1 << 20);
        int I(int at) => BitConverter.ToInt32(data, at);
        uint rig = GameAssets.Hash("panel");
        for (int clip = I(52) + 12, size; ; clip += size)
        {
            size = I(clip + 4);
            int frames = I(clip + 84);
            if (I(clip + 44) == 0x300 && frames is > 0 and <= 4096)
            {
                Length = Math.Max(Length, BitConverter.ToSingle(data, clip + 56));
                Add(assets, entry, data, clip, frames);
            }
            if (size <= 0) break;
        }
        _panels.Sort((a, b) => a.Depth.CompareTo(b.Depth));
    }

    private void Add(GameAssets assets, GameEntry entry, byte[] data, int clip, int frames)
    {
        int I(int at) => BitConverter.ToInt32(data, at);
        int still = clip + I(clip + 68), moving = clip + I(clip + 72), used = 0;
        var parts = new int[Kinds];
        for (int kind = 0; kind < Kinds; ++kind)
            if (I(clip + 96 + 4 * kind) != 0) parts[kind] = moving + I(moving + 4 + 4 * used++);
        if (parts[Base] == 0 || parts[Texture] == 0) return;
        int names = still + I(still + (parts[Scissor] != 0 ? 12 : 8)) + 4;
        string picture = Encoding.ASCII.GetString(data, names, Array.IndexOf(data, (byte)0, names) - names);
        if (assets.ResolveTexture(entry, picture) is not { } art) return;

        int At(int kind, int track) => parts[kind] + I(parts[kind] + 4 + 4 * track);
        float angle = Turn(data, At(Base, 0));
        var (x, y, z) = (Lane(data, At(Base, 1), 3, 0, frames), Lane(data, At(Base, 1), 3, 1, frames), Lane(data, At(Base, 1), 3, 2, frames));
        var (w, h) = (Lane(data, At(Base, 2), 2, 0, frames), Lane(data, At(Base, 2), 2, 1, frames));
        var alpha = Lane(data, At(Base, 3), 1, 0, frames);
        var lies = Rect(data, At(Texture, 0), frames);
        var fade = Lane(data, At(Texture, 2), 1, 0, frames);
        var shown = Runs(data, At(Texture, 3), frames);
        var crop = parts[Scissor] != 0 ? Rect(data, At(Scissor, 0), frames) : null;
        float border = parts[Gutter] != 0 ? Lane(data, At(Gutter, 0), 4, 2, frames)[0] : 0f;
        var poses = new Pose[frames];
        for (int i = 0; i < frames; ++i)
            poses[i] = new Pose(new Vector2(x[i], 480f - y[i]), new Vector2(w[i], h[i]), -angle,
                (shown[i] & 1) != 0 ? alpha[i] * fade[i] : 0f, lies[i], crop?[i] ?? new Rect2(0f, 0f, 1f, 1f));
        _panels.Add(new Panel(art, z[0], border, poses));
    }

    private static Rect2[] Rect(byte[] data, int at, int frames)
    {
        var side = Enumerable.Range(0, 4).Select(i => Lane(data, at, 4, i, frames)).ToArray();
        return [.. Enumerable.Range(0, frames).Select(i => new Rect2(side[0][i], 1f - side[3][i], side[2][i] - side[0][i], side[3][i] - side[1][i]))];
    }

    private static float[] Lane(byte[] data, int at, int lanes, int lane, int frames) =>
        Curve(data, lane == 0 ? at + 4 * (lanes - 1) : at + BitConverter.ToInt32(data, at + 4 * (lane - 1)), frames);

    private static int[] Runs(byte[] data, int at, int frames)
    {
        var values = new int[frames];
        for (int i = 0; i < frames; at += 5)
            for (int n = data[at] == 0 ? 256 : data[at]; n > 0 && i < frames; --n) values[i++] = BitConverter.ToInt32(data, at + 1);
        return values;
    }

    private sealed class Bits(byte[] data, int at)
    {
        private long _bit = 8L * at;

        public uint Peek(int count)
        {
            uint value = 0;
            for (int i = 0; i < count; ++i)
                if (_bit + i >> 3 is var b && b < data.Length) value |= (uint)(data[b] >> (int)(_bit + i & 7) & 1) << i;
            return value;
        }

        public void Skip(int count) => _bit += count;

        public uint Take(int count)
        {
            uint value = Peek(count);
            _bit += count;
            return value;
        }

        public int Long() => Take(1) != 0 ? (int)Take(32) : (int)Take(16) - 0x8000;
    }

    private static int Three(uint value) => (value & 4) != 0 ? (int)(value & 7) : (int)(value & 7) - 7;

    private static (int Change, int Run) Next(Bits bits, int codec)
    {
        uint c;
        switch (codec)
        {
            case 20:
                c = bits.Peek(7);
                if ((c & 7) >= 3) { bits.Skip(3); return ((int)(c & 7) - 5, 1); }
                if ((c & 7) == 0) { bits.Skip(4); return ((c & 8) != 0 ? 3 : -3, 1); }
                if ((c & 7) == 1) { bits.Skip(6); return (Three(c >> 3), 1); }
                bits.Skip(7);
                return (Three(c >> 4) << (int)(c >> 3 & 1) + 1, 1);
            case 23:
                c = bits.Peek(6);
                if ((c & 3) == 3) { bits.Skip(6); return (Three(c >> 3) << (int)(c >> 2 & 1) + 2, 1); }
                if ((c & 1) != 0) { bits.Skip(5); return (Three(c >> 2) << 1, 1); }
                break;
            case 26:
                c = bits.Peek(7);
                if ((c & 1) != 0) { bits.Skip(7); return (Three(c >> 4) << (int)(c >> 1 & 7) + 1, 1); }
                break;
            case 27:
                c = bits.Peek(9);
                if ((c & 7) == 7) { bits.Skip(9); return (Three(c >> 6) << (int)(c >> 3 & 7) + 5, 1); }
                if ((c & 7) >= 2) { bits.Skip(6); return (Three(c >> 3) << (int)(c & 7) - 2, 1); }
                bits.Skip(5);
                if ((c & 31) == 0) return (0, 5);
                return ((c & 1) != 0 ? (int)(c >> 3 & 3) : -(int)(c >> 3 & 3), 1);
            default: throw new InvalidDataException($"a panel uses packing {codec}");
        }
        bits.Skip(5);
        return (c & 31) != 0 ? ((int)(c >> 1 & 15) - 8, 1) : (0, 5);
    }

    private static float[] Curve(byte[] data, int at, int frames)
    {
        var bits = new Bits(data, at);
        int codec = (int)bits.Take(5), value = bits.Long(), speed;
        uint c = bits.Peek(12);
        if ((c & 31) == 0) { bits.Skip(12); speed = Three(c >> 9) << (int)(c >> 5 & 15) + 17; }
        else if ((c & 1) != 0) { bits.Skip(8); speed = Three(c >> 5) << (int)(c >> 1 & 15) + 1; }
        else { bits.Skip(5); speed = (int)(c >> 1 & 15) - 8; }
        var curve = new float[frames];
        for (int i = 0, held = 0; i < frames; ++i)
        {
            if (i >= 2 && codec != 0)
            {
                if (held > 0) held--;
                else
                {
                    var (change, run) = Next(bits, codec);
                    speed += change;
                    held = run - 1;
                }
            }
            if (i > 0) value += speed;
            curve[i] = value * Step;
        }
        return curve;
    }

    private static float Turn(byte[] data, int at)
    {
        var bits = new Bits(data, at);
        float z = 0f;
        for (int axis = 0; axis < 3; ++axis)
        {
            if (axis < 2 && bits.Take(1) != 0) throw new InvalidDataException("a panel turns in space");
            int codec = (int)bits.Take(5);
            int raw = (int)bits.Take(((int[])[3, 5, 8, 21])[bits.Take(2)]);
            z = ((raw & 1) != 0 ? -(raw >> 1) : raw >> 1) * Step * 0.25f;
            uint c = bits.Peek(12);
            bits.Skip((c & 31) == 0 ? 12 : (c & 1) != 0 ? 7 : 5);
            if (axis < 2 && codec != 0) throw new InvalidDataException("a panel turns in space");
        }
        return 2f * MathF.Asin(Math.Clamp(z, -1f, 1f));
    }

    public void Draw(CanvasItem canvas, Transform2D frame, float time)
    {
        foreach (var panel in _panels)
        {
            int i = Math.Clamp((int)(time * 30f), 0, panel.Poses.Length - 1);
            var pose = panel.Poses[i];
            if (pose.Alpha <= 0f || pose.Lies.Size.X == 0f || pose.Lies.Size.Y == 0f) continue;
            var size = pose.Size.Abs();
            var tint = new Color(1f, 1f, 1f, pose.Alpha);
            canvas.DrawSetTransformMatrix(frame * new Transform2D(pose.Angle, pose.At));
            var whole = new Rect2(-0.5f * size, size);
            if (panel.Border > 0f)
            {
                canvas.DrawRect(whole.Grow(panel.Border + 1.5f), new Color(0f, 0f, 0f, pose.Alpha));
                canvas.DrawRect(whole.Grow(panel.Border), new Color(Border, pose.Alpha));
                canvas.DrawRect(whole.Grow(1.5f), new Color(0f, 0f, 0f, pose.Alpha));
            }
            var cut = pose.Crop;
            var source = new Rect2((cut.Position - pose.Lies.Position) / pose.Lies.Size, cut.Size / pose.Lies.Size);
            var texture = panel.Art.GetSize();
            canvas.DrawTextureRectRegion(panel.Art, new Rect2(whole.Position + cut.Position * size, cut.Size * size),
                new Rect2(source.Position * texture, source.Size * texture), tint);
        }
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }
}
