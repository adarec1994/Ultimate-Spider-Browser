using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed class Impacts
{
    public const uint Lands = 1, Blocked = 2;
    private readonly record struct Flash(uint When, int Number, uint Flags, float Rate);
    private const uint ForOthers = 2;
    private static readonly Dictionary<byte, string> Kinds = new()
    {
        [7] = "GENERIC_THUG", [8] = "electro", [9] = "CAR", [10] = "RHINO", [11] = "VENOM", [13] = "SPIDERMAN", [14] = "FLYING_VEHICLE"
    };

    private readonly List<Flash> _flashes = [];
    private readonly List<(uint When, uint Group)> _sounds = [];
    private readonly GameEntry _entity;
    public string Surface { get; }

    public Impacts(GameEntry entity, byte[] data)
    {
        const uint Filled = 0xCDCDCD01, Gap = 0xCDCDCDCD, Other = 0xE3E3E3E3;
        _entity = entity;
        Surface = data.Length > 0x51 ? Kinds.GetValueOrDefault(data[0x51], "DEFAULT") : "DEFAULT";
        uint Word(int at) => BitConverter.ToUInt32(data, at);
        static int Size(uint kind) => kind switch { 6 => 0x70, 8 => 0x98, 9 => 0x50, _ => 0 };
        for (int at = 0; at <= data.Length - 0x60; at += 4)
        {
            uint count = Word(at);
            if (count is < 1 or > 60 || Word(at + 8) != count || Word(at + 12) != Filled) continue;
            for (int first = at + 0x10; first < at + 0x40; first += 4)
            {
                var records = new List<int>();
                for (int next = first; records.Count < count && next <= data.Length - 0x98 && Size(Word(next)) > 0 && Word(next + 4) is Gap or Other; next += Size(Word(next))) records.Add(next);
                if (records.Count < count) continue;
                int number = 0;
                foreach (int record in records)
                    if (Word(record) == 6) _flashes.Add(new(Word(record + 0x28), number++, Word(record + 0x34), BitConverter.ToSingle(data, record + 0x68)));
                    else if (Word(record) == 9) _sounds.Add((Word(record + 0x28), Word(record + 0x40)));
                return;
            }
        }
    }

    public IEnumerable<GameEffect> Effects(GameAssets assets, uint when)
    {
        foreach (var flash in _flashes)
            if (flash.When == when && (flash.Flags & ForOthers) == 0 && GameEffect.Create(assets, _entity, 0f, true, flash.Number, flash.Rate) is { } effect) yield return effect;
    }

    public IEnumerable<uint> Sounds(uint when)
    {
        foreach (var (moment, group) in _sounds)
            if (moment == when) yield return group;
    }

    public static float Loudness(string level) => level.ToUpperInvariant() switch { "LOW" => 1f / 3f, "MEDIUM" => 2f / 3f, _ => 1f };
}
