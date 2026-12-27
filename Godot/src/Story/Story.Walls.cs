using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private readonly record struct Box(Vector3 Centre, Basis Axes, Vector3 Half)
    {
        public bool Holds(Vector3 point)
        {
            var way = point - Centre;
            return MathF.Abs(way.Dot(Axes.X)) <= Half.X && MathF.Abs(way.Dot(Axes.Y)) <= Half.Y && MathF.Abs(way.Dot(Axes.Z)) <= Half.Z;
        }
    }

    private const uint GlassHouse = 39;
    private readonly List<(uint Name, Box[] Rooms, ScriptModule Owner)>[] _houses = [[], [], []];

    private IEnumerable<GameEntry> Packs()
    {
        if (_missions.Current is { } mission && Pack("PK_" + mission.Script) is { } own) yield return own;
        foreach (string name in _packs)
            if (Pack(name) is { } pushed) yield return pushed;
        if (Pack(Arena) is { } arena) yield return arena;
    }

    private Box[] Rooms(string path)
    {
        string name = path[(path.LastIndexOf('\\') + 1)..];
        uint hash = GameAssets.Hash(name);
        foreach (var pack in Packs())
        {
            if (pack.Children.FirstOrDefault(e => e.Type == GlassHouse && e.Hash == hash) is not { } entry) continue;
            var data = entry.ReadBytes(1 << 16);
            Vector3 At(int i) => new(BitConverter.ToSingle(data, i), BitConverter.ToSingle(data, i + 4), BitConverter.ToSingle(data, i + 8));
            var rooms = new List<Box>();
            for (int at = 20, left = BitConverter.ToInt32(data, 8); left > 0 && at + 72 <= data.Length; at += 72, --left)
                rooms.Add(new Box(At(at + 4), new Basis(At(at + 24), At(at + 36), At(at + 48)), At(at + 60)));
            return [.. rooms];
        }
        return [];
    }

    internal bool Fenceless { get; set; }
    internal bool Allowed(Vector3 point) => Fenceless || Array.Find(_houses, l => l.Count > 0) is not { } houses || houses.Exists(h => Array.Exists(h.Rooms, r => r.Holds(point)));
    internal bool Walled => !Fenceless && Array.Exists(_houses, l => l.Count > 0);

    private void Raze(ScriptModule owner)
    {
        foreach (var list in _houses) list.RemoveAll(h => h.Owner == owner);
    }

    private Func<Vector3, bool>? _fence;
    private void Fence()
    {
        if (_hero.Player is not { } player) return;
        player.Bounds = Walled ? _fence ??= at => Allowed(GameSpace.ToGodot(at)) : null;
    }

    private void AddWalls()
    {
        void Build(ScriptCall call, string path, int level = 0)
        {
            if (Rooms(path) is { Length: > 0 } rooms) _houses[Math.Clamp(level, 0, 2)].Add((GameAssets.Hash(path[(path.LastIndexOf('\\') + 1)..]), rooms, call.Thread.Instance.Module));
        }
        _library.Add("add_glass_house(str)", c => Build(c, c.Text()));
        _library.Add("add_glass_house(str,num)", c => Build(c, c.Text(), c.Whole()));
        _library.Add("add_glass_house(str,vector3d)", c =>
        {
            Build(c, c.Text());
            var within = c.Point();
            if (_hero.Valid && !Allowed(_hero.Place)) _city.Teleport(GameSpace.ToGodot(within), false);
        });
        _library.Add("remove_glass_house(str)", c =>
        {
            string path = c.Text();
            uint hash = GameAssets.Hash(path[(path.LastIndexOf('\\') + 1)..]);
            foreach (var list in _houses) list.RemoveAll(h => h.Name == hash);
        });
        if (_library.Has("is_point_inside_glass_house(vector3d)")) _library.Add("is_point_inside_glass_house(vector3d)", c => c.Return(Allowed(c.Point())));
    }
}
