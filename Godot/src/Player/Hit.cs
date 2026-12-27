using Godot;
using SpiderBrowser.Models;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

internal readonly record struct Hit(Vector3 Position, Vector3 Normal, GodotObject? Collider, int Face, int Shape = 0)
{
    internal static readonly Variant PositionKey = "position", NormalKey = "normal", PointKey = "point";
    private static readonly Variant ColliderKey = "collider", FaceKey = "face_index", ShapeKey = "shape";

    internal static Hit FromRay(Godot.Collections.Dictionary result)
    {
        using var body = result[ColliderKey];
        return new Hit(result[PositionKey].AsVector3(), result[NormalKey].AsVector3(), body.AsGodotObject(),
            result[FaceKey].AsInt32(), result[ShapeKey].AsInt32());
    }

    private static readonly (string Kind, string[] Tokens)[] Kinds =
    [
        ("EARTH", ["grass", "dirt", "earth", "sand", "soil"]),
        ("WATER", ["water"]),
        ("WOOD", ["wood"]),
        ("METAL", ["metal", "steel", "grate"]),
        ("GLASS", ["glass"])
    ];
    private static readonly string[] Paving = ["concrete", "cement", "pave", "road", "sidewalk", "street",
        "asphalt", "curb", "roof", "rf_", "floor", "tile", "brick", "stone", "plaza"];

    private string? Side => (Collider as Node)?.GetParent() is BoxWorld boxes ? boxes.Surface(Collider, Shape, Normal) : null;

    private string Material()
    {
        if (Collider == null) return "";
        if (Collider.HasMeta("terrain")) return Collider.GetMeta("terrain").AsString().ToLowerInvariant();
        if (Face < 0 || !Collider.HasMeta("usm_surface_mesh")) return "";
        if (Collider.GetMeta("usm_surface_mesh").As<ArrayMesh>() is not { } mesh) return "";
        int index = Face * 3;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            int count = mesh.SurfaceGetArrayIndexLen(i);
            index -= count > 0 ? count : mesh.SurfaceGetArrayLen(i);
            if (index < 0) return mesh.SurfaceGetName(i).ToLowerInvariant();
        }
        return "";
    }

    internal string Surface()
    {
        if (Side is { } side) return side;
        string material = Material();
        foreach (var (kind, tokens) in Kinds)
            if (tokens.Any(material.Contains)) return kind;
        return "DEFAULT";
    }

    internal bool Paved()
    {
        if (Side is { } side) return side is "DEFAULT" or "CONCRETE";
        string material = Material();
        return Surface() == "DEFAULT" && Paving.Any(material.Contains);
    }
}
