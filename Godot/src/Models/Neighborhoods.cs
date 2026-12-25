using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Models;

internal enum Neighborhood { None = -1, Queens, Uptown, Midtown, Downtown }

internal sealed class Neighborhoods
{
    private const uint ResourceType = 45;
    private static readonly (Neighborhood Town, string Row, char From, char To)[] Towns =
    [
        (Neighborhood.Queens, "E", 'K', 'N'), (Neighborhood.Queens, "FHI", 'J', 'N'), (Neighborhood.Queens, "G", 'J', 'O'),
        (Neighborhood.Uptown, "B", 'D', 'H'), (Neighborhood.Uptown, "C", 'C', 'I'), (Neighborhood.Uptown, "DI", 'D', 'I'),
        (Neighborhood.Uptown, "EFGH", 'E', 'I'),
        (Neighborhood.Midtown, "J", 'C', 'I'), (Neighborhood.Midtown, "KL", 'D', 'I'), (Neighborhood.Midtown, "M", 'E', 'J'),
        (Neighborhood.Downtown, "N", 'E', 'J'), (Neighborhood.Downtown, "O", 'F', 'K'), (Neighborhood.Downtown, "P", 'F', 'J'),
        (Neighborhood.Downtown, "Q", 'F', 'I'), (Neighborhood.Downtown, "R", 'D', 'D'), (Neighborhood.Downtown, "R", 'F', 'H')
    ];

    private readonly List<(string Name, Aabb Area)> _districts = [];

    public static Neighborhoods? Load(GameAssets assets)
    {
        if (assets.Resources.FirstOrDefault(e => e.Type == ResourceType) is not { } entry) return null;
        try { return new Neighborhoods(entry.ReadBytes(1 << 20)); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[City] Districts: {e.Message}");
            return null;
        }
    }

    private Neighborhoods(byte[] data)
    {
        const int first = 40, stride = 84;
        int count = BitConverter.ToUInt16(data, 20), at = first + stride * count - 4;
        float F(int p) => BitConverter.ToSingle(data, p);
        for (int i = 0; i < count; ++i)
        {
            int box = first + stride * i;
            var half = new Vector3(F(box + 28), F(box + 44), F(box + 60)).Abs();
            var centre = new Vector3(F(box + 16), F(box + 20), F(box + 24));
            int length = BitConverter.ToInt32(data, at), neighbours = BitConverter.ToUInt16(data, box + 72);
            if (length is < 1 or > 64) throw new InvalidDataException("the district names are not where they should be");
            _districts.Add((Encoding.ASCII.GetString(data, at + 4, length).TrimEnd('\0'), new Aabb(centre - half, 2f * half)));
            at += 4 + (length + 3 & ~3) + 4 * neighbours;
        }
    }

    public Neighborhood At(Vector3 position)
    {
        foreach (var (name, area) in _districts)
            if (name.Length == 2 && area.HasPoint(position)) return Of(name);
        return Neighborhood.None;
    }

    public string? NameAt(Vector3 position)
    {
        string? inside = null;
        foreach (var (name, area) in _districts)
        {
            if (!area.HasPoint(position)) continue;
            if (name.Length == 2) return name;
            inside ??= name;
        }
        return inside;
    }

    public float Low(Vector3 position)
    {
        float inside = 0f;
        foreach (var (name, area) in _districts)
        {
            if (!area.HasPoint(position)) continue;
            if (name.Length == 2) return area.Position.Y;
            inside = area.Position.Y;
        }
        return inside;
    }

    public IEnumerable<string> Around(Vector3 position, float reach) => _districts.Where(d => d.Name.Length == 2 && d.Area.Grow(reach).HasPoint(position)).Select(d => d.Name);

    public IReadOnlyList<(string Name, Aabb Area)> All => _districts;

    public int Index(string name) => _districts.FindIndex(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public string? Name(int index) => index >= 0 && index < _districts.Count ? _districts[index].Name : null;

    public static Neighborhood Of(string? district)
    {
        if (district is not { Length: 2 }) return Neighborhood.None;
        foreach (var (town, row, from, to) in Towns)
            if (row.Contains(district[0]) && district[1] >= from && district[1] <= to) return town;
        return Neighborhood.None;
    }
}
