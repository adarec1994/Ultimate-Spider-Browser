using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;

namespace SpiderBrowser.Frontend;

internal static class MenuAudio
{
    private static readonly ConditionalWeakTable<GameEntry, byte[]> Banks = new();
    private static readonly int[] IndexDelta = [-1, -1, -1, -1, 2, 4, 6, 8];
    private static readonly int[] Steps = [7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767];

    internal static AudioStreamWav? Read(GameMount mount, string bank, string name, bool loop = false) =>
        Read(mount, bank, GameAssets.Hash(name), GameAssets.Hash("aliased_sound_" + name), loop);

    internal static AudioStreamWav? Read(GameMount mount, string bank, uint hash, uint alias, bool loop = false)
    {
        bool resident = bank is "CITY_ARENA" or "ULTIMATE_SPIDERMAN" or "ULTIMATE_SPIDERMAN_EN" or "VENOM" or "VENOM_EN"
            or "V08_ELECTRO_FINALE" or "V02_WOLVERINE" or "V12_VENVSCAR";
        string folder = resident ? "CITY_ARENA" : "streams";
        if (!mount.TryGet($"game://sound/pc/{folder}/{bank}.wbk", out var file)) return null;
        var header = resident && file.Size <= 1 << 20
            ? Banks.GetValue(file, static entry => entry.ReadBytes(1 << 20))
            : file.ReadPrefix(65536);
        int Word(int at) => BitConverter.ToInt32(header, at);
        if (header.Length < 104 || !header.AsSpan().StartsWith("WAVEBK11"u8)) return null;
        int count = Word(64), table = Word(68);
        long tableEnd = table + 40L * count;
        if (table < 0 || count <= 0 || tableEnd > file.Size || tableEnd > 16 << 20) return null;
        if (tableEnd > header.Length) header = file.ReadPrefix((int)tableEnd);
        for (int i = 0; i < count; ++i)
        {
            int p = table + 40 * i;
            uint key = (uint)Word(p);
            if (key != hash && key != alias) continue;
            int length = Word(p + 8), rate = Word(p + 32);
            long offset = (long)Word(p + 28) + (resident ? Word(16) : 0);
            if ((Word(p + 4) & 255) != 7 || rate is < 8000 or > 96000 ||
                length is <= 0 or > 12000000 || offset < 0 || offset + length > file.Size) return null;
            bool stereo = Stereo(Word(p + 4));
            if (offset + length <= header.Length)
                return Wave(Decode(header.AsSpan((int)offset, length), stereo), rate, stereo, loop);
            var encoded = new byte[length];
            using var stream = File.OpenRead(file.Source);
            stream.Position = file.Offset + offset;
            stream.ReadExactly(encoded);
            return Wave(Decode(encoded, stereo), rate, stereo, loop);
        }
        return null;
    }

    internal static bool Stereo(int flags) => (flags & 0x30000) == 0x30000;

    private static readonly (int Delta, int Next)[] Table = BuildTable();

    private static (int, int)[] BuildTable()
    {
        var table = new (int, int)[Steps.Length * 16];
        for (int i = 0; i < Steps.Length; ++i)
        {
            int step = Steps[i];
            for (int code = 0; code < 8; ++code)
            {
                int next = 16 * Math.Clamp(i + IndexDelta[code], 0, Steps.Length - 1);
                int delta = step >> 3;
                if ((code & 4) != 0) delta += step;
                if ((code & 2) != 0) delta += step >> 1;
                if ((code & 1) != 0) delta += step >> 2;
                table[16 * i + code] = (delta, next);
                table[16 * i + 8 + code] = (-delta, next);
            }
        }
        return table;
    }

    private struct Channel
    {
        private int _level, _offset;

        public short Read(int code)
        {
            var (delta, next) = Table[_offset + code];
            _offset = next;
            _level = Math.Clamp(_level + delta, short.MinValue, short.MaxValue);
            return (short)_level;
        }
    }

    internal static byte[] Decode(ReadOnlySpan<byte> encoded, bool stereo)
    {
        var pcm = GC.AllocateUninitializedArray<byte>(checked(4 * encoded.Length));
        var left = new Channel();
        var right = new Channel();
        for (int i = 0; i < encoded.Length; ++i)
        {
            int pair = encoded[i];
            var frame = pcm.AsSpan(4 * i, 4);
            BinaryPrimitives.WriteInt16LittleEndian(frame, left.Read(pair & 15));
            BinaryPrimitives.WriteInt16LittleEndian(frame[2..], stereo ? right.Read(pair >> 4) : left.Read(pair >> 4));
        }
        return pcm;
    }

    internal static AudioStreamWav Wave(byte[] bytes, int rate, bool stereo = true, bool loop = false) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits, Stereo = stereo, MixRate = rate,
        Data = bytes, LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
        LoopEnd = bytes.Length / (stereo ? 4 : 2)
    };
}
