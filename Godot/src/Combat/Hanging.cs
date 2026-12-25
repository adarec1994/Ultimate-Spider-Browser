using Godot;

namespace SpiderBrowser.Combat;

internal sealed partial class Hanging : MeshInstance3D
{
    private const float HalfWidth = 0.05f, Repeat = 1.5f;
    private readonly ImmediateMesh _strip = new();
    public Material? Look { get; set; }

    public Hanging()
    {
        Name = "Web";
        Mesh = _strip;
        TopLevel = true;
        Visible = false;
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Stretch(Vector3 from, Vector3 to)
    {
        GlobalTransform = Transform3D.Identity;
        _strip.ClearSurfaces();
        if (Look == null || GetViewport().GetCamera3D() is not { } camera) return;
        _strip.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, Look);
        _strip.SurfaceSetColor(Colors.White);
        foreach (var point in new[] { from, to })
        {
            var edge = (to - from).Cross(point - camera.GlobalPosition).Normalized() * HalfWidth;
            float v = -from.DistanceTo(point) * Repeat;
            _strip.SurfaceSetUV(new Vector2(0f, v));
            _strip.SurfaceAddVertex(point - edge);
            _strip.SurfaceSetUV(new Vector2(1f, v));
            _strip.SurfaceAddVertex(point + edge);
        }
        _strip.SurfaceEnd();
    }
}
