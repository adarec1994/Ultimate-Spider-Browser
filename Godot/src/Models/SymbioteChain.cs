using Godot;
using System;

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

    internal Color? Dye { get; init; }
    internal float Taper { get; init; } = 0.72f;

    private readonly Vector3[] _points = new Vector3[6];
    private Vector3 _profile;
    private Vector3[] _curve = [], _vertices = [], _normals = [];
    private Vector2[] _circle = [];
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

    private void BuildTopology(int steps, int sides)
    {
        _curve = new Vector3[5 * steps + 1];
        _vertices = new Vector3[_curve.Length * sides];
        _normals = new Vector3[_vertices.Length];
        _colors = new Color[_vertices.Length];
        _circle = new Vector2[sides];
        _indices = new int[(_curve.Length - 1) * sides * 6];
        Color color = Dye ?? Shape switch
        {
            CrossSection.Tongue => new(0.55f, 0.060f, 0.095f),
            CrossSection.Blade => new(0.62f, 0.035f, 0.025f),
            _ => new(0.16f, 0.055f, 0.23f)
        };
        int cursor = 0;
        for (int j = 0; j < sides; ++j)
        {
            _circle[j] = Vector2.FromAngle(Mathf.Tau * j / sides);
            Color shade = Shape == CrossSection.Tongue && _circle[j].Y > 0.7f
                ? color.Darkened(0.28f) : color;
            for (int ring = 0; ring < _curve.Length; ++ring)
            {
                int a = ring*sides + j;
                _colors[a] = shade;
                if (ring == _curve.Length - 1) break;
                int b = ring*sides + (j + 1) % sides;
                _indices[cursor++] = a;
                _indices[cursor++] = b;
                _indices[cursor++] = a + sides;
                _indices[cursor++] = b;
                _indices[cursor++] = b + sides;
                _indices[cursor++] = a + sides;
            }
        }
    }

    private Vector2 Radii(float along, float diameter)
    {
        if (Shape == CrossSection.Tongue)
        {
            float root = Math.Min(1, 0.58f + along * 3);
            float tip = Math.Clamp((1 - along) / 0.48f, 0, 1);
            return new Vector2(0.22f, 0.052f) * (diameter * root * tip);
        }
        if (Shape == CrossSection.Blade)
        {
            float root = Math.Min(1, 0.72f + along * 2);
            float tip = MathF.Pow(Math.Clamp((1 - along) / 0.56f, 0, 1), 1.18f);
            return new Vector2(0.26f, 0.070f) * (diameter * root * tip);
        }
        return Vector2.One * (diameter * 0.5f * (1 - Taper * along));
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

    private void Rebuild()
    {
        _pending = false;
        if (!IsInsideTree() || _surface == null) return;
        float diameter = Math.Clamp(Profile.X, 0, 4);
        if (_extension > 0) diameter = Math.Max(0.22f * _extension, diameter);
        if (diameter <= 0.0001f || !float.IsFinite(diameter))
        {
            if (_surface.GetSurfaceCount() != 0) _surface.ClearSurfaces();
            return;
        }
        int steps = Shape == CrossSection.Tube ? 4 : 8;
        int sides = Shape switch { CrossSection.Tongue => 12, CrossSection.Blade => 10, _ => 8 };
        if (_circle.Length != sides) BuildTopology(steps, sides);

        for (int span = 0; span < 5; ++span)
            for (int j = 0; j < steps; ++j)
                _curve[span*steps+j] = _points[span].CubicInterpolate(_points[span+1],
                    _points[Math.Max(span-1, 0)], _points[Math.Min(span+2, 5)], j / (float)steps);
        _curve[^1] = _points[^1];
        if (_extension > 0)
        {
            bool animated = Profile.X > 0.01f;
            var root = animated ? _points[0] : _base;
            for (int i = 0; i < _curve.Length; ++i)
            {
                float t = i / (float)(_curve.Length - 1);
                Vector3 curve = animated ? _curve[i] : root;
                Vector3 line = root.Lerp(_tip, t);
                if (animated) line += (curve - root.Lerp(_points[^1], t)) * ((1 - t) * 0.45f);
                _curve[i] = curve.Lerp(line, _extension);
            }
        }

        Vector3 side = Vector3.Zero;
        for (int i = 0; i < _curve.Length; ++i)
        {
            var tangent = (_curve[Math.Min(i+1, _curve.Length-1)] - _curve[Math.Max(0, i-1)]).Normalized();
            if (tangent.IsZeroApprox()) tangent = Vector3.Up;
            side -= tangent * side.Dot(tangent);
            if (side.LengthSquared() < 1e-8f)
                side = tangent.Cross(Math.Abs(tangent.Y) > 0.9f ? Vector3.Right : Vector3.Up);
            side = side.Normalized();
            var up = side.Cross(tangent).Normalized();
            var radius = Radii((float)i / (_curve.Length-1), diameter);
            for (int j = 0; j < sides; ++j)
            {
                var u = side * _circle[j].X;
                var v = up * _circle[j].Y;
                int index = i*sides + j;
                _vertices[index] = _curve[i] + u * radius.X + v * radius.Y;
                _normals[index] = (u / Math.Max(0.0001f, radius.X) + v / Math.Max(0.0001f, radius.Y)).Normalized();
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

    internal static void Attach(Skeleton3D rig, int mask, string model, PcmShader materials)
    {
        bool carnage = model.Contains("carnage", StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < Names.Length; ++i)
        {
            if ((mask & (1 << i)) == 0) continue;
            rig.AddChild(new SymbioteChain
            {
                Name = Names[i],
                Shape = i == 4 ? CrossSection.Tongue : carnage ? CrossSection.Blade : CrossSection.Tube,
                Skeleton = new NodePath(""),
                MaterialOverride = materials.Procedural()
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
