using Godot;
using SpiderBrowser.Scenes;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal const uint Outside = 1 << 18, View = Outside | ScenePage.Sky;
    private readonly Dictionary<ulong, uint> _views = [];
    private readonly List<Aabb> _shut = [];
    private bool _within;

    private void LightLamps(WorldIndex world, GameAssets assets)
    {
        var lamps = new CityLamps(_neighborhoods?.All ?? []) { World = GetWorld3D(), Sky = () => Sky, Shut = at => Indoors(at) && _neighborhoods!.Shuts(GameSpace.ToGodot(at)), Shown = Now, Roofed = Encloses };
        foreach (var (pack, set) in world.Lamps) lamps.Add(pack, set);
        foreach (var sky in Times)
            if (assets.Find(4, GameAssets.Hash("SKY_" + sky.ToString().ToUpperInvariant())) is { } thing) lamps.Rise(sky, thing.ReadBytes(1024 * 1024));
        CityLamps.Lit = lamps;
        GD.Print($"[NYC] {lamps.Count} lamps.");
    }

    private bool Indoors(Vector3 point)
    {
        foreach (var room in _shut)
            if (room.HasPoint(point)) return true;
        return false;
    }

    public bool Shuts(Vector3 eye) => (Indoors(eye) || _hero != null && Indoors(_hero.GlobalPosition)) && _neighborhoods!.Shuts(GameSpace.ToGodot(eye));

    private void LookOut(Camera3D camera)
    {
        ulong id = camera.GetInstanceId();
        _within = Shuts(camera.GlobalPosition);
        if (_within)
        {
            uint mask = camera.CullMask;
            if ((mask & View) == 0) return;
            _views[id] = mask;
            camera.CullMask = mask & ~View;
        }
        else if (_views.Remove(id, out uint before)) camera.CullMask = before;
    }

    private static void Shadeless(Node node)
    {
        if (node is GeometryInstance3D part) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        for (int i = 0, count = node.GetChildCount(); i < count; ++i) Shadeless(node.GetChild(i));
    }

    private static void Outdoors(Node node)
    {
        if (node is VisualInstance3D { Layers: ScenePage.World } seen) seen.Layers = Outside;
        for (int i = 0, count = node.GetChildCount(); i < count; ++i) Outdoors(node.GetChild(i));
    }
}
