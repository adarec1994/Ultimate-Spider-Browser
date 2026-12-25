using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Combat;

internal readonly record struct Streak(Color Tint, float Width, float Length, float Speed, float Stays, float Trail, string Art = "", float Tiles = -1f, bool Adds = true);

internal enum GunMoment { Fires, Stops, Glances, Strikes }

internal sealed class Arm
{
    private const uint Mark = 0x7ACE5BAD;
    private const uint Draws = 0x200, Slow = 0x800, Repeats = 0x1000, Points = 0x4000;
    public string Name { get; }
    public string Bone { get; }
    public GameEntry Item { get; }
    public bool Gun { get; }
    public Missile? Missile { get; }
    public GameEntry? Model { get; }
    public float Damage { get; }
    public float Spread { get; }
    public float Give { get; }
    public int Pellets { get; } = 1;
    public int Rounds { get; }
    public bool Automatic { get; }
    public float Refire { get; }
    public float Delay { get; }
    public bool Pointed { get; }
    public bool Flying { get; }
    public float Range { get; }
    public Streak? Streak { get; }
    public (string Name, float Time) Flash { get; }
    public (string Name, float Time) Struck { get; }
    public (string Name, float Time) Glance { get; }
    public Vector3 FlashPlace { get; }
    public Vector3 Start { get; }
    public GameEntry? Script { get; }
    private readonly Dictionary<GunMoment, string> _acts = [];
    public string? Act(GunMoment moment) => _acts.GetValueOrDefault(moment);

    private Arm(GameEntry pack, GameEntry item, string name, string bone, IReadOnlyDictionary<uint, string> names)
    {
        (Name, Bone, Item) = (name, bone, item);
        var data = item.ReadBytes(1 << 20);
        uint Word(int i) => BitConverter.ToUInt32(data, 16 + 4 * i);
        float Real(int i) => BitConverter.ToSingle(data, 16 + 4 * i);
        Gun = data.Length >= 16 + 4 * 224 && Word(0) == Mark && BitConverter.ToUInt32(data, 8) is 0x440 or 0x450;
        Missile = Missile.Read(data, names);
        var scripts = pack.Children.Where(e => e.Type == 15).ToArray();
        Script = scripts.FirstOrDefault(e => e.Hash == GameAssets.Hash(name));
        uint own = name.Equals("cop_pistol", StringComparison.OrdinalIgnoreCase) ? GameAssets.Hash("VETERAN_COPGUN") : item.Hash;
        var models = pack.Children.Where(e => e.Type == 21 && (Missile == null || e.Hash != GameAssets.Hash(Missile.Look))).ToArray();
        Model = pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == own);
        for (int at = 16; at <= data.Length - 4; at += 4)
        {
            if (BitConverter.ToUInt32(data, at) is not (> 0xFFFF and var hash)) continue;
            Script ??= scripts.FirstOrDefault(e => e.Hash == hash);
            Model ??= models.FirstOrDefault(e => e.Hash == hash);
        }
        if (!Gun) return;
        foreach (var (moment, act) in Acts)
        {
            var word = Encoding.ASCII.GetBytes(act + '(');
            int there = data.AsSpan().IndexOf(word);
            if (there > 0 && data[there - 1] == '_') there = data.AsSpan(there + 1).IndexOf(word) is >= 0 and var next ? there + 1 + next : -1;
            if (there >= 0 && Array.IndexOf(data, (byte)')', there) is > 0 and var end) _acts[moment] = Encoding.ASCII.GetString(data, there, end + 1 - there);
        }
        (Damage, Spread, Give) = (Real(70), Real(85), Real(220));
        (Pellets, Rounds) = ((int)Math.Clamp(Word(86), 1u, 16u), (int)Word(71));
        uint flags = Word(67);
        (Automatic, Pointed, Flying) = ((flags & Repeats) != 0, (flags & Points) != 0, (flags & Slow) != 0);
        (Refire, Delay) = (MathF.Max(Real(77), 0.01f), MathF.Max(Real(81), 0f));
        Range = Real(79) > 0f ? Real(79) : Flying ? 2000f : 1000f;
        if ((flags & Draws) != 0)
            Streak = new Streak(Color.Color8((byte)(Word(194) >> 16), (byte)(Word(194) >> 8), (byte)Word(194), (byte)(Word(194) >> 24)), Real(195), Real(199), Real(198), Real(197), Real(189), Art(data), Real(200), (Word(201) & 0xFF) != 0);
        (string, float) Shown(int at) => (names.GetValueOrDefault(Word(at + 2), ""), Real(at + 4));
        (Flash, Glance, Struck) = (Shown(123), Shown(139), Shown(171));
        (FlashPlace, Start) = (new(Real(96), Real(97), Real(98)), new(Real(191), Real(192), Real(193)));
    }

    private static string Art(byte[] data)
    {
        const int Size = 32;
        for (int at = 16 + 4 * 224; at <= data.Length - Size; at += 4)
        {
            if (data[at + 4] != 'f' || data[at + 5] != 'x' || data[at + 6] != '_') continue;
            int end = Array.IndexOf<byte>(data, 0, at + 4, Size - 4);
            if (end > 0 && Encoding.ASCII.GetString(data, at + 4, end - at - 4) is var name && GameAssets.Hash(name) == BitConverter.ToUInt32(data, at)) return name;
        }
        return "";
    }

    private static readonly (GunMoment, string)[] Acts =
        [(GunMoment.Fires, "muzzle_effect"), (GunMoment.Stops, "kill_muzzle_effect"), (GunMoment.Glances, "ricochet_effect"), (GunMoment.Strikes, "body_effect")];

    public static Arm[] Read(GameEntry pack, byte[] table, IReadOnlyDictionary<uint, string> names)
    {
        var found = new List<Arm>();
        for (int at = 0; at <= table.Length - 36; at += 4)
        {
            uint item = BitConverter.ToUInt32(table, at), flags = BitConverter.ToUInt32(table, at + 32);
            if (item <= 0xFFFF || BitConverter.ToUInt32(table, at + 4) != 4 || BitConverter.ToUInt32(table, at + 12) != 0 || flags >> 8 != 0xcdcd01 || (flags & 0xFF) != found.Count ||
                !names.TryGetValue(BitConverter.ToUInt32(table, at + 8), out var bone) || pack.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == item) is not { } entity) continue;
            found.Add(new Arm(pack, entity, names.GetValueOrDefault(item, ""), bone, names));
        }
        return [.. found];
    }
}
