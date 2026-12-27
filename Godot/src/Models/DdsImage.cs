using System;
using System.Buffers.Binary;
using Godot;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

internal static class DdsImage
{
    public static Image? Read(GameEntry entry) => Read(Source(entry));

    internal static ReadOnlyMemory<byte> Source(GameEntry entry) => entry.ReadMemory(32 << 20);

    internal static Image? Read(ReadOnlyMemory<byte> data)
    {
        if (data.Length < 128 || !data.Span.StartsWith("DDS "u8)) return null;
        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(data.Span[at..]);
        int w = Int(16), h = Int(12);
        if (w is < 1 or > 8192 || h is < 1 or > 8192) return null;
        var payload = data.Span[128..];
        var format = Int(84) switch
        {
            0x31545844 => Image.Format.Dxt1,
            0x33545844 => Image.Format.Dxt3,
            0x35545844 => Image.Format.Dxt5,
            _ => Image.Format.Max
        };
        if (format != Image.Format.Max)
        {
            int bytes = ((w + 3) / 4) * ((h + 3) / 4) * (format == Image.Format.Dxt1 ? 8 : 16);
            return payload.Length < bytes ? null : Image.CreateFromData(w, h, false, format, payload[..bytes]);
        }

        if ((Int(80) & 0x20) != 0 && Int(88) == 8)
        {
            if (payload.Length < 1024 + w * h) return null;
            byte[] rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
                payload.Slice(payload[1024 + i] * 4, 4).CopyTo(rgba.AsSpan(i * 4));
            return Image.CreateFromData(w, h, false, Image.Format.Rgba8, rgba);
        }

        var copy = data.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(28), 1);
        var image = new Image();
        if (image.LoadDdsFromBuffer(copy) == Error.Ok && !image.IsEmpty()) return image;
        image.Dispose();
        return null;
    }
}
