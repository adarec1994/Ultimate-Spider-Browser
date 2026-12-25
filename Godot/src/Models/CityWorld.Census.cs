using Godot;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    internal void Census(Camera3D camera)
    {
        var sides = camera.GetFrustum();
        var eye = camera.GlobalPosition;
        var kinds = new Dictionary<string, (int Nodes, int Surfaces)>();
        var names = new Dictionary<string, int>();
        void Look(Node node, string kind)
        {
            if (node is Node3D { Visible: false }) return;
            if (node is GeometryInstance3D thing && Seen(thing))
            {
                int surfaces = thing switch
                {
                    MeshInstance3D { Mesh: { } mesh } => mesh.GetSurfaceCount(),
                    MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } } => mesh.GetSurfaceCount(),
                    _ => 1
                };
                var (nodes, all) = kinds.GetValueOrDefault(kind);
                kinds[kind] = (nodes + 1, all + surfaces);
                string name = $"{kind}/{thing.Name.ToString().TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')}";
                names[name] = names.GetValueOrDefault(name) + surfaces;
            }
            foreach (var child in node.GetChildren()) Look(child, kind);
        }
        bool Seen(GeometryInstance3D thing)
        {
            if (thing.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) return false;
            var box = thing.GlobalTransform * (thing.CustomAabb.HasVolume() ? thing.CustomAabb : thing.GetAabb());
            float away = eye.DistanceTo(box.GetCenter());
            if (away < thing.VisibilityRangeBegin || thing.VisibilityRangeEnd > 0f && away >= thing.VisibilityRangeEnd) return false;
            foreach (var side in sides)
                if (side.DistanceTo(box.GetSupport(-side.Normal)) > 0f) return false;
            return true;
        }
        foreach (var child in GetChildren()) Look(child, child.Name);
        GD.Print("[Perf] in view: " + string.Join(", ", kinds.OrderByDescending(k => k.Value.Surfaces).Select(k => $"{k.Key} {k.Value.Nodes} nodes {k.Value.Surfaces} surfaces")));
        GD.Print("[Perf] most of it: " + string.Join(", ", names.OrderByDescending(n => n.Value).Take(25).Select(n => $"{n.Key} {n.Value}")));
    }
}
