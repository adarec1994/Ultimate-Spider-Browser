using System;
using System.IO;
using SpiderBrowser.Archive;

namespace SpiderBrowser.Models;

// RES_KEY_SCENE_ANIM (26) uses the NAL container signature, but has a
// longer header, padded rig entries and a chain of timed blocks. Give the
// same decoder a standard PCANIM view of each block, entirely in memory.
internal static class SceneAnimation
{
    public static void Read(GameEntry entry, uint rig, Action<byte[], string> consume)
    {
        var data = entry.ReadBytes(64 << 20);
        int Int(int pos) => BitConverter.ToInt32(data, pos);
        if (data.Length < 80 || Int(0) != 0x10101) return;
        int count = Int(12), block = Int(52);
        if (count is < 1 or > 256 || block != 80 + count*32 || block > data.Length - 12) return;
        bool matched = false;
        var header = new byte[64 + count*32];
        Array.Copy(data, header, 64);
        for (int i = 0; i < count; ++i)
        {
            int at = 80 + i*32;
            if ((uint)Int(at) == rig) matched = true;
            Array.Copy(data, at, header, 72 + i*32, 24);
        }
        if (!matched) return;

        BitConverter.TryWriteBytes(header.AsSpan(52), header.Length);
        string name = Path.GetFileNameWithoutExtension(entry.Name);
        while (block <= data.Length - 12)
        {
            int next = Int(block), tracks = Int(block+4), start = Int(block+8);
            int length = next == 0 ? data.Length - block : next;
            if (length > data.Length - block || start < 12 || start >= length ||
                tracks is < 1 or > 4096) return;
            var packet = new byte[header.Length + length - start];
            header.CopyTo(packet, 0);
            BitConverter.TryWriteBytes(packet.AsSpan(48), tracks);
            Array.Copy(data, block + start, packet, header.Length, length - start);
            consume(packet, name);
            if (next == 0) break;
            block += next;
        }
    }
}
