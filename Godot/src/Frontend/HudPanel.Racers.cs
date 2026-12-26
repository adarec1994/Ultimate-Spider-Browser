using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed partial class HudPanel
{
    internal const float RaceRow = 22f;
    private const float Fold = 82f, Third = 103f;

    internal static HudPanel? Trio(GameAssets assets, Color tint)
    {
        if (Load(assets, "race_meter") is not { } panel) return null;
        foreach (var part in panel._parts.ToArray())
        {
            string name = part.Name.ToLowerInvariant();
            bool shape = part.Bounds == default;
            if (name == "rm_back_01")
                for (int i = 0; i < part.Pieces.Count; ++i) part.Pieces[i] = (Taller(part.Pieces[i].Shape), part.Pieces[i].Art);
            else if (name.EndsWith("_player_back") || name == "rm_detail_11")
            {
                float origin = shape ? part.Rest.Y : 0f;
                Vector2 Longer(Vector2 p) => origin + p.Y > Fold ? p + new Vector2(0f, RaceRow) : p;
                if (name.EndsWith("_player_back"))
                    panel.After(part, Again(part, "mate/" + name, Vector2.Zero, p => Longer(p) is var q && origin + q.Y < Third ? new Vector2(q.X, Third - origin) : q, tint));
                for (int i = 0; i < part.Pieces.Count; ++i) part.Pieces[i] = (Reshape(part.Pieces[i].Shape, Longer), part.Pieces[i].Art);
                if (!shape) panel.Stretch(part);
            }
            else if (name is "rm_detail_10" or "rm_detail_08" or "rm_detail_06" or "rm_detail_01" or "rm_detail_05") panel.After(part, Again(part, "mate/" + name, new Vector2(0f, RaceRow), p => p, null));
        }
        return panel;
    }

    private void After(Part part, Part copy) => _parts.Insert(_parts.IndexOf(part) + 1, copy);

    private void Stretch(Part part)
    {
        var move = new Vector2(0f, RaceRow * 0.5f);
        part.Rest += move;
        part.Bounds = new Rect2(part.Bounds.Position, part.Bounds.Size + new Vector2(0f, RaceRow));
        foreach (int clip in part.Tracks.Keys.ToArray()) part.Tracks[clip] = Array.ConvertAll(part.Tracks[clip], k => k with { At = k.At + move });
    }

    private static Part Again(Part part, string name, Vector2 move, Func<Vector2, Vector2> place, Color? tint)
    {
        var made = new Part { Name = name, Depth = part.Depth, Rest = part.Bounds == default ? part.Rest + move : part.Rest, Bounds = part.Bounds, Pieces = part.Pieces.ConvertAll(p => (Reshape(p.Shape, place, tint), p.Art)) };
        foreach (var (clip, track) in part.Tracks) made.Tracks[clip] = Array.ConvertAll(track, k => k with { At = k.At + move });
        return made;
    }

    private static ArrayMesh Taller(ArrayMesh frame)
    {
        using var arrays = frame.SurfaceGetArrays(0);
        var (points, uv, colors) = (arrays[(int)Mesh.ArrayType.Vertex].AsVector2Array(), arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(), arrays[(int)Mesh.ArrayType.Color].AsColorArray());
        var order = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var (at, on, tone, triangles) = (new List<Vector2>(), new List<Vector2>(), new List<Color>(), new List<int>());
        float middle = uv.Where((_, i) => MathF.Abs(points[i].Y) < 0.5f).Select(u => u.Y).DefaultIfEmpty(0.5f).First();
        void Add(int i, Vector2 point, Vector2 art)
        {
            triangles.Add(at.Count);
            at.Add(point);
            on.Add(art);
            tone.Add(colors[i]);
        }
        for (int t = 0; t + 2 < order.Length; t += 3)
        {
            var corners = order[t..(t + 3)];
            bool lower = corners.Sum(i => points[i].Y) > 0f;
            foreach (int i in corners) Add(i, points[i] + (lower ? new Vector2(0f, RaceRow) : Vector2.Zero), uv[i]);
            if (!lower) foreach (int i in corners) Add(i, new Vector2(points[i].X, points[i].Y < -0.5f ? 0f : RaceRow), new Vector2(uv[i].X, middle));
        }
        return Shape([.. at], [.. on], [.. tone], [.. triangles]);
    }

    private static ArrayMesh Reshape(ArrayMesh shape, Func<Vector2, Vector2> place, Color? tint = null)
    {
        using var arrays = shape.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector2Array();
        if (tint is { } color)
        {
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            float left = points.Min(p => p.X), wide = Math.Max(0.001f, points.Max(p => p.X) - left);
            for (int i = 0; i < colors.Length; ++i) colors[i] = new Color(color.Darkened(0.62f).Lerp(color, (points[i].X - left) / wide), colors[i].A);
            arrays[(int)Mesh.ArrayType.Color] = colors;
        }
        for (int i = 0; i < points.Length; ++i) points[i] = place(points[i]);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        var made = new ArrayMesh();
        made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return made;
    }
}
