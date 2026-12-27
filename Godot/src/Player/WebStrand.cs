using Godot;
using SpiderBrowser.Combat;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class WebStrand : MeshInstance3D, IHeroWeb
{
    private sealed class Tail(Vector3[] points)
    {
        internal readonly Vector3[] Points = points;
        internal readonly Vector3[] Old = (Vector3[])points.Clone();
        internal readonly float[] Spans = Lengths(points);
        internal float Age;

        private static float[] Lengths(Vector3[] points)
        {
            var spans = new float[points.Length - 1];
            for (int i = 0; i < spans.Length; i++) spans[i] = points[i].DistanceTo(points[i + 1]);
            return spans;
        }
    }

    private const int TailPoints = 10;
    public Texture2D? Texture { get; set; }
    public Vector3 Grip { get; set; }
    internal Vector3? Spare { get; set; }
    public Vector3[] Points { get; private set; } = [];
    public Node3D? Splat { get; private set; }
    public int ReleasedCount => _released.Count;
    private readonly ImmediateMesh _strip = new();
    private readonly StandardMaterial3D _material = new();
    internal Material Look => _material;
    internal static Color Dye { get; private set; } = Colors.White;
    private Color _dye = Colors.White;
    public Color Tint => _dye;

    internal bool Mirrored { get; set; }

    public override void _EnterTree()
    {
        if (!Mirrored) Dye = _dye;
    }

    internal void Mirror(Vector3[] points, float dt)
    {
        if (points.Length < 2 && Points.Length > 0) ((IHeroWeb)this).Release();
        if (points.Length < 2 && _released.Count == 0)
        {
            if (Visible) _strip.ClearSurfaces();
            Visible = false;
            return;
        }
        _strip.ClearSurfaces();
        _eye = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        Fall(dt);
        Visible = true;
        if (points.Length < 2) return;
        Points = points;
        Draw(points);
    }

    internal void Paint(Color dye)
    {
        _dye = _material.AlbedoColor = dye;
        if (IsInsideTree() && !Mirrored) Dye = dye;
        foreach (var child in GetChildren())
            if (child is GeometryInstance3D { MaterialOverride: StandardMaterial3D splat }) splat.AlbedoColor = dye;
    }
    private readonly List<Tail> _released = [];
    private readonly Vector3[] _loose = new Vector3[TailPoints], _old = new Vector3[TailPoints];
    private readonly List<Vector3> _curve = [];
    private bool _hasLoose;
    private float _progress, _phase;
    private int _curl;
    private Vector3 _eye;

    public override void _Ready()
    {
        GlobalTransform = Transform3D.Identity;
        Mesh = _strip;
        _material.AlbedoTexture = Texture;
        _material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        _material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        _material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        _material.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
        _material.VertexColorUseAsAlbedo = true;
    }

    void IHeroWeb.Signals(SpiderMan body, List<ClipSignal> signals) { }

    private sealed class Shot(string limb, IMark? mark, Vector3 end)
    {
        internal readonly string Limb = limb;
        internal readonly IMark? Mark = mark;
        internal Vector3 End = end;
        internal float Age;
        internal bool Loose;
    }

    private const float Flight = 0.133f;
    private readonly List<Shot> _shots = [];
    public int Shots => _shots.Count;

    void IHeroWeb.Shoot(string limb, IMark? mark, Vector3 end)
    {
        _shots.RemoveAll(s => s.Limb == limb);
        if (_shots.Count < 2) _shots.Add(new Shot(limb, mark, end));
    }

    void IHeroWeb.LetGo(string limb)
    {
        if (_shots.Find(s => s.Limb == limb) is { Loose: false } shot) (shot.Loose, shot.Age) = (true, 0f);
    }

    private void Fly(SpiderMan body, float dt)
    {
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            var shot = _shots[i];
            shot.Age += dt;
            float share = shot.Age / Flight;
            if (shot.Mark is { } mark) shot.End = mark.Chest;
            if (shot.Loose && share >= 1f || body.Tip(shot.Limb) is not { } hand)
            {
                _shots.RemoveAt(i);
                continue;
            }
            var reached = hand.Lerp(shot.End, MathF.Min(share, 1f));
            Ribbon(shot.Loose ? [reached, shot.End] : [hand, reached], float.PositiveInfinity);
            if (!shot.Loose && body.Assaulting == "") (shot.Loose, shot.Age) = (true, 0f);
        }
    }

    void IHeroWeb.Fire(SpiderMan body)
    {
        _progress = 0f;
        Points = [];
        _hasLoose = false;
        _phase = (float)GD.RandRange(1.0, 3.0);
        _curl = GD.RandRange(0, 2);
        if (body.Line == WebLine.Swing)
            body.Sounds?.Web("SWING", (body.GlobalPosition + body.RootOffset).DistanceTo(body.Anchor));
    }

    void IHeroWeb.Reset()
    {
        HideSplat();
        Points = [];
        _released.Clear();
        _shots.Clear();
        _strip.ClearSurfaces();
        Hide();
    }

    private void HideSplat()
    {
        Splat?.Hide();
        Splat = null;
    }

    private void Spline(Vector3[] p, int samples)
    {
        _curve.Clear();
        for (int i = 1; i < p.Length; i++)
        {
            Vector3 a = p[i - 1], b = p[i];
            var prev = i > 1 ? p[i - 2] : a + (a - b);
            var after = i + 1 < p.Length ? p[i + 1] : b + (b - a);
            var c0 = prev + 4f * a + b;
            var c1 = 3f * (b - prev);
            var c2 = 3f * (prev - 2f * a + b);
            var c3 = after - prev + 3f * (a - b);
            for (int j = 0; j < samples - 1; j++)
            {
                float t = (float)j / (samples - 1);
                _curve.Add((c0 + (c1 + (c2 + c3 * t) * t) * t) / 6f);
            }
        }
        _curve.Add(p[^1]);
    }

    private const int Twin = 3;

    private void Draw(Vector3[] points)
    {
        if (points.Length != Twin)
        {
            Ribbon(points, float.PositiveInfinity);
            return;
        }
        Ribbon([points[0], points[1]], float.PositiveInfinity);
        Ribbon([points[2], points[1]], float.PositiveInfinity);
    }

    private void Ribbon(Vector3[] points, float limit, float alpha = 1f, int samples = 10)
    {
        if (points.Length < 2 || limit <= 0.0001f) return;
        Spline(points, samples);
        float distance = 0f;
        _strip.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, _material);
        _strip.SurfaceSetColor(new Color(1f, 1f, 1f, alpha));
        for (int i = 0; i < _curve.Count; i++)
        {
            var pos = _curve[i];
            var prev = _curve[Math.Max(0, i - 1)];
            if (i > 0)
            {
                float section = prev.DistanceTo(pos);
                if (distance + section > limit) pos = prev.MoveToward(pos, limit - distance);
                distance += section;
            }
            var tangent = _curve[Math.Min(_curve.Count - 1, i + 1)] - prev;
            var edge = tangent.Cross(pos - _eye).Normalized() * 0.05f;
            float v = -MathF.Min(distance, limit) * 1.5f;
            _strip.SurfaceSetUV(new Vector2(0f, v));
            _strip.SurfaceAddVertex(pos - edge);
            _strip.SurfaceSetUV(new Vector2(1f, v));
            _strip.SurfaceAddVertex(pos + edge);
            if (distance >= limit) break;
        }
        _strip.SurfaceEnd();
    }

    private Vector3 Rest(int i, Vector3 axis, Vector3 side, Vector3 across)
    {
        if (_curl == 0)
        {
            float turn = i % 6 * MathF.Tau / 3f;
            return axis * (0.1f * MathF.Ceiling(i / 6f) + MathF.Sin(turn) * 0.1f) + side * (0.1f * (1f - MathF.Cos(turn)));
        }
        float t = i / 10f;
        float radius = _curl == 1 ? 0.2f * MathF.Pow(1f - MathF.Abs(1f - 2f * t), 2f) : 0.1f * t * t;
        float angle = MathF.Tau * _phase * i / 9f;
        return axis * (0.05f * i) + (side * MathF.Cos(angle) + across * MathF.Sin(angle)) * radius;
    }

    private void Curl(Vector3 hand, Vector3 velocity, float dt)
    {
        var pull = Vector3.Down * 20f - velocity.LimitLength(20f);
        var axis = pull.IsZeroApprox() ? Vector3.Down : pull.Normalized();
        var side = axis.Cross(MathF.Abs(axis.X) < 0.95f ? Vector3.Right : Vector3.Forward).Normalized();
        var across = side.Cross(axis);
        float weight = MathF.Min(velocity.Length() / 25f, 1f);
        if (!_hasLoose)
        {
            for (int i = 0; i < TailPoints; i++) _loose[i] = _old[i] = hand + axis * (0.05f * i);
            _hasLoose = true;
        }
        var shift = hand - _loose[0];
        var points = new Vector3[TailPoints];
        points[0] = _loose[0] = hand;
        for (int i = 1; i < TailPoints; i++)
        {
            var p = _loose[i];
            var projected = p + (p - _old[i]) * MathF.Exp(-5f * dt) + pull * dt * dt;
            _old[i] = p;
            var offset = projected + shift * (1f - i * 0.1f) - _loose[i - 1];
            _loose[i] = _loose[i - 1] + offset.Normalized() * 0.055f;
            points[i] = (hand + Rest(i, axis, side, across)).Lerp(_loose[i], weight);
        }
        Ribbon(points, float.PositiveInfinity, 1f, 5);
    }

    private void Impact(SpiderMan body, Vector3 target, Vector3 normal)
    {
        var n = normal.Normalized();
        if (n.IsZeroApprox()) return;
        var frame = Basis.LookingAt(n, MathF.Abs(n.Y) < 0.99f ? Vector3.Up : Vector3.Right, true);
        var missing = Vector3.Zero;
        bool corner = false;
        foreach (var offset in new[] { frame.X + frame.Y, frame.X - frame.Y, -frame.X + frame.Y, -frame.X - frame.Y })
        {
            var pos = target + offset * 0.5f;
            if (body.Ray(pos + n, pos - n) is { } hit && hit.Normal.Dot(n) >= 0.5f) continue;
            corner = true;
            missing += offset;
        }
        if (corner && !missing.IsZeroApprox())
            frame = frame.Rotated(n, (-frame.X + frame.Y).SignedAngleTo(-missing, n));
        Splat = GetNodeOrNull<Node3D>(corner ? "WEBSPLAT_CRNR" : "SPDYWEBSPLATTER");
        if (Splat == null) return;
        Splat.GlobalTransform = new Transform3D(frame, target + n * 0.1f);
        Splat.Show();
    }

    void IHeroWeb.Release()
    {
        HideSplat();
        if (Points.Length > Twin)
        {
            if (_released.Count == 3) _released.RemoveAt(0);
            _released.Add(new Tail(Points));
        }
        Points = [];
    }

    private void Fall(float dt)
    {
        for (int i = _released.Count - 1; i >= 0; i--)
        {
            var tail = _released[i];
            tail.Age += dt;
            if (tail.Age >= 1f)
            {
                _released.RemoveAt(i);
                continue;
            }
            var points = tail.Points;
            for (int j = points.Length - 2; j >= 0; j--)
            {
                var p = points[j];
                var next = p + (p - tail.Old[j]) * MathF.Exp(-5f * dt) + Vector3.Down * 20f * dt * dt;
                tail.Old[j] = p;
                points[j] = points[j + 1] + (next - points[j + 1]).Normalized() * tail.Spans[j];
            }
            Ribbon(points, float.PositiveInfinity, 1f - Mathf.SmoothStep(0.55f, 1f, tail.Age));
        }
    }

    void IHeroWeb.UpdateStrand(SpiderMan body, Vector3 hand, float dt)
    {
        if (body.Line == WebLine.None && _released.Count == 0 && !Visible && _shots.Count == 0) return;
        _strip.ClearSurfaces();
        _eye = (GetViewport().GetCamera3D() ?? body.Camera).GlobalPosition;
        Fall(dt);
        Fly(body, dt);
        Visible = body.Line != WebLine.None || _released.Count > 0 || _shots.Count > 0;
        if (body.Line == WebLine.None) return;
        var end = body.Anchor;
        if (body.Line == WebLine.Zip)
        {
            if (!body.WebZip.StrandActive)
            {
                if (Points.Length > 0)
                {
                    Points = [];
                    HideSplat();
                }
                Visible = _released.Count > 0 || _shots.Count > 0;
                return;
            }
            if (_progress == 0f)
            {
                body.Sounds?.Web("zip", hand.DistanceTo(end));
                Impact(body, end, body.WebZip.Normal);
                _progress = 1f;
            }
            Points = Spare is { } spare && body.Rig.FindBone("l_hand") is >= 0 and var left ? [hand, end, body.Rig.ToGlobal(body.Rig.GetBoneGlobalPose(left) * spare)] : [hand, end];
            Draw(Points);
            return;
        }
        float span = body.Swing.Length;
        float sag = 0.5f * (span - hand.DistanceTo(end) - 0.5f) + (span - 9f) / 9f;
        var drop = Vector3.Down * (sag >= 0.01f ? sag : 0f);
        Points = [hand, hand.Lerp(end, 0.2f) + drop, hand.Lerp(end, 0.7f) + drop, end];
        float before = _progress;
        _progress += dt * 1.5f;
        if (before < 1f && _progress >= 1f) Impact(body, end, body.Swing.Normal);
        Ribbon(Points, _progress >= 1f ? float.PositiveInfinity : _progress * hand.DistanceTo(end));
        Curl(hand, body.Velocity, dt);
    }
}
