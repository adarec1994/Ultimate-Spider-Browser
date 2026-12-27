using Godot;
using System;

namespace SpiderBrowser.Player;

public partial class Strand : MeshInstance3D
{
    private const int Sides = 8;
    private ArrayMesh _surface = null!;
    private int _rings;
    private Vector3[] _spots = [], _normals = [];
    private Color[] _shades = [];
    private int[] _faces = [];
    private bool _drawn;

    internal Color Shade { get; init; } = Colors.Black;
    internal Func<float, Vector2>? Shape { get; init; }

    internal static Strand Of(string name, int rings, Color shade, Func<float, Vector2> shape) => new()
    {
        Name = name, _rings = rings, Shade = shade, Shape = shape, TopLevel = true, CastShadow = ShadowCastingSetting.Off, ExtraCullMargin = 4f,
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
    };

    public override void _Ready()
    {
        Mesh = _surface = new ArrayMesh();
        int spots = _rings * Sides;
        (_spots, _normals, _shades) = (new Vector3[spots], new Vector3[spots], new Color[spots]);
        Array.Fill(_shades, Shade);
        _faces = new int[(_rings - 1) * Sides * 6];
        int at = 0;
        for (int ring = 0; ring < _rings - 1; ++ring)
            for (int side = 0; side < Sides; ++side)
            {
                int a = ring * Sides + side, b = ring * Sides + (side + 1) % Sides;
                foreach (int corner in (ReadOnlySpan<int>)[a, b, a + Sides, b, b + Sides, a + Sides]) _faces[at++] = corner;
            }
    }

    internal void Fold()
    {
        if (!_drawn) return;
        _drawn = false;
        _surface.ClearSurfaces();
    }

    private static Vector3 Along(ReadOnlySpan<Vector3> path, float at)
    {
        float place = Math.Clamp(at, 0f, 1f) * (path.Length - 1);
        int i = Math.Min((int)place, path.Length - 2);
        return path[i].CubicInterpolate(path[i + 1], path[Math.Max(i - 1, 0)], path[Math.Min(i + 2, path.Length - 1)], place - i);
    }

    internal void Lay(ReadOnlySpan<Vector3> path, float width, Material? look)
    {
        if (width < 0.004f || path.Length < 2 || !path[0].IsFinite())
        {
            Fold();
            return;
        }
        if (MaterialOverride != look) MaterialOverride = look;
        var from = path[0];
        GlobalTransform = new Transform3D(Basis.Identity, from);
        Vector3 side = Vector3.Zero, before = from, now = Along(path, 0f);
        for (int ring = 0; ring < _rings; ++ring)
        {
            float along = (float)ring / (_rings - 1);
            var next = Along(path, (ring + 1f) / (_rings - 1));
            var way = next - before;
            way = way.LengthSquared() > 1e-10f ? way.Normalized() : Vector3.Up;
            side -= way * side.Dot(way);
            if (side.LengthSquared() < 1e-6f) side = way.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up);
            side = side.Normalized();
            var up = side.Cross(way).Normalized();
            var wide = (Shape?.Invoke(along) ?? Vector2.One) * (0.5f * width);
            for (int i = 0; i < Sides; ++i)
            {
                var (sin, cos) = MathF.SinCos(Mathf.Tau * i / Sides);
                int spot = ring * Sides + i;
                _spots[spot] = now - from + side * (cos * wide.X) + up * (sin * wide.Y);
                _normals[spot] = (side * (cos / MathF.Max(wide.X, 1e-4f)) + up * (sin / MathF.Max(wide.Y, 1e-4f))).Normalized();
            }
            (before, now) = (now, next);
        }
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _spots;
        arrays[(int)Mesh.ArrayType.Normal] = _normals;
        arrays[(int)Mesh.ArrayType.Color] = _shades;
        arrays[(int)Mesh.ArrayType.Index] = _faces;
        _surface.ClearSurfaces();
        _surface.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _drawn = true;
    }
}
