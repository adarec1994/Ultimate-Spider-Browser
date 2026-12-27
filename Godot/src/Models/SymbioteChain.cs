using Godot;
using SpiderBrowser.Archive;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

[Tool]
public partial class SymbioteChain : MeshInstance3D
{
    internal const string MaskKey = "_usm_chain_mask";
    internal static readonly string[] Names =
        ["UpLeftTent", "UpRightTent", "LowLeftTent", "LowRightTent", "Tongue"];
    internal static readonly string[] Properties =
        [nameof(Profile), nameof(Point1), nameof(Point2), nameof(Point3), nameof(Point4), nameof(Point5), nameof(Point6)];

    public enum CrossSection { Tube, Blade, Tongue }

    [Export] public CrossSection Shape { get; set; }

    [Export] public Vector3 Profile { get => _profile; set => Change(ref _profile, value); }
    [Export] public Vector3 Point1 { get => _points[0]; set => Change(ref _points[0], value); }
    [Export] public Vector3 Point2 { get => _points[1]; set => Change(ref _points[1], value); }
    [Export] public Vector3 Point3 { get => _points[2]; set => Change(ref _points[2], value); }
    [Export] public Vector3 Point4 { get => _points[3]; set => Change(ref _points[3], value); }
    [Export] public Vector3 Point5 { get => _points[4]; set => Change(ref _points[4], value); }
    [Export] public Vector3 Point6 { get => _points[5]; set => Change(ref _points[5], value); }

    internal bool Barbed { get; init; }

    private const float Swell = 4.5f, Thinnest = 0.01f, Folded = 0.1f, Furthest = 9.9f;
    private const int Sides = 5, First = 200, Each = 7;
    internal static readonly int Told = Names.Length * Each;
    internal static readonly Color Suit = Color.Color8(0x53, 0x3E, 0x68), Flesh = Color.Color8(0xFF, 0x2C, 0x2C);
    private static readonly (float At, float Wide)[] Tapered = [(0f, 0.234f), (0.9046f, 0.045f), (0.97f, 0.028f), (1f, 0f)], Pointed = [(0f, 0.2f), (1f, 0f)],
        Notched = [(0f, 0.21f), (0.44f, 0.2f), (0.48f, 0.11f), (0.52f, 0.19f), (0.76f, 0.18f), (0.8f, 0.09f), (0.85f, 0.16f), (1f, 0f)];

    private int Knots => Shape == CrossSection.Tongue && !Barbed ? 5 : 6;
    private float Girth => Shape == CrossSection.Tongue ? Barbed ? 0.15f : 0.22f : Barbed ? 0.2f : 0.4f;

    private readonly Vector3[] _points = new Vector3[6];
    private Vector3 _profile;
    private Vector3[] _curve = [], _vertices = [], _normals = [];
    private float[] _wide = [];
    private Color[] _colors = [];
    private int[] _indices = [];
    private bool _pending;
    private ArrayMesh? _surface;

    private void Change(ref Vector3 slot, Vector3 value)
    {
        if (slot == value) return;
        slot = value;
        Schedule();
    }

    public override void _EnterTree()
    {
        _surface = new ArrayMesh { ResourceName = Name };
        Mesh = _surface;
        Schedule();
    }

    private void Schedule()
    {
        if (_pending || !IsInsideTree()) return;
        _pending = true;
        Callable.From(Rebuild).CallDeferred();
    }

    private void BuildTopology(int steps)
    {
        _curve = new Vector3[(Knots - 1) * steps + 1];
        _wide = new float[_curve.Length];
        _vertices = new Vector3[_curve.Length * Sides];
        _normals = new Vector3[_vertices.Length];
        _colors = new Color[_vertices.Length];
        _indices = new int[(_curve.Length - 1) * Sides * 6];
        Array.Fill(_colors, Barbed || Shape == CrossSection.Tongue ? Flesh : Suit);
        var outline = Barbed ? Notched : Shape == CrossSection.Tongue ? Pointed : Tapered;
        int cursor = 0;
        for (int ring = 0; ring < _curve.Length; ++ring)
        {
            _wide[ring] = Girth * Swell * Width(outline, ring / (_curve.Length - 1f));
            if (ring == _curve.Length - 1) break;
            for (int j = 0; j < Sides; ++j)
            {
                int a = ring * Sides + j, b = ring * Sides + (j + 1) % Sides;
                foreach (int corner in (ReadOnlySpan<int>)[a, b, a + Sides, b, b + Sides, a + Sides]) _indices[cursor++] = corner;
            }
        }
    }

    private static float Width((float At, float Wide)[] outline, float along)
    {
        int next = 1;
        while (next < outline.Length - 1 && along > outline[next].At + 1e-4f) ++next;
        var (from, to) = (outline[next - 1], outline[next]);
        return Mathf.Lerp(from.Wide, to.Wide, Math.Clamp((along - from.At) / (to.At - from.At), 0f, 1f));
    }

    internal void Lay(Transform3D into, Vector3[] path, float width)
    {
        for (int i = 0; i < _points.Length; ++i) _points[i] = into * path[i];
        _profile = new Vector3(width, 0f, 0f);
        Schedule();
    }

    internal void Fold()
    {
        if (_profile == Vector3.Zero) return;
        _profile = Vector3.Zero;
        Schedule();
    }

    private float _extension;
    private Vector3 _tip, _base;
    public void Reach(Vector3 tip, Vector3 origin, float weight)
    {
        if (_extension == 0 && weight <= 0) return;
        _extension = Mathf.Clamp(weight, 0f, 1f);
        _tip = tip;
        _base = origin;
        Schedule();
    }

    private void Stretch(Span<Vector3> path)
    {
        var root = path[0];
        float whole = root.DistanceTo(path[^1]), reach = root.DistanceTo(_tip);
        if (whole < 1e-4f || reach < 1e-4f) return;
        var way = (_tip - root) / reach;
        foreach (ref var knot in path)
        {
            float share = root.DistanceTo(knot) / whole, weight = share * _extension * _extension;
            var near = whole > reach ? root + (knot - root) * (reach / whole) : knot;
            knot = near.Lerp(root + way * (reach * share), Math.Clamp(weight, 0f, 1f));
        }
    }

    private float Course(Span<Vector3> path)
    {
        float width = Math.Clamp(Profile.X, 0f, 4f);
        if (_extension > 0f) width = Math.Max(0.22f * _extension, width);
        if (width < Thinnest || !float.IsFinite(width)) return 0f;
        if (_extension > 0f && Profile.X <= Thinnest)
            for (int i = 0; i < path.Length; ++i) path[i] = _base.Lerp(_tip, _extension * i / (path.Length - 1f));
        else
        {
            _points.AsSpan(0, path.Length).CopyTo(path);
            if (_extension > 0f) Stretch(path);
        }
        return width;
    }

    internal static void Tell(Skeleton3D rig, List<(byte Bone, Vector3 At)> into)
    {
        Span<Vector3> path = stackalloc Vector3[6];
        for (int i = 0; i < Names.Length; ++i)
        {
            if (rig.GetNodeOrNull<SymbioteChain>(Names[i]) is not { } chain) continue;
            var knots = path[..chain.Knots];
            float width = chain.Course(knots);
            into.Add(((byte)(First + i * Each), new Vector3(width, 0f, 0f)));
            if (width <= 0f) continue;
            for (int k = 0; k < knots.Length; ++k) into.Add(((byte)(First + i * Each + 1 + k), (chain.Transform * knots[k] * Folded).LimitLength(Furthest)));
        }
    }

    internal static void Heed(List<(byte Bone, Vector3 At)> from, Vector3[] into)
    {
        Array.Clear(into);
        foreach (var (bone, at) in from)
            if (bone >= First && bone - First < into.Length) into[bone - First] = at;
    }

    internal static void Echo(Skeleton3D rig, Vector3[] from, Vector3[] to, float share)
    {
        var path = new Vector3[6];
        for (int i = 0; i < Names.Length; ++i)
        {
            if (rig.GetNodeOrNull<SymbioteChain>(Names[i]) is not { } chain) continue;
            float before = from[i * Each].X, after = to[i * Each].X;
            if (after <= 0f)
            {
                chain.Fold();
                continue;
            }
            for (int k = 0; k < path.Length; ++k)
            {
                var knot = to[i * Each + 1 + k];
                path[k] = (before > 0f ? from[i * Each + 1 + k].Lerp(knot, share) : knot) / Folded;
            }
            chain.Lay(Transform3D.Identity, path, before > 0f ? Mathf.Lerp(before, after, share) : after);
        }
    }

    private void Rebuild()
    {
        _pending = false;
        if (!IsInsideTree() || _surface == null) return;
        int knots = Knots, steps = knots - 1;
        Span<Vector3> path = stackalloc Vector3[knots];
        float width = Course(path);
        if (width <= 0f)
        {
            if (_surface.GetSurfaceCount() != 0) _surface.ClearSurfaces();
            return;
        }
        if (_wide.Length != (knots - 1) * steps + 1) BuildTopology(steps);

        for (int span = 0; span < knots - 1; ++span)
        {
            Vector3 from = path[span], to = path[span + 1], before = span > 0 ? path[span - 1] : 2f * from - to, after = span + 2 < knots ? path[span + 2] : 2f * to - from;
            for (int j = 0; j < steps; ++j) _curve[span * steps + j] = from.CubicInterpolate(to, before, after, j / (float)steps);
        }
        _curve[^1] = path[^1];

        Vector3 side = Vector3.Zero;
        for (int i = 0; i < _curve.Length; ++i)
        {
            var tangent = (_curve[Math.Min(i + 1, _curve.Length - 1)] - _curve[Math.Max(0, i - 1)]).Normalized();
            if (tangent.IsZeroApprox()) tangent = Vector3.Up;
            side -= tangent * side.Dot(tangent);
            if (side.LengthSquared() < 1e-8f)
                side = tangent.Cross(Math.Abs(tangent.Y) > 0.9f ? Vector3.Right : Vector3.Up);
            side = side.Normalized();
            var up = side.Cross(tangent).Normalized();
            float radius = _wide[i] * width;
            for (int j = 0; j < Sides; ++j)
            {
                var (sin, cos) = MathF.SinCos(Mathf.Tau * j / Sides);
                int index = i * Sides + j;
                _normals[index] = side * cos + up * sin;
                _vertices[index] = _curve[i] + _normals[index] * radius;
            }
        }

        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _vertices;
        arrays[(int)Mesh.ArrayType.Normal] = _normals;
        arrays[(int)Mesh.ArrayType.Color] = _colors;
        arrays[(int)Mesh.ArrayType.Index] = _indices;
        _surface.ClearSurfaces();
        _surface.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    internal static void Attach(Skeleton3D rig, int mask, GameEntry model, GameAssets assets)
    {
        bool barbed = model.Name.Contains("carnage", StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < Names.Length; ++i)
        {
            if ((mask & (1 << i)) == 0) continue;
            bool tongue = i == 4;
            rig.AddChild(new SymbioteChain
            {
                Name = Names[i],
                Shape = tongue ? CrossSection.Tongue : barbed ? CrossSection.Blade : CrossSection.Tube,
                Barbed = barbed,
                Skeleton = new NodePath(""),
                MaterialOverride = assets.Materials.Glossy(assets.ResolveTexture(model, tongue && !barbed ? "shaded_tongue" : "shaded_tentacles"))
            });
        }
    }

    internal static void PoseIdle(AnimationPlayer player)
    {
        if (!IsInstanceValid(player) || !player.IsInsideTree() || !player.AssignedAnimation.IsEmpty) return;
        if (!player.GetAnimationLibrary("").HasMeta(MaskKey)) return;
        string idle = player.HasAnimation("venidl") ? "venidl" : "cng_idl";
        if (!player.HasAnimation(idle)) return;
        player.Play(idle);
        player.Seek(0, true);
        player.Pause();
    }
}
