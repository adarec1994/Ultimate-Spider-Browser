using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Models;

internal sealed record Outfit(uint Hash, string Name, int[] Parts, byte[] Pictures);

internal sealed class Wardrobe
{
    private const byte Open = 255;
    private const int Numbers = 127;
    private readonly record struct Voice(int Part, int From, int To, string[] Speakers);
    private readonly List<Voice> _voices = [];

    public List<Outfit> Outfits { get; } = [];

    public static Wardrobe? Read(byte[] entity, IReadOnlyDictionary<uint, string> names)
    {
        const ushort Listed = 0x7FFF;
        uint Word(int at) => BitConverter.ToUInt32(entity, at);
        int Half(int at) => BitConverter.ToUInt16(entity, at);
        uint first = GameAssets.Hash("__default");
        int at = 0;
        while (at + 16 <= entity.Length && (Word(at) != first || Half(at + 6) != Listed)) at += 4;
        var heads = new List<(uint Hash, int Count)>();
        for (; at + 16 <= entity.Length && Half(at + 6) == Listed; at += 16) heads.Add((Word(at), Half(at + 4)));
        if (heads.Count == 0) return null;
        var made = new Wardrobe();
        foreach (var (hash, count) in heads)
        {
            int room = count + 3 & ~3;
            if (at + 2 * room > entity.Length) return made;
            made.Outfits.Add(new(hash, names.GetValueOrDefault(hash, ""), [.. entity[at..(at + count)].Select(b => b & 0x7F)], entity[(at + room)..(at + room + count)]));
            at += 2 * room;
        }
        var told = new List<(int Part, int Count, int From, int To)>();
        for (; at + 12 <= entity.Length; at += 12)
        {
            int part = Half(at), count = Half(at + 2), from = (short)Half(at + 4), to = (short)Half(at + 6);
            if (Word(at + 8) != 0 || part > 127 || count is < 1 or > 64 || from < -1 || to < from) break;
            told.Add((part, count, from, to));
        }
        foreach (var (part, count, from, to) in told)
        {
            if (at + 4 * count > entity.Length) break;
            int start = at;
            made._voices.Add(new(part, from, to, [.. Enumerable.Range(0, count).Select(i => Encoding.ASCII.GetString(entity, start + 4 * i, 4).TrimEnd('\0'))]));
            at += 4 * count;
        }
        return made;
    }

    public static int Number(Random random) => random.Next(Numbers);

    public Outfit? Named(uint hash) => Outfits.Find(o => o.Hash == hash);

    public string? Speaker(Outfit outfit, int number, Random random)
    {
        for (int i = 0; i < outfit.Parts.Length; ++i)
        {
            var known = _voices.Where(v => v.Part == outfit.Parts[i]).ToArray();
            if (known.Length == 0) continue;
            int last = known.Max(v => v.To), picture = outfit.Pictures[i] != Open ? outfit.Pictures[i] : last < 0 ? -1 : number % (last + 1);
            foreach (var voice in known)
                if (voice is { From: -1, To: -1 } || picture >= 0 && voice.From <= picture && picture <= voice.To) return voice.Speakers[random.Next(voice.Speakers.Length)];
        }
        return null;
    }

    public static Texture2D[] Pictures(GameAssets assets, GameEntry list, GameEntry mesh) =>
        [.. Encoding.ASCII.GetString(list.ReadPrefix(4096)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(name => assets.ResolveTexture(mesh, name)).OfType<Texture2D>()];

    public static Texture2D[][] AllPictures(GameAssets assets, GameEntry pack, GameEntry mesh) =>
        [.. pack.Children.Where(e => e.Type == 8).Select(list => Pictures(assets, list, mesh)).Where(p => p.Length > 1)];

    public static void Dress(MeshInstance3D geometry, Texture2D[][] pictures, Outfit? outfit, int number)
    {
        int[] parts = geometry.Mesh.GetMeta(PcmReader.PartsKey).AsInt32Array();
        for (int i = 0; i < parts.Length; ++i)
        {
            if (geometry.Mesh.SurfaceGetMaterial(i) is not ShaderMaterial source || source.GetShaderParameter("diffuse").AsGodotObject() is not Texture2D now ||
                Array.Find(pictures, p => p[0].ResourceName == now.ResourceName) is not { } list)
            {
                geometry.SetSurfaceOverrideMaterial(i, null);
                continue;
            }
            int slot = outfit == null ? -1 : Array.IndexOf(outfit.Parts, parts[i]), picture = slot >= 0 && outfit!.Pictures[slot] != Open ? outfit.Pictures[slot] : outfit == null ? 0 : number;
            var material = geometry.GetSurfaceOverrideMaterial(i) as ShaderMaterial ?? (ShaderMaterial)source.Duplicate();
            material.SetShaderParameter("diffuse", list[picture % list.Length]);
            geometry.SetSurfaceOverrideMaterial(i, material);
        }
    }

    public static void Wear(GameAssets assets, GameEntry mesh, MeshInstance3D geometry, Texture2D[][] pictures, Outfit outfit, int number)
    {
        for (int i = geometry.Mesh.GetSurfaceCount() - 1; i >= 0; --i) geometry.SetSurfaceOverrideMaterial(i, null);
        geometry.Mesh = assets.Shape(mesh, outfit.Parts);
        Dress(geometry, pictures, outfit, number);
    }
}
