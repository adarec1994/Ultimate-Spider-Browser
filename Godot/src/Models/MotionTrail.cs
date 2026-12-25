using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class MotionTrail : MeshInstance3D
{
    private const int Waits = 3, Fades = 8, Steps = 8;
    private const float Reach = 1.3f, HalfWidth = 0.35f, Tiles = 0.94f / 1.3f;
    private readonly ImmediateMesh _shape = new();
    private readonly StandardMaterial3D _look;
    private readonly Func<Vector3?> _limb;
    private readonly Func<Vector3> _body;
    private readonly Vector3 _from;
    private int _frame, _shown = -1;

    private MotionTrail(Texture2D art, Vector3 from, Func<Vector3?> limb, Func<Vector3> body)
    {
        (_from, _limb, _body, TopLevel, CastShadow, Mesh) = (from, limb, body, true, ShadowCastingSetting.Off, _shape);
        MaterialOverride = _look = new StandardMaterial3D
        {
            AlbedoTexture = art, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
    }

    public static void Leave(Node home, Texture2D art, Func<Vector3?> limb, Func<Vector3> body)
    {
        if (limb() is { } from) home.AddChild(new MotionTrail(art, from, limb, body) { Name = "MotionTrail" });
    }

    public override void _PhysicsProcess(double delta)
    {
        ++_frame;
        if (_shown >= 0)
        {
            if (++_shown >= Fades) QueueFree();
            else _look.AlbedoColor = new Color(1f, 1f, 1f, 1f - _shown / (float)Fades);
            return;
        }
        if (_frame <= Waits) return;
        if (_limb() is not { } now)
        {
            QueueFree();
            return;
        }
        if (now.IsEqualApprox(_from)) return;
        _shown = 0;
        Draw(now + (_body() - now).Normalized() * Reach, now + (_from - now).Normalized() * (0.5f * Reach), now);
    }

    private void Draw(Vector3 a, Vector3 b, Vector3 c)
    {
        var points = new List<Vector3>(2 * Steps);
        foreach (var (p, q, r, s) in new[] { (2f * a - b, a, b, c), (a, b, c, 2f * c - b) })
            for (int k = points.Count == 0 ? 0 : 1; k < Steps; ++k) points.Add(q.CubicInterpolate(r, p, s, k / (Steps - 1f)));
        _shape.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        var up = Vector3.Up;
        float along = 0f;
        for (int i = 0; i < points.Count; ++i)
        {
            var way = (points[Math.Min(i + 1, points.Count - 1)] - points[Math.Max(i - 1, 0)]).Normalized();
            if (MathF.Abs(way.Dot(up)) > 0.99f) up = MathF.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up;
            var side = way.Cross(up).Normalized();
            up = side.Cross(way);
            if (i > 0) along += points[i].DistanceTo(points[i - 1]) * Tiles;
            _shape.SurfaceSetUV(new Vector2(0f, along));
            _shape.SurfaceAddVertex(points[i] - side * HalfWidth);
            _shape.SurfaceSetUV(new Vector2(1f, along));
            _shape.SurfaceAddVertex(points[i] + side * HalfWidth);
        }
        _shape.SurfaceEnd();
    }
}
