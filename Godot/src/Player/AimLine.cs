using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed partial class AimLine : MeshInstance3D
{
    private static readonly float[] Corners = [0f, 0.1f, 0.2f, 0.5f, 0.9f, 1.4f, 2f, 2.7f];
    private const int Steps = 5;
    private const float Radius = 1f, FadeTime = 0.2f;
    private readonly ImmediateMesh _band = new();
    private readonly StandardMaterial3D _look, _end;
    private float _strength;
    private bool _on;

    public AimLine(Texture2D? look, Texture2D? end)
    {
        (_look, _end) = (Material(look), Material(end ?? look));
        (Mesh, CastShadow, TopLevel, Visible) = (_band, ShadowCastingSetting.Off, true, false);

        static StandardMaterial3D Material(Texture2D? texture) => new()
        {
            AlbedoTexture = texture, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = false, DisableFog = true
        };
    }

    public void Show(Vector3 from, Vector3 speed, float weight)
    {
        (_on, Visible) = (true, true);
        GlobalTransform = Transform3D.Identity;
        Span<Vector3> corners = stackalloc Vector3[Corners.Length + 2];
        for (int i = 0; i < Corners.Length; ++i) corners[i + 1] = from + speed * Corners[i] + Vector3.Down * (0.5f * 9.8f * weight * Corners[i] * Corners[i]);
        (corners[0], corners[^1]) = (2f * corners[1] - corners[2], 2f * corners[^2] - corners[^3]);
        var line = new List<Vector3>();
        int tip = 0;
        for (int i = 0; i + 3 < corners.Length; ++i)
        {
            tip = Math.Max(0, line.Count - 1);
            var (a, b, c, d) = (corners[i], corners[i + 1], corners[i + 2], corners[i + 3]);
            for (int k = line.Count == 0 ? 0 : 1; k < Steps; ++k)
            {
                float t = k / (Steps - 1f), t2 = t * t, t3 = t2 * t;
                line.Add(((1f - 3f * t + 3f * t2 - t3) * a + (4f - 6f * t2 + 3f * t3) * b + (1f + 3f * t + 3f * t2 - 3f * t3) * c + t3 * d) / 6f);
            }
        }
        float tile = MathF.Max(0.01f, corners[2].DistanceTo(corners[1])), rest = 0f;
        for (int i = tip + 1; i < line.Count; ++i) rest += line[i].DistanceTo(line[i - 1]);
        _band.ClearSurfaces();
        Draw(line, 0, tip, tile, _look);
        Draw(line, tip, line.Count - 1, MathF.Max(0.01f, rest), _end);
    }

    public void Fade() => _on = false;

    private void Draw(List<Vector3> line, int first, int last, float tile, Material look)
    {
        if (last <= first || GetViewport()?.GetCamera3D() is not { } camera) return;
        _band.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, look);
        float along = 0f;
        for (int i = first; i <= last; ++i)
        {
            if (i > first) along += line[i].DistanceTo(line[i - 1]) / tile;
            var way = line[Math.Min(i + 1, line.Count - 1)] - line[Math.Max(i - 1, 0)];
            var side = way.Cross(line[i] - camera.GlobalPosition).Normalized() * Radius;
            for (int k = 0; k < 2; ++k)
            {
                _band.SurfaceSetUV(new Vector2(k, along));
                _band.SurfaceAddVertex(line[i] + (k == 0 ? -side : side));
            }
        }
        _band.SurfaceEnd();
    }

    public override void _Process(double delta)
    {
        _strength = Mathf.MoveToward(_strength, _on ? 1f : 0f, (float)delta / FadeTime);
        _look.AlbedoColor = _end.AlbedoColor = new Color(1f, 1f, 1f, _strength);
        if (!_on && _strength <= 0f) Visible = false;
    }
}
