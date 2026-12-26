using Godot;
using SpiderBrowser.Scenes;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal const uint Outside = 1 << 18, View = Outside | ScenePage.Sky;
    private readonly Dictionary<ulong, uint> _views = [];
    private readonly List<Aabb> _shut = [];

    public bool Shuts(Vector3 eye) => _shut.Exists(r => r.HasPoint(eye) || _hero != null && r.HasPoint(_hero.GlobalPosition)) && _neighborhoods!.Shuts(GameSpace.ToGodot(eye));

    private void LookOut(Camera3D camera)
    {
        ulong id = camera.GetInstanceId();
        if (Shuts(camera.GlobalPosition))
        {
            uint mask = camera.CullMask;
            if ((mask & View) == 0) return;
            _views[id] = mask;
            camera.CullMask = mask & ~View;
        }
        else if (_views.Remove(id, out uint before)) camera.CullMask = before;
    }

    private static void Outdoors(Node node)
    {
        if (node is VisualInstance3D { Layers: ScenePage.World } seen) seen.Layers = Outside;
        foreach (var child in node.GetChildren()) Outdoors(child);
    }
}
