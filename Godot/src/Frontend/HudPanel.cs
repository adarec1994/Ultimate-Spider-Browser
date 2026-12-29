using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Frontend;

internal sealed partial class HudPanel
{
    private readonly record struct Key(float Time, Vector2 At, Vector2 Scale, float Alpha);

    private sealed class Part
    {
        public required string Name;
        public required float Depth;
        public required Vector2 Rest;
        public required List<(ArrayMesh Shape, Texture2D? Art)> Pieces;
        public Rect2 Bounds;
        public readonly Dictionary<int, Key[]> Tracks = [];
        public List<ArrayMesh>? Plain;
        public Color Tone;
    }

    private readonly List<Part> _parts = [];
    private readonly List<float> _lengths = [];
    private readonly List<(string Name, Vector2 Place, Vector2 Off, Dictionary<int, Key[]> Tracks)> _labels = [];

    public static HudPanel? Load(GameAssets assets, string name)
    {
        uint hash = GameAssets.Hash(name);
        if (assets.Find(18, hash) is not { } entry) return null;
        try { return new HudPanel(assets, entry); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushWarning($"[HUD] {name}: {e.Message}");
            return null;
        }
    }

    private HudPanel() { }

    public static HudPanel? Blend(GameAssets assets, string face, string gauge, Vector2 move, float from, float wider)
    {
        if (Load(assets, face) is not { } own || Load(assets, gauge) is not { } other) return null;
        var made = new HudPanel();
        made._lengths.AddRange(other._lengths);
        bool Gauges(Part part) => part.Name.Contains("gauge", StringComparison.OrdinalIgnoreCase);
        foreach (var part in own._parts.Where(p => !Gauges(p)))
        {
            bool shape = part.Bounds == default, icon = part.Name.Contains("icon", StringComparison.OrdinalIgnoreCase);
            var pieces = part.Pieces.ConvertAll(p => (icon && shape ? p.Shape : Drawn(p.Shape, shape ? part.Rest.X : 0f, shape ? Vector2.Zero : move, icon ? float.MaxValue : from, wider), p.Art));
            var moved = new Part { Name = part.Name, Depth = part.Depth, Rest = part.Rest + move, Pieces = pieces, Bounds = shape ? default : new Rect2(part.Bounds.Position + move, part.Bounds.Size) };
            foreach (var (clip, track) in part.Tracks) moved.Tracks[clip] = Array.ConvertAll(track, k => k with { At = k.At + move });
            made._parts.Add(moved);
        }
        made._parts.AddRange(other._parts.Where(Gauges));
        return made;

        static ArrayMesh Drawn(ArrayMesh shape, float origin, Vector2 move, float from, float wider)
        {
            using var arrays = shape.SurfaceGetArrays(0);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector2Array();
            for (int i = 0; i < points.Length; ++i) points[i] += move + (origin + points[i].X > from ? new Vector2(wider, 0f) : Vector2.Zero);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
            var made = new ArrayMesh();
            made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return made;
        }
    }

    public float Length(int clip) => clip < _lengths.Count ? _lengths[clip] : 0f;
    public Texture2D? Picture(string part) => Find(part)?.Pieces.FirstOrDefault().Art;
    private Part? Find(string name) => _parts.Find(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private HudPanel(GameAssets assets, GameEntry entry)
    {
        var data = entry.ReadBytes(4 << 20);
        int I(int at) => BitConverter.ToInt32(data, at);
        float F(int at) => BitConverter.ToSingle(data, at);
        Vector2 V(int at) => new(F(at), F(at + 4));
        int Count(int at, int most) => I(at) is var n && n >= 0 && n <= most ? n : throw new InvalidDataException("bad count in a panel");
        int quads = Count(4, 512), labels = Count(24, 512), clips = Count(44, 128), at = 60 + 4 * quads;
        string Text()
        {
            int end = Array.IndexOf(data, (byte)0, at);
            if (end < at || end - at > 256) throw new InvalidDataException("bad name in a panel");
            string text = Encoding.ASCII.GetString(data, at, end - at);
            at = end + 4 & ~3;
            return text;
        }

        Dictionary<string, (ArrayMesh, Texture2D?)>? shapes = null;
        for (int i = 0; i < quads; ++i)
        {
            if (I(at) != 0x21d) throw new InvalidDataException($"quad {i} is not where it should be");
            float depth = F(at + 8);
            var rest = V(at + 20);
            int pieces = Count(at + 32, 512);
            at += 76 + 4 * pieces;
            var drawn = new List<(ArrayMesh, Texture2D?)>();
            Rect2 bounds = default;
            for (int j = 0; j < pieces; ++j)
            {
                var (points, uv, colors) = (new Vector2[4], new Vector2[4], new Color[4]);
                for (int k = 0; k < 4; ++k)
                {
                    int v = at + 20 + 20 * k;
                    (points[k], uv[k], colors[k]) = (V(v), V(v + 8), Argb((uint)I(v + 16)));
                    bounds = j == 0 && k == 0 ? new Rect2(points[0], Vector2.Zero) : bounds.Expand(points[k]);
                }
                bool textured = I(at + 128) > 0;
                at += 140;
                drawn.Add((Shape(points, uv, colors, [0, 1, 2, 2, 1, 3]), textured ? assets.ResolveTexture(entry, Text()) : null));
            }
            string name = Text();
            if (pieces == 0)
            {
                at = at + 15 & ~15;
                rest = V(at + 48);
                at += 80;
                shapes ??= Shapes(assets, entry);
                if (shapes.TryGetValue(name.ToLowerInvariant(), out var shape)) drawn.Add(shape);
            }
            _parts.Add(new Part { Name = name, Depth = depth, Rest = rest, Pieces = drawn, Bounds = bounds });
        }

        at += 4 * labels;
        for (int i = 0; i < labels; ++i)
        {
            var (rest, off) = (V(at + 52), V(at + 44) + new Vector2(0f, 1.32765f));
            at += I(at) switch { 0x220 => 104, 0x21f => 160, _ => throw new InvalidDataException($"label {i} is not where it should be") };
            _labels.Add((Text(), rest, off, []));
        }

        at += 4 * clips;
        for (int i = 0; i < clips; ++i)
        {
            int tracks = Count(at + 4, 512);
            _lengths.Add(F(at + 20));
            at += 48 + 4 * tracks;
            for (int j = 0; j < tracks; ++j)
            {
                int keys = Count(at + 4, 4096), target = I(at + 20);
                bool quad = data[at + 24] == 1;
                at += 28 + 4 * keys;
                var track = new Key[keys];
                for (int k = 0; k < keys; ++k, at += 28) track[k] = new Key(F(at + 20), V(at), V(at + 8), F(at + 24));
                if (!quad && target >= 0 && target < _labels.Count && keys > 0) _labels[target].Tracks[i] = track;
                if (!quad || target < 0 || target >= _parts.Count || keys == 0) continue;
                _parts[target].Tracks[i] = track;
                if (i == 0 && track[^1].Scale.IsEqualApprox(Vector2.One)) _parts[target].Rest = track[^1].At;
            }
        }
        _parts.Sort((a, b) => b.Depth.CompareTo(a.Depth));
    }

    internal void Refit(string name, Texture2D? art)
    {
        if (art == null || Find(name) is not { } part) return;
        for (int i = 0; i < part.Pieces.Count; ++i) part.Pieces[i] = (part.Pieces[i].Shape, art);
    }

    internal void Repaint(string name, Color color)
    {
        if (Find(name) is not { } part) return;
        for (int i = 0; i < part.Pieces.Count; ++i)
        {
            var (shape, art) = part.Pieces[i];
            using var arrays = shape.SurfaceGetArrays(0);
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            for (int k = 0; k < colors.Length; ++k) colors[k] = new Color(color * MathF.Max(colors[k].R, MathF.Max(colors[k].G, colors[k].B)), colors[k].A);
            arrays[(int)Mesh.ArrayType.Color] = colors;
            var painted = new ArrayMesh();
            painted.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            part.Pieces[i] = (painted, art);
        }
        part.Plain = null;
    }

    private static Color Argb(uint c) => Color.Color8((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24));

    private static ArrayMesh Shape(Vector2[] points, Vector2[] uv, Color[] colors, int[] triangles)
    {
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = triangles;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static Dictionary<string, (ArrayMesh, Texture2D?)> Shapes(GameAssets assets, GameEntry panel)
    {
        var shapes = new Dictionary<string, (ArrayMesh, Texture2D?)>();
        if (assets.Find(panel, 21, panel.Hash) is not { } model) return shapes;
        var data = model.ReadBytes(16 << 20);
        int I(int at) => BitConverter.ToInt32(data, at);
        string Name(int at)
        {
            int end = Array.IndexOf(data, (byte)0, at + 4, 28);
            return Encoding.ASCII.GetString(data, at + 4, end < 0 ? 28 : end - at - 4);
        }
        int count = I(8), table = I(12);
        for (int i = 0; i < count; ++i)
        {
            int record = table + 12 * i;
            if (BitConverter.ToUInt16(data, record + 2) is not (512 or 513)) continue;
            int mesh = I(record + 4);
            if (I(mesh + 8) < 1) continue;
            int part = I(I(mesh + 12) + 4), indices = I(part + 44), order = I(part + 48);
            int vertices = I(part + 56), first = I(part + 60), stride = I(part + 72);
            if (stride != 24 || vertices is < 3 or > 4096) continue;
            var (points, uv, colors) = (new Vector2[vertices], new Vector2[vertices], new Color[vertices]);
            for (int v = 0; v < vertices; ++v)
            {
                int p = first + v * stride;
                points[v] = new Vector2(BitConverter.ToSingle(data, p), BitConverter.ToSingle(data, p + 4));
                uv[v] = new Vector2(BitConverter.ToSingle(data, p + 12), BitConverter.ToSingle(data, p + 16));
                colors[v] = Argb(BitConverter.ToUInt32(data, p + 20));
            }
            bool list = I(part + 40) == 4;
            var triangles = new List<int>();
            for (int k = 0; k + 2 < indices; k += list ? 3 : 1)
            {
                int a = BitConverter.ToUInt16(data, order + 2 * k), b = BitConverter.ToUInt16(data, order + 2 * k + 2),
                    c = BitConverter.ToUInt16(data, order + 2 * k + 4);
                if (a != b && b != c && a != c) triangles.AddRange([a, b, c]);
            }
            if (triangles.Count > 0)
                shapes[Name(I(mesh)).ToLowerInvariant()] = (Shape(points, uv, colors, [.. triangles]), assets.ResolveTexture(panel, Name(I(part))));
        }
        return shapes;
    }

    private static Key Sample(Key[] track, float time)
    {
        int k = 0;
        while (k + 1 < track.Length && track[k + 1].Time <= time) ++k;
        var from = track[k];
        if (k + 1 >= track.Length) return from;
        var to = track[k + 1];
        float t = Math.Clamp((time - from.Time) / MathF.Max(0.0001f, to.Time - from.Time), 0f, 1f);
        return new Key(time, from.At.Lerp(to.At, t), from.Scale.Lerp(to.Scale, t), Mathf.Lerp(from.Alpha, to.Alpha, t));
    }

    public void Draw(CanvasItem canvas, Transform2D frame, int clip, float time, string gauge = "", float full = 1f, Func<string, bool>? shown = null, Func<string, Vector2>? moved = null, float wide = 640f)
    {
        int behind = wide == 640f ? -1 : _parts.FindLastIndex(p => p.Bounds.Position.X <= 4f && p.Bounds.End.X >= 636f), at = 0;
        var grown = frame * new Transform2D(new Vector2(wide / 640f, 0f), Vector2.Down, new Vector2(320f - wide / 2f, 0f));
        foreach (var part in _parts)
        {
            bool stretched = at++ <= behind;
            if (shown?.Invoke(part.Name) == false) continue;
            var key = part.Tracks.TryGetValue(clip, out var track) ? Sample(track, time) : new Key(0f, part.Rest, Vector2.One, 1f);
            if (key.Alpha <= 0f) continue;
            bool shape = part.Bounds == default;
            var pose = (stretched ? grown : frame) * new Transform2D(new Vector2(key.Scale.X, 0f), new Vector2(0f, key.Scale.Y), key.At + (moved?.Invoke(part.Name) ?? Vector2.Zero));
            if (!shape) pose *= new Transform2D(0f, -part.Rest);
            if (gauge != "" && part.Name.Equals(gauge, StringComparison.OrdinalIgnoreCase))
            {
                if (full <= 0f) continue;
                float left = part.Bounds.Position.X;
                pose *= new Transform2D(new Vector2(MathF.Min(full, 1f), 0f), Vector2.Down, new Vector2(left - left * MathF.Min(full, 1f), 0f));
            }
            foreach (var (mesh, art) in part.Pieces) canvas.DrawMesh(mesh, art, pose, new Color(1f, 1f, 1f, key.Alpha));
        }
    }

    public void Write(int clip, float time, Action<string, Vector2, Vector2, float> write)
    {
        foreach (var (name, rest, off, tracks) in _labels)
        {
            var key = tracks.TryGetValue(clip, out var track) ? Sample(track, time) : new Key(0f, rest - off, Vector2.One, 1f);
            if (key.Alpha > 0f) write(name, key.At + off * key.Scale, key.Scale, key.Alpha);
        }
    }

    public Rect2 Bounds(string part) => Find(part)?.Bounds ?? default;

    public Color Tone(string name) => Find(name) is { } part && Bare(part).Count > 0 ? part.Tone : Colors.White;

    private static List<ArrayMesh> Bare(Part part)
    {
        if (part.Plain != null) return part.Plain;
        part.Plain = [];
        foreach (var (shape, _) in part.Pieces)
        {
            using var arrays = shape.SurfaceGetArrays(0);
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            if (part.Plain.Count == 0 && colors.Length > 0) part.Tone = colors[0];
            Array.Fill(colors, Colors.White);
            arrays[(int)Mesh.ArrayType.Color] = colors;
            var plain = new ArrayMesh();
            plain.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            part.Plain.Add(plain);
        }
        return part.Plain;
    }

    public void Paint(CanvasItem canvas, Transform2D frame, string name, Color color)
    {
        if (Find(name) is not { } part) return;
        var plain = Bare(part);
        for (int i = 0; i < plain.Count; ++i) canvas.DrawMesh(plain[i], part.Pieces[i].Art, frame, color);
    }

    public void Stamp(CanvasItem canvas, string name, Vector2 at, Vector2 right, Vector2 down, Color? tint = null, Texture2D? instead = null)
    {
        if (Find(name) is not { } part) return;
        var pose = new Transform2D(right, down, at) * new Transform2D(0f, -part.Bounds.GetCenter());
        foreach (var (mesh, art) in part.Pieces) canvas.DrawMesh(mesh, instead ?? art, pose, tint ?? Colors.White);
    }

    public void Fill(CanvasItem canvas, string name, Texture2D? instead) => Stamp(canvas, name, Bounds(name).GetCenter(), Vector2.Right, Vector2.Down, null, instead);
    public string[] Names => [.. _parts.Select(p => p.Name)];
}
