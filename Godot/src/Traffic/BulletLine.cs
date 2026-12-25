using Godot;
using SpiderBrowser.Combat;
using System;

namespace SpiderBrowser.Traffic;

internal sealed partial class BulletLine : MeshInstance3D
{
    private readonly ImmediateMesh _shape = new();
    private readonly Streak _streak;

    public BulletLine(Streak streak, Texture2D? art)
    {
        (_streak, TopLevel, CastShadow, Mesh, Name) = (streak, true, ShadowCastingSetting.Off, _shape, "Bullet");
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = streak.Adds ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, DisableReceiveShadows = true, AlbedoTexture = art, TextureRepeat = true
        };
    }

    public void Draw(Vector3? from, Vector3 tail, Vector3 tip)
    {
        _shape.ClearSurfaces();
        var tint = _streak.Tint;
        if (from is { } start && _streak.Trail > 0.01f) Band(start, tail, _streak.Width * 0.5f, tint with { A = 0f }, tint with { A = tint.A * 0.5f });
        Band(tail, tip, _streak.Width, tint, tint);
    }

    private void Band(Vector3 a, Vector3 b, float width, Color first, Color last)
    {
        if (a.DistanceSquaredTo(b) < 1e-4f || GetViewport()?.GetCamera3D() is not { } camera) return;
        var side = (b - a).Cross(camera.GlobalPosition - 0.5f * (a + b));
        if (side.IsZeroApprox()) return;
        side = side.Normalized() * (0.5f * width);
        float far = _streak.Tiles > 0f ? _streak.Tiles * a.DistanceTo(b) : 1f;
        _shape.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        foreach (var (place, tint, along) in new[] { (a, first, 0f), (b, last, far) })
        {
            _shape.SurfaceSetColor(tint);
            _shape.SurfaceSetUV(new Vector2(0f, along));
            _shape.SurfaceAddVertex(place - side);
            _shape.SurfaceSetColor(tint);
            _shape.SurfaceSetUV(new Vector2(1f, along));
            _shape.SurfaceAddVertex(place + side);
        }
        _shape.SurfaceEnd();
    }
}
