using Godot;
using SpiderBrowser.Archive;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class LampHolder : Node3D
{
    private static readonly List<LampHolder> All = [];
    private static readonly List<Lamp> Shining = [];
    private static readonly Dictionary<GameEntry, Lamp[]> Read = [];
    private static ulong _frame = ulong.MaxValue;
    private static World3D? _asked;
    private Lamp _lamp;
    private World3D? _world;

    internal bool Off { get; set; }
    internal uint Title => _lamp.Name;
    internal (float Near, float Far) Range { get => (_lamp.Near, _lamp.Far); set => _lamp = _lamp.Between(value.Near, value.Far); }
    internal Vector3 Tone { get => _lamp.Tone; set => _lamp = _lamp with { Tone = value }; }

    private LampHolder(Lamp lamp) => (_lamp, Name) = (lamp, "Lamp");

    internal static void Hang(Node3D on, GameEntry? thing)
    {
        if (thing == null) return;
        if (!Read.TryGetValue(thing, out var lamps)) Read[thing] = lamps = CityLamps.Carried(thing.ReadBytes(1024 * 1024));
        foreach (var lamp in lamps) on.AddChild(new LampHolder(lamp));
    }

    internal static LampHolder? On(Node3D thing, string name)
    {
        foreach (var child in thing.GetChildren())
            if (child is LampHolder lamp && lamp.Title == GameAssets.Hash(name)) return lamp;
        return null;
    }

    internal static IReadOnlyList<Lamp> In(World3D? world)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _frame && world == _asked) return Shining;
        (_frame, _asked) = (frame, world);
        Shining.Clear();
        foreach (var holder in All)
            if (!holder.Off && holder._world == world) Shining.Add(holder._lamp with { Pose = holder.GlobalTransform.Orthonormalized() * holder._lamp.Pose });
        return Shining;
    }

    public override void _EnterTree()
    {
        _world = GetWorld3D();
        All.Add(this);
    }

    public override void _ExitTree() => All.Remove(this);
}
